// 操作录制面板
//   默认视图：脚本卡片列表（每张卡片 = 播放 / 快捷键 / 次数 / 间隔 / 编辑 / 删除）
//   编辑视图：点「编辑」后进入，显示动作词条列表，可增删改、运行
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class RecordingPanel : Panel
    {
        public event EventHandler CloseRequested;
        public Func<GamePanel> GetActivePanel;
        public Func<bool> GetFullscreen;
        public Action<bool> SetFullscreen;

        const int HotkeyBase = 0xA100;

        readonly Panel _cardsPage = new Panel();
        readonly Panel _editPage = new Panel();
        readonly Label _cardsTitle = new Label();
        readonly Label _cardsStatus = new Label();
        readonly Button _newRecBtn = new Button();
        readonly Panel _cardsHost = new Panel();
        readonly Button _backBtn = new Button();
        readonly Label _nameLabel = new Label();
        readonly Button _actionBtn = new Button();
        readonly Label _status = new Label();
        readonly Panel _list = new Panel();
        readonly Label _empty = new Label();
        readonly Button _editBtn = new Button(), _waitBtn = new Button(), _delActBtn = new Button(),
                       _upBtn = new Button(), _downBtn = new Button();

        readonly List<RecScript> _all = new List<RecScript>();
        RecScript _cur;
        int _sel = -1;
        readonly List<ActionRow> _rows = new List<ActionRow>();

        readonly InputRecorder _rec = new InputRecorder();
        readonly PlaybackEngine _player = new PlaybackEngine();
        readonly Timer _tick = new Timer();
        readonly PlaybackCard _playCard;

        bool _editing;
        string _repeatText = "";

        public RecordingPanel()
        {
            BackColor = Theme.Panel;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);

            BuildCardsPage();
            BuildEditPage();
            Controls.Add(_cardsPage);
            Controls.Add(_editPage);

            _playCard = new PlaybackCard(this);
            _playCard.Visible = false;
            Controls.Add(_playCard);
            _playCard.BringToFront();

            _rec.GetActivePanel = delegate { return GetActivePanel == null ? null : GetActivePanel(); };
            _rec.IsFullscreen = delegate { return GetFullscreen != null && GetFullscreen(); };
            _rec.Changed += delegate
            {
                if (IsDisposed) return;
                try { AppendRows(); UpdateStatus(); } catch { }
            };
            _rec.Stopped += delegate (string reason)
            {
                if (IsDisposed) return;
                try
                {
                    _tick.Stop();
                    Status(reason);
                    SaveAll();
                    AppendRows();
                    UpdateActionButton();
                    UpdateButtons();
                }
                catch { }
            };

            _player.GetActivePanel = delegate { return GetActivePanel == null ? null : GetActivePanel(); };
            _player.GetFullscreen = delegate { return GetFullscreen != null && GetFullscreen(); };
            _player.SetFullscreen = delegate (bool full) { if (SetFullscreen != null) SetFullscreen(full); };
            _player.Progress += delegate (int i, int total)
            {
                Ui(delegate
                {
                    Status("回放 " + _repeatText + "动作 " + i + "/" + total + "  " + (_cur == null ? "" : _cur.ModeName));
                    _playCard.UpdateProgress(i, total);
                });
            };
            _player.Repeat += delegate (int rep, int times)
            {
                Ui(delegate
                {
                    _repeatText = times > 1 ? ("第 " + rep + "/" + times + " 遍 · ") : "";
                    _playCard.UpdateRepeat(rep, times);
                });
            };
            _player.Finished += delegate (string reason)
            {
                Ui(delegate
                {
                    _repeatText = "";
                    Status(reason);
                    _playCard.HideCard();
                    UpdateActionButton();
                    UpdateButtons();
                });
            };

            _tick.Interval = 500;
            _tick.Tick += delegate { UpdateStatus(); };

            _all.AddRange(ScriptStore.LoadAll());
            if (_all.Count > 0) _cur = _all[0];
            ShowCards();
            ReRegisterHotkeys();
        }

        // ================= 卡片页 =================

        void BuildCardsPage()
        {
            _cardsPage.Dock = DockStyle.Fill;
            _cardsPage.BackColor = Theme.Panel;

            _cardsTitle.Text = "操作录制";
            _cardsTitle.ForeColor = Theme.TextMain;
            _cardsTitle.Font = Theme.UiFont("Segoe UI", 10F, FontStyle.Bold);
            _cardsTitle.AutoSize = true;
            _cardsPage.Controls.Add(_cardsTitle);

            MakeBtn(_newRecBtn, "● 开始录制", delegate { BeginRecording(); });
            _newRecBtn.ForeColor = Theme.Ok;
            _cardsPage.Controls.Add(_newRecBtn);

            _cardsStatus.ForeColor = Theme.TextDim;
            _cardsStatus.Font = Theme.UiFont("Segoe UI", 8.5F);
            _cardsPage.Controls.Add(_cardsStatus);

            _cardsHost.BackColor = Theme.Panel;
            _cardsHost.AutoScroll = true;
            DarkControls.DarkenScrollbar(_cardsHost);
            _cardsHost.Resize += delegate { LayoutCards(); };
            _cardsPage.Controls.Add(_cardsHost);
        }

        void ShowCards()
        {
            _editing = false;
            _cardsPage.Visible = true;
            _editPage.Visible = false;
            _cardsPage.BringToFront();
            if (_playCard.Visible) _playCard.BringToFront();
            RefreshCards();
        }

        void ShowEditor(RecScript s)
        {
            if (s == null) return;
            _cur = s;
            _sel = -1;
            _editing = true;
            _editPage.Visible = true;
            _cardsPage.Visible = false;
            _editPage.BringToFront();
            if (_playCard.Visible) _playCard.BringToFront();
            _nameLabel.Text = s.Name;
            RefreshActions();
            UpdateActionButton();
            Status("编辑 " + s.DisplayName + " · " + s.Actions.Count + " 条");
        }

        void RefreshCards()
        {
            foreach (Control c in _cardsHost.Controls) c.Dispose();
            _cardsHost.Controls.Clear();
            for (int i = 0; i < _all.Count; i++)
                _cardsHost.Controls.Add(new ScriptCard(this, _all[i]));
            LayoutCards();
            _cardsStatus.ForeColor = Theme.TextDim;
            _cardsStatus.Text = _all.Count == 0
                ? "还没有脚本，点「开始录制」录第一段"
                : _all.Count + " 个脚本 · 卡片可设快捷键/次数/间隔";
        }

        void LayoutCards()
        {
            int w = Math.Max(Dpi.S(120), _cardsHost.ClientSize.Width - Dpi.S(4));
            int y = Dpi.S(2);
            foreach (Control c in _cardsHost.Controls)
            {
                c.SetBounds(Dpi.S(2), y, w - Dpi.S(2), ScriptCard.CardH);
                y += ScriptCard.CardH + Dpi.S(6);
            }
        }

        void BeginRecording()
        {
            if (_rec.Recording) return;
            if (_player.Running) { _cardsStatus.ForeColor = Theme.Err; _cardsStatus.Text = "回放中，先停止回放"; return; }
            var gp = GetActivePanel == null ? null : GetActivePanel();
            if (gp == null) { _cardsStatus.ForeColor = Theme.Err; _cardsStatus.Text = "请先打开游戏标签"; return; }

            string err;
            if (!_rec.Start(out err))
            {
                _cardsStatus.ForeColor = Theme.Err;
                _cardsStatus.Text = err;
                return;
            }
            _cur = _rec.Script;
            _cur.Name = UniqueName(_cur.Name);
            _all.Add(_cur);
            SaveAll();
            ShowEditor(_cur);
            _tick.Start();
            UpdateActionButton();
            Status("录制中…（切标签或改窗口尺寸会自动停止）");
        }

        string UniqueName(string baseName)
        {
            string name = baseName;
            int n = 2;
            while (FindByName(name) != null) { name = baseName + " (" + n + ")"; n++; }
            return name;
        }

        RecScript FindByName(string name)
        {
            foreach (var s in _all) if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        // ================= 编辑页 =================

        void BuildEditPage()
        {
            _editPage.Dock = DockStyle.Fill;
            _editPage.BackColor = Theme.Panel;

            MakeBtn(_backBtn, "← 返回", delegate { ShowCards(); });
            _editPage.Controls.Add(_backBtn);

            _nameLabel.ForeColor = Theme.TextMain;
            _nameLabel.Font = Theme.UiFont("Segoe UI", 9.5F, FontStyle.Bold);
            _nameLabel.TextAlign = ContentAlignment.MiddleLeft;
            _editPage.Controls.Add(_nameLabel);

            MakeBtn(_actionBtn, "▶ 运行", delegate { ToggleAction(); });
            _editPage.Controls.Add(_actionBtn);

            _status.ForeColor = Theme.TextDim;
            _status.Font = Theme.UiFont("Segoe UI", 8.5F);
            _editPage.Controls.Add(_status);

            _list.BackColor = Theme.Panel;
            DarkControls.DarkenScrollbar(_list);
            _list.AutoScroll = true;
            _list.Resize += delegate { RelayoutRows(); };
            _editPage.Controls.Add(_list);

            _empty.Text = "这个脚本还没有动作词条";
            _empty.ForeColor = Theme.TextDim;
            _empty.Font = Theme.UiFont("Segoe UI", 9F);
            _empty.TextAlign = ContentAlignment.MiddleCenter;
            _empty.Visible = false;
            _editPage.Controls.Add(_empty);

            MakeBtn(_editBtn, "编辑", delegate { EditSelected(); });
            MakeBtn(_waitBtn, "＋等待", delegate { InsertWait(); });
            MakeBtn(_delActBtn, "删除", delegate { DeleteSelected(); });
            MakeBtn(_upBtn, "↑", delegate { MoveSelected(-1); });
            MakeBtn(_downBtn, "↓", delegate { MoveSelected(1); });
            _editPage.Controls.Add(_editBtn);
            _editPage.Controls.Add(_waitBtn);
            _editPage.Controls.Add(_delActBtn);
            _editPage.Controls.Add(_upBtn);
            _editPage.Controls.Add(_downBtn);
        }

        void ToggleAction()
        {
            if (_rec.Recording) { _rec.Stop("已停止录制"); return; }
            if (_player.Running) { _player.Stop(); return; }
            Play(_cur);
        }

        void Play(RecScript s)
        {
            if (s == null) return;
            if (s.Actions.Count == 0) { Status("脚本是空的", true); return; }
            if (_rec.Recording) { Status("录制中，先停止录制", true); return; }
            if (_player.Running) { Status("正在回放", true); return; }
            if (GetActivePanel == null || GetActivePanel() == null) { Status("请先打开游戏标签", true); return; }

            _cur = s;
            if (!_editing) ShowEditor(s);
            _repeatText = "";
            _playCard.Begin(s);
            Status("回放准备中…（会自动切到 " + s.ModeName + "）");
            UpdateActionButton();
            _player.Start(s, s.Times, s.IntervalMs);
        }

        void UpdateActionButton()
        {
            if (_rec.Recording)
            {
                _actionBtn.Text = "■ 停止录制";
                _actionBtn.ForeColor = Theme.Err;
            }
            else if (_player.Running)
            {
                _actionBtn.Text = "■ 停止回放";
                _actionBtn.ForeColor = Theme.Err;
            }
            else
            {
                _actionBtn.Text = _cur != null && _cur.Times > 1 ? ("▶ 运行 ×" + _cur.Times) : "▶ 运行";
                _actionBtn.ForeColor = Theme.TextMain;
            }
            _backBtn.Enabled = !(_rec.Recording || _player.Running);
        }

        void UpdateButtons()
        {
            bool busy = _rec.Recording || _player.Running;
            bool hasScript = _cur != null;
            bool hasSel = hasScript && _sel >= 0 && _sel < _cur.Actions.Count;

            _editBtn.Enabled = !busy && hasSel;
            _delActBtn.Enabled = !busy && hasSel;
            _waitBtn.Enabled = !busy && hasScript;
            _upBtn.Enabled = !busy && hasSel && _sel > 0;
            _downBtn.Enabled = !busy && hasSel && _cur != null && _sel < _cur.Actions.Count - 1;
            UpdateActionButton();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int w = Width, h = Height, pad = Dpi.S(14);

            _cardsTitle.Location = new Point(pad, Dpi.S(10));
            _newRecBtn.SetBounds(pad, Dpi.S(34), Dpi.S(140), Dpi.S(28));
            _cardsStatus.SetBounds(pad, Dpi.S(66), Math.Max(Dpi.S(60), w - pad * 2), Dpi.S(18));
            _cardsHost.SetBounds(Dpi.S(6), Dpi.S(88), w - Dpi.S(12), Math.Max(Dpi.S(60), h - Dpi.S(96)));
            if (_playCard != null)
                _playCard.SetBounds(Dpi.S(6), Dpi.S(6), Math.Max(Dpi.S(120), w - Dpi.S(12)), PlaybackCard.CardH);

            _backBtn.SetBounds(pad, Dpi.S(8), Dpi.S(54), Dpi.S(24));
            _nameLabel.SetBounds(pad + Dpi.S(62), Dpi.S(8), Math.Max(Dpi.S(40), w - pad * 2 - Dpi.S(66)), Dpi.S(24));
            _actionBtn.SetBounds(pad, Dpi.S(40), Math.Max(Dpi.S(80), w - pad * 2), Dpi.S(28));
            _status.SetBounds(pad, Dpi.S(74), Math.Max(Dpi.S(60), w - pad * 2), Dpi.S(18));
            _list.SetBounds(Dpi.S(8), Dpi.S(96), w - Dpi.S(16), Math.Max(Dpi.S(60), h - Dpi.S(96) - Dpi.S(42)));
            _empty.SetBounds(Dpi.S(8), Dpi.S(96), w - Dpi.S(16), Math.Max(Dpi.S(60), h - Dpi.S(96) - Dpi.S(42)));

            int fy = h - Dpi.S(34), x = pad;
            _editBtn.SetBounds(x, fy, Dpi.S(48), Dpi.S(26)); x += Dpi.S(48) + Dpi.S(5);
            _waitBtn.SetBounds(x, fy, Dpi.S(58), Dpi.S(26)); x += Dpi.S(58) + Dpi.S(5);
            _delActBtn.SetBounds(x, fy, Dpi.S(48), Dpi.S(26)); x += Dpi.S(48) + Dpi.S(5);
            _upBtn.SetBounds(x, fy, Dpi.S(30), Dpi.S(26)); x += Dpi.S(30) + Dpi.S(5);
            _downBtn.SetBounds(x, fy, Dpi.S(30), Dpi.S(26));

            RelayoutRows();
            LayoutCards();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!_editPage.Visible) return;
            using (var pen = new Pen(Theme.Border, 1))
                e.Graphics.DrawLine(pen, 0, Height - 44, Width, Height - 44);
        }

        // ================= 动作列表 =================

        void RefreshActions()
        {
            foreach (var r in _rows) { try { _list.Controls.Remove(r); r.Dispose(); } catch { } }
            _rows.Clear();
            _sel = -1;

            if (_cur != null)
            {
                for (int i = 0; i < _cur.Actions.Count; i++)
                {
                    var row = new ActionRow(this, i, _cur.Actions[i]);
                    _rows.Add(row);
                    _list.Controls.Add(row);
                }
            }
            RelayoutRows();
            _empty.Visible = _rows.Count == 0;
            if (_empty.Visible) _empty.BringToFront();
            UpdateButtons();
        }

        void AppendRows()
        {
            if (_cur == null || _cur != _rec.Script) { RefreshActions(); return; }
            while (_rows.Count < _cur.Actions.Count)
            {
                int i = _rows.Count;
                var row = new ActionRow(this, i, _cur.Actions[i]);
                _rows.Add(row);
                _list.Controls.Add(row);
            }
            RelayoutRows();
            _empty.Visible = _rows.Count == 0;
            if (_rows.Count > 0)
            {
                var last = _rows[_rows.Count - 1];
                last.Selected = _sel == _rows.Count - 1;
                try { _list.ScrollControlIntoView(last); } catch { }
            }
            UpdateButtons();
        }

        void RelayoutRows()
        {
            int w = Math.Max(Dpi.S(60), _list.ClientSize.Width - Dpi.S(6));
            for (int i = 0; i < _rows.Count; i++)
                _rows[i].SetBounds(Dpi.S(2), Dpi.S(2) + i * Dpi.S(28), w, Dpi.S(26));
        }

        internal void SelectRow(int index)
        {
            _sel = index;
            for (int i = 0; i < _rows.Count; i++) _rows[i].Selected = (i == _sel);
            UpdateButtons();
        }

        internal void EditRow(int index)
        {
            SelectRow(index);
            EditSelected();
        }

        void EditSelected()
        {
            if (_cur == null || _sel < 0 || _sel >= _cur.Actions.Count) { Status("先选中一条动作", true); return; }
            if (_rec.Recording || _player.Running) return;
            var a = _cur.Actions[_sel];
            if (ActionEditDialog.Show(this, a, new Size(_cur.SurfaceW, _cur.SurfaceH)))
            {
                SaveAll();
                if (_rows.Count == _cur.Actions.Count)
                {
                    _rows[_sel].Action = a;
                    _rows[_sel].Invalidate();
                }
                Status("已修改第 " + (_sel + 1) + " 条");
            }
        }

        void InsertWait()
        {
            if (_cur == null || _rec.Recording || _player.Running) return;
            int at = _sel >= 0 ? _sel : _cur.Actions.Count;
            _cur.Actions.Insert(at, new RecAction { Type = RecType.Wait, Ms = 500 });
            SaveAll();
            RefreshActions();
            SelectRow(at);
            Status("已插入「等待 500 ms」");
        }

        void DeleteSelected()
        {
            if (_cur == null || _sel < 0 || _sel >= _cur.Actions.Count) { Status("先选中一条动作", true); return; }
            if (_rec.Recording || _player.Running) return;
            _cur.Actions.RemoveAt(_sel);
            SaveAll();
            int next = Math.Min(_sel, _cur.Actions.Count - 1);
            RefreshActions();
            if (next >= 0) SelectRow(next);
            Status("已删除一条动作");
        }

        void MoveSelected(int dir)
        {
            if (_cur == null || _sel < 0 || _rec.Recording || _player.Running) return;
            int to = _sel + dir;
            if (to < 0 || to >= _cur.Actions.Count) return;
            var tmp = _cur.Actions[_sel];
            _cur.Actions[_sel] = _cur.Actions[to];
            _cur.Actions[to] = tmp;
            SaveAll();
            int keep = to;
            RefreshActions();
            SelectRow(keep);
        }

        // ================= 卡片操作 =================

        internal void CardPlay(RecScript s) { Play(s); }
        internal void CardEdit(RecScript s) { if (!_rec.Recording && !_player.Running) ShowEditor(s); }

        internal void CardDelete(RecScript s)
        {
            if (_rec.Recording || _player.Running) return;
            if (!ConfirmDialog.Ask(this, "删除脚本", "删除脚本「" + s.Name + "」？删除后无法恢复。")) return;
            if (!ConfirmDialog.Ask(this, "再次确认", "再次确认删除「" + s.Name + "」吗？")) return;

            int idx = _all.IndexOf(s);
            _all.Remove(s);
            if (_cur == s) _cur = _all.Count == 0 ? null : _all[Math.Max(0, Math.Min(_all.Count - 1, idx))];
            SaveAll();
            RefreshCards();
            ReRegisterHotkeys();
            _cardsStatus.ForeColor = Theme.TextDim;
            _cardsStatus.Text = "已删除脚本";
        }

        internal void CardSave(RecScript s) { SaveAll(); }
        internal void CardSetHotkey(RecScript s) { SetHotkey(s); }

        void SaveAll() { ScriptStore.SaveAll(_all); }

        void UpdateStatus()
        {
            if (_rec.Recording)
            {
                Status("录制中… " + (_rec.Script == null ? 0 : _rec.Script.Actions.Count) + " 条 · " +
                       (_rec.ElapsedMs / 1000.0).ToString("0.0") + "s");
            }
        }

        void Status(string text) { Status(text, false); }

        void Status(string text, bool error)
        {
            if (!_editing)
            {
                _cardsStatus.ForeColor = error ? Theme.Err : Theme.TextDim;
                _cardsStatus.Text = text;
                return;
            }
            _status.ForeColor = error ? Theme.Err : Theme.TextDim;
            _status.Text = text;
        }

        void Ui(Action a)
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired) BeginInvoke(a);
                else a();
            }
            catch { }
        }

        // ================= 快捷键 =================

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ReRegisterHotkeys();
        }

        internal void ReRegisterHotkeys()
        {
            if (!IsHandleCreated) return;
            for (int i = 0; i < _all.Count; i++)
            {
                try { UnregisterHotKey(Handle, HotkeyBase + i); } catch { }
                _all[i]._hotkeyConflict = false;
            }
            for (int i = 0; i < _all.Count; i++)
            {
                uint mods, vk;
                if (!RecKeys.ParseHotkey(_all[i].Hotkey, out mods, out vk)) continue;
                bool ok = false;
                try { ok = RegisterHotKey(Handle, HotkeyBase + i, mods | 0x4000u, vk); } catch { }
                _all[i]._hotkeyConflict = !ok;
            }
        }

        void SetHotkey(RecScript s)
        {
            _cardsStatus.ForeColor = Theme.TextDim;
            _cardsStatus.Text = "请按下要设置的快捷键…（Esc 取消）";
            HotkeyCapture.CaptureOnce(delegate (string name)
            {
                Ui(delegate
                {
                    if (name == null) { _cardsStatus.Text = "已取消设置"; return; }
                    s.Hotkey = name;
                    SaveAll();
                    RefreshCards();
                    ReRegisterHotkeys();
                    if (s._hotkeyConflict)
                    {
                        _cardsStatus.ForeColor = Theme.Err;
                        _cardsStatus.Text = "快捷键 " + name + " 被占用，注册失败";
                    }
                    else
                    {
                        _cardsStatus.ForeColor = Theme.TextDim;
                        _cardsStatus.Text = "快捷键已设为 " + name;
                    }
                });
            });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312)   // WM_HOTKEY
            {
                int idx = m.WParam.ToInt32() - HotkeyBase;
                if (idx >= 0 && idx < _all.Count)
                {
                    Play(_all[idx]);
                    return;
                }
            }
            base.WndProc(ref m);
        }

        static void MakeBtn(Button b, string text, EventHandler click)
        {
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Theme.Card;
            b.ForeColor = Theme.TextMain;
            b.Font = Theme.UiFont("Segoe UI", 8.5F);
            b.Cursor = Cursors.Hand;
            b.FlatAppearance.BorderSize = 0;
            b.Click += click;
        }

        protected override void Dispose(bool disposing)
        {
            try { HotkeyCapture.Cancel(); } catch { }
            try { for (int i = 0; i < _all.Count; i++) UnregisterHotKey(Handle, HotkeyBase + i); } catch { }
            try { _rec.Stop("面板关闭"); } catch { }
            try { _player.Stop(); } catch { }
            try { _tick.Stop(); _tick.Dispose(); } catch { }
            base.Dispose(disposing);
        }

        // ================= 回放进度卡片 =================

        void StopPlaybackFromCard()
        {
            if (!_player.Running) return;
            _player.Stop();
            _playCard.Stopping();
        }

        /// <summary>回放中盖在面板顶部的进度卡片：脚本名 / 动作进度 / 剩余次数 / 停止按钮</summary>
        class PlaybackCard : Control
        {
            public static readonly int CardH = Dpi.S(70);

            readonly RecordingPanel _owner;
            readonly Button _stop = new Button();
            string _name = "";
            int _i, _total, _rep = 1, _times = 1;
            bool _stopping;

            public PlaybackCard(RecordingPanel owner)
            {
                _owner = owner;
                BackColor = Theme.Panel;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.UserPaint, true);
                MakeBtn(_stop, "■ 停止", delegate { _owner.StopPlaybackFromCard(); });
                _stop.ForeColor = Theme.Err;
                Controls.Add(_stop);
            }

            public void Begin(RecScript s)
            {
                _name = s == null ? "" : s.Name;
                _i = 0;
                _total = s == null ? 0 : s.Actions.Count;
                _rep = 1;
                _times = s == null ? 1 : Math.Max(1, s.Times);
                _stopping = false;
                _stop.Enabled = true;
                _stop.Text = "■ 停止";
                Visible = true;
                BringToFront();
                Invalidate();
            }

            public void UpdateProgress(int i, int total)
            {
                _i = i;
                if (total > 0) _total = total;
                Invalidate();
            }

            public void UpdateRepeat(int rep, int times)
            {
                _rep = rep;
                if (times > 0) _times = times;
                Invalidate();
            }

            public void Stopping()
            {
                _stopping = true;
                _stop.Enabled = false;
                _stop.Text = "停止中…";
                Invalidate();
            }

            public void HideCard()
            {
                Visible = false;
                _stopping = false;
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                _stop.SetBounds(Math.Max(Dpi.S(20), Width - Dpi.S(70)), Dpi.S(6), Dpi.S(62), Dpi.S(22));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (Width <= 0) return;
                var g = e.Graphics;
                var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
                Theme.FillRounded(g, r, 6, Theme.Card);
                Theme.DrawRounded(g, r, 6, Theme.Border, 1f);

                using (var b = new SolidBrush(_stopping ? Theme.TextDim : Theme.Accent))
                    g.FillEllipse(b, Dpi.S(10), Dpi.S(11), Dpi.S(8), Dpi.S(8));

                string title = _stopping ? "正在停止…" : "回放中";
                var tf = Theme.GetFont("Segoe UI", 9F, FontStyle.Bold);
                using (var b = new SolidBrush(_stopping ? Theme.TextDim : Theme.Accent))
                    g.DrawString(title, tf, b, Dpi.S(22), Dpi.S(7));

                int tx = Dpi.S(22) + (int)g.MeasureString(title, tf).Width + Dpi.S(6);
                using (var b = new SolidBrush(Theme.TextMain))
                    g.DrawString(_name, Theme.GetFont("Segoe UI", 8.5F), b,
                        new RectangleF(tx, Dpi.S(8), Math.Max(Dpi.S(10), Width - tx - Dpi.S(76)), Dpi.S(18)),
                        Theme.SfEllipsis);

                int bx = Dpi.S(10), by = Dpi.S(34), bw = Math.Max(Dpi.S(20), Width - Dpi.S(20)), bh = Dpi.S(6);
                using (var b = new SolidBrush(Theme.Border))
                    g.FillRectangle(b, bx, by, bw, bh);
                float ratio = _total > 0 ? Math.Min(1f, _i / (float)_total) : 0f;
                if (ratio > 0)
                    using (var b = new SolidBrush(Theme.Accent))
                        g.FillRectangle(b, bx, by, Math.Max(2, (int)(bw * ratio)), bh);

                string info;
                if (_stopping) info = "已请求停止，等待当前动作结束…";
                else if (_i <= 0) info = "准备中… · 共 " + _times + " 次";
                else
                {
                    int remain = Math.Max(0, _times - _rep + 1);
                    info = "动作 " + _i + "/" + _total + " · 第 " + _rep + "/" + _times + " 遍 · 剩余 " + remain + " 次";
                }
                using (var b = new SolidBrush(Theme.TextDim))
                    g.DrawString(info, Theme.GetFont("Segoe UI", 8F), b, Dpi.S(10), Dpi.S(46));
            }
        }

        // ================= 卡片控件 =================

        class ScriptCard : Control
        {
            public static readonly int CardH = Dpi.S(104);

            readonly RecordingPanel _owner;
            readonly RecScript _s;
            readonly Button _play = new Button(), _hot = new Button();
            readonly IconGlyphButton _edit = new IconGlyphButton { Kind = Icons.Kind.Edit };
            readonly IconGlyphButton _del = new IconGlyphButton { Kind = Icons.Kind.Delete };
            readonly TextBox _times = new DarkTextBox(), _gap = new DarkTextBox();

            public ScriptCard(RecordingPanel owner, RecScript s)
            {
                _owner = owner;
                _s = s;
                BackColor = Theme.Panel;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.UserPaint, true);

                MakeBtn(_play, "▶ 播放", delegate { _owner.CardPlay(_s); });
                MakeBtn(_hot, "设置快捷键", delegate { _owner.CardSetHotkey(_s); });
                MakeBtn(_edit, "", delegate { _owner.CardEdit(_s); });   // 编辑（矢量）
                MakeBtn(_del, "", delegate { _owner.CardDelete(_s); });    // 删除（矢量）
                _edit.ForeColor = Theme.TextDim;
                _del.ForeColor = Theme.Err;

                _times.Text = s.Times.ToString();
                _times.TextAlign = HorizontalAlignment.Center;
                StyleBox(_times);
                _times.Leave += delegate
                {
                    s.Times = Clamp(_times.Text, 1, 999, 1);
                    _times.Text = s.Times.ToString();
                    _owner.CardSave(s);
                };

                _gap.Text = s.IntervalMs.ToString();
                _gap.TextAlign = HorizontalAlignment.Center;
                StyleBox(_gap);
                _gap.Leave += delegate
                {
                    s.IntervalMs = Clamp(_gap.Text, 0, 600000, 1000);
                    _gap.Text = s.IntervalMs.ToString();
                    _owner.CardSave(s);
                };

                Controls.Add(_play);
                Controls.Add(_hot);
                Controls.Add(_times);
                Controls.Add(_gap);
                Controls.Add(_edit);
                Controls.Add(_del);
                UpdateHotKeyText();
            }

            void UpdateHotKeyText()
            {
                _hot.Text = string.IsNullOrEmpty(_s.Hotkey) ? "设置快捷键" : _s.Hotkey + "（点击重设）";
                _hot.ForeColor = string.IsNullOrEmpty(_s.Hotkey) ? Theme.TextDim : Theme.Ok;
            }

            static void StyleBox(TextBox tb)
            {
                tb.Font = Theme.UiFont("Segoe UI", 8.5F);
                tb.BackColor = Theme.Card;
                tb.ForeColor = Theme.TextMain;
            }

            static int Clamp(string s, int min, int max, int def)
            {
                int n;
                if (!int.TryParse((s ?? "").Trim(), out n)) n = def;
                return Math.Max(min, Math.Min(max, n));
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                int w = Width;
                _play.SetBounds(Dpi.S(8), Dpi.S(30), Dpi.S(58), Dpi.S(22));
                _hot.SetBounds(Dpi.S(72), Dpi.S(30), Math.Max(Dpi.S(60), w - Dpi.S(80)), Dpi.S(22));
                _times.SetBounds(Dpi.S(46), Dpi.S(57), Dpi.S(38), Dpi.S(22));
                _gap.SetBounds(Dpi.S(136), Dpi.S(57), Dpi.S(56), Dpi.S(22));
                _edit.SetBounds(w - Dpi.S(50), Dpi.S(4), Dpi.S(22), Dpi.S(20));
                _del.SetBounds(w - Dpi.S(26), Dpi.S(4), Dpi.S(22), Dpi.S(20));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
                Theme.FillRounded(g, r, 6, Theme.Card);
                Theme.DrawRounded(g, r, 6, Theme.Border, 1f);

                using (var b = new SolidBrush(Theme.TextMain))
                    g.DrawString(_s.Name, Theme.GetFont("Segoe UI", 9F, FontStyle.Bold), b,
                        new RectangleF(Dpi.S(10), Dpi.S(6), Math.Max(Dpi.S(60), Width - Dpi.S(66)), Dpi.S(18)),
                        Theme.SfEllipsis);

                using (var b = new SolidBrush(_s.IsFull ? Theme.AccentHover : Theme.TextDim))
                    g.DrawString("[" + _s.ModeName + "]", Theme.GetFont("Segoe UI", 8F), b, Dpi.S(10), Dpi.S(84));

                using (var b = new SolidBrush(Theme.TextDim))
                {
                    g.DrawString("次数", Theme.GetFont("Segoe UI", 8F), b, Dpi.S(12), Dpi.S(60));
                    g.DrawString("间隔", Theme.GetFont("Segoe UI", 8F), b, Dpi.S(92), Dpi.S(60));
                    g.DrawString("ms", Theme.GetFont("Segoe UI", 8F), b, Dpi.S(196), Dpi.S(60));
                }
                if (_s._hotkeyConflict)
                    using (var b = new SolidBrush(Theme.Err))
                        g.DrawString("快捷键冲突", Theme.GetFont("Segoe UI", 8F), b, Dpi.S(52), Dpi.S(84));
            }
        }

        // ================= 动作行 =================

        class ActionRow : Control
        {
            readonly RecordingPanel _owner;
            readonly int _index;
            public RecAction Action;
            bool _hot, _sel;

            public bool Selected { get { return _sel; } set { _sel = value; Invalidate(); } }

            public ActionRow(RecordingPanel owner, int index, RecAction action)
            {
                _owner = owner;
                _index = index;
                Action = action;
                BackColor = Theme.Panel;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.UserPaint, true);
                Cursor = Cursors.Hand;
            }

            protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Left) _owner.SelectRow(_index);
            }
            protected override void OnDoubleClick(EventArgs e)
            {
                base.OnDoubleClick(e);
                _owner.EditRow(_index);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
                Theme.FillRounded(g, r, 4, _sel ? Theme.CardHover : (_hot ? Theme.Card : Theme.Panel));
                if (_sel) Theme.DrawRounded(g, r, 4, Theme.Accent, 1f);

                string text = (_index + 1) + ". " + (Action == null ? "" : Action.Describe());
                using (var b = new SolidBrush(_sel ? Theme.TextMain : Theme.TextDim))
                    g.DrawString(text, Theme.GetFont("Segoe UI", 8.5F), b,
                        new RectangleF(Dpi.S(8), Dpi.S(5), Width - Dpi.S(14), Height - Dpi.S(8)),
                        Theme.SfEllipsis);
            }
        }
    }
}
