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
        readonly Button _newRecBtn = new Button(), _importBtn = new Button(), _exportBtn = new Button();
        readonly Panel _cardsHost = new Panel();
        readonly Button _backBtn = new Button();
        readonly Label _nameLabel = new Label();
        readonly Button _actionBtn = new Button();
        readonly Label _status = new Label();
        readonly Panel _list = new Panel();
        Panel _dropLine;   // 拖动排序时的插入位置指示线
        readonly Label _empty = new Label();
        readonly Button _editBtn = new Button(), _clickBtn = new Button(), _waitBtn = new Button(),
                       _delActBtn = new Button(), _upBtn = new Button(), _downBtn = new Button();

        readonly List<RecScript> _all = new List<RecScript>();
        RecScript _cur;
        RecScript _selScript;   // 卡片列表里当前选中的脚本（导出用）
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
            _selScript = _cur;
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

            MakeBtn(_importBtn, "导入", delegate { ImportScripts(); });
            MakeBtn(_exportBtn, "导出", delegate { ExportScripts(); });
            _importBtn.Font = Theme.UiFont("Segoe UI", 8F);
            _exportBtn.Font = Theme.UiFont("Segoe UI", 8F);
            _cardsPage.Controls.Add(_importBtn);
            _cardsPage.Controls.Add(_exportBtn);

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
            _selScript = s;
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

            if (_selScript == null || !_all.Contains(_selScript))
                _selScript = _cur != null && _all.Contains(_cur) ? _cur : (_all.Count > 0 ? _all[0] : null);

            for (int i = 0; i < _all.Count; i++)
            {
                var card = new ScriptCard(this, _all[i]);
                card.Selected = ReferenceEquals(_all[i], _selScript);
                _cardsHost.Controls.Add(card);
            }
            LayoutCards();
            _cardsStatus.ForeColor = Theme.TextDim;
            _cardsStatus.Text = _all.Count == 0
                ? "还没有脚本，点「开始录制」录第一段"
                : _all.Count + " 个脚本 · 点卡片选中，导出只导选中的脚本";
            _exportBtn.Enabled = _selScript != null;
        }

        /// <summary>卡片列表选中某个脚本（导出只导它）</summary>
        internal void SelectScript(RecScript s)
        {
            if (s == null || !_all.Contains(s)) return;
            _selScript = s;
            foreach (Control c in _cardsHost.Controls)
            {
                var card = c as ScriptCard;
                if (card != null) card.Selected = ReferenceEquals(card.Script, s);
            }
            _exportBtn.Enabled = !(_rec.Recording || _player.Running);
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

            _dropLine = new Panel { BackColor = Theme.Accent, Visible = false, Height = Dpi.S(2) };
            _list.Controls.Add(_dropLine);

            _empty.Text = "这个脚本还没有动作词条";
            _empty.ForeColor = Theme.TextDim;
            _empty.Font = Theme.UiFont("Segoe UI", 9F);
            _empty.TextAlign = ContentAlignment.MiddleCenter;
            _empty.Visible = false;
            _editPage.Controls.Add(_empty);

            MakeBtn(_editBtn, "编辑", delegate { EditSelected(); });
            MakeBtn(_clickBtn, "＋点击", delegate { InsertClick(); });
            MakeBtn(_waitBtn, "＋等待", delegate { InsertWait(); });
            MakeBtn(_delActBtn, "删除", delegate { DeleteSelected(); });
            MakeBtn(_upBtn, "↑", delegate { MoveSelected(-1); });
            MakeBtn(_downBtn, "↓", delegate { MoveSelected(1); });
            _editPage.Controls.Add(_editBtn);
            _editPage.Controls.Add(_clickBtn);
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

        internal void CardRename(RecScript s)
        {
            if (_rec.Recording || _player.Running) return;
            SelectScript(s);
            _cur = s;
            RenameScript(s);
        }

        void RenameScript(RecScript s)
        {
            if (s == null || _rec.Recording || _player.Running) return;
            string name, desc;
            if (!ScriptInfoDialog.Show(this, s.Name, s.Desc, out name, out desc)) return;
            name = (name ?? "").Trim();
            desc = (desc ?? "").Trim();
            if (name.Length == 0) { Status("名字不能为空", true); return; }
            if (name.Length > 60) name = name.Substring(0, 60);
            if (desc.Length > 120) desc = desc.Substring(0, 120);
            foreach (var o in _all)
            {
                if (ReferenceEquals(o, s)) continue;
                if (string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    Status("已有同名脚本「" + name + "」", true);
                    return;
                }
            }
            s.Name = name;
            s.Desc = desc;
            if (_editing && ReferenceEquals(_cur, s)) _nameLabel.Text = name;
            SaveAll();
            RefreshCards();
            Status("已保存脚本「" + name + "」" + (desc.Length > 0 ? " · " + desc : ""));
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
                string speed = _cur != null && Math.Abs(_cur.Speed - 1.0) > 0.001
                    ? " · " + _cur.Speed.ToString("0.##") + "x" : "";
                _actionBtn.Text = _cur != null && _cur.Times > 1
                    ? ("▶ 运行 ×" + _cur.Times + speed)
                    : ("▶ 运行" + speed);
                _actionBtn.ForeColor = Theme.TextMain;
            }
            _backBtn.Enabled = !(_rec.Recording || _player.Running);
            _importBtn.Enabled = !(_rec.Recording || _player.Running);
            _exportBtn.Enabled = !(_rec.Recording || _player.Running) && _selScript != null;
        }

        void UpdateButtons()
        {
            bool busy = _rec.Recording || _player.Running;
            bool hasScript = _cur != null;
            bool hasSel = hasScript && _sel >= 0 && _sel < _cur.Actions.Count;

            _editBtn.Enabled = !busy && hasSel;
            _delActBtn.Enabled = !busy && hasSel;
            _clickBtn.Enabled = !busy && hasScript;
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
            _newRecBtn.SetBounds(pad, Dpi.S(34), Dpi.S(112), Dpi.S(28));
            _importBtn.SetBounds(pad + Dpi.S(116), Dpi.S(34), Dpi.S(56), Dpi.S(28));
            _exportBtn.SetBounds(pad + Dpi.S(176), Dpi.S(34), Dpi.S(56), Dpi.S(28));
            _cardsStatus.SetBounds(pad, Dpi.S(66), Math.Max(Dpi.S(60), w - pad * 2), Dpi.S(18));
            _cardsHost.SetBounds(Dpi.S(6), Dpi.S(88), w - Dpi.S(12), Math.Max(Dpi.S(60), h - Dpi.S(96)));
            if (_playCard != null)
                _playCard.SetBounds(Dpi.S(6), Dpi.S(6), Math.Max(Dpi.S(120), w - Dpi.S(12)), PlaybackCard.CardH);

            _backBtn.SetBounds(pad, Dpi.S(8), Dpi.S(54), Dpi.S(24));
            _nameLabel.SetBounds(pad + Dpi.S(62), Dpi.S(8),
                                 Math.Max(Dpi.S(40), w - pad * 2 - Dpi.S(66)), Dpi.S(24));
            _actionBtn.SetBounds(pad, Dpi.S(40), Math.Max(Dpi.S(80), w - pad * 2), Dpi.S(28));
            _status.SetBounds(pad, Dpi.S(74), Math.Max(Dpi.S(60), w - pad * 2), Dpi.S(18));
            _list.SetBounds(Dpi.S(8), Dpi.S(96), w - Dpi.S(16), Math.Max(Dpi.S(60), h - Dpi.S(96) - Dpi.S(42)));
            _empty.SetBounds(Dpi.S(8), Dpi.S(96), w - Dpi.S(16), Math.Max(Dpi.S(60), h - Dpi.S(96) - Dpi.S(42)));

            int fy = h - Dpi.S(34), x = pad;
            _editBtn.SetBounds(x, fy, Dpi.S(38), Dpi.S(26)); x += Dpi.S(38) + Dpi.S(3);
            _clickBtn.SetBounds(x, fy, Dpi.S(54), Dpi.S(26)); x += Dpi.S(54) + Dpi.S(3);
            _waitBtn.SetBounds(x, fy, Dpi.S(54), Dpi.S(26)); x += Dpi.S(54) + Dpi.S(3);
            _delActBtn.SetBounds(x, fy, Dpi.S(38), Dpi.S(26)); x += Dpi.S(38) + Dpi.S(3);
            _upBtn.SetBounds(x, fy, Dpi.S(26), Dpi.S(26)); x += Dpi.S(26) + Dpi.S(3);
            _downBtn.SetBounds(x, fy, Dpi.S(26), Dpi.S(26));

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
            HideDropLine();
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

        // ================= 拖动排序 =================

        /// <summary>根据屏幕鼠标位置算插入序号（0~count）</summary>
        internal int DropIndexFromScreen(Point screen)
        {
            int count = _cur == null ? 0 : _cur.Actions.Count;
            Point p = _list.PointToClient(screen);
            // 列表滚动后，客户区坐标要加上滚动偏移才是内容坐标
            int rel = p.Y - _list.AutoScrollPosition.Y - Dpi.S(2);
            int i = rel <= 0 ? 0 : rel / Dpi.S(28);
            if (i > count) i = count;
            if (i < count)
            {
                int off = rel - i * Dpi.S(28);
                if (off > Dpi.S(13)) i++;
            }
            return Math.Max(0, Math.Min(count, i));
        }

        internal void ShowDropLine(int index)
        {
            if (_dropLine == null || _rows.Count == 0) return;
            int count = _cur == null ? 0 : _cur.Actions.Count;
            index = Math.Max(0, Math.Min(count, index));
            int y = Dpi.S(2) + index * Dpi.S(28) - Dpi.S(1);
            int w = Math.Max(Dpi.S(20), _list.ClientSize.Width - Dpi.S(6));
            _dropLine.SetBounds(Dpi.S(2), y, w, Dpi.S(2));
            _dropLine.Visible = true;
            _dropLine.BringToFront();
        }

        internal void HideDropLine()
        {
            if (_dropLine != null) _dropLine.Visible = false;
        }

        /// <summary>把 from 序号的动作移到当前鼠标所在的插入位置</summary>
        internal void DropAction(int from)
        {
            HideDropLine();
            if (_cur == null || from < 0 || from >= _cur.Actions.Count) return;
            int to = DropIndexFromScreen(Control.MousePosition);
            if (to == from || to == from + 1) return;   // 原地：没有变化
            var a = _cur.Actions[from];
            _cur.Actions.RemoveAt(from);
            int insert = to > from ? to - 1 : to;
            _cur.Actions.Insert(insert, a);
            SaveAll();
            RefreshActions();
            SelectRow(insert);
            Status("已移动到第 " + (insert + 1) + " 条");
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
            if (ActionEditDialog.Show(this, a, new Size(_cur.SurfaceW, _cur.SurfaceH), PickForDialog))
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

        /// <summary>编辑框里的「点选游戏画面」回调（使用的是当前编辑的脚本）</summary>
        bool PickForDialog(IWin32Window owner, out Point pt, out string button)
        {
            return PickPointForScript(_cur, owner, out pt, out button);
        }

        /// <summary>在游戏画面上点选一个位置；脚本模式与当前窗口不一致时先切过去，选完再切回</summary>
        internal bool PickPointForScript(RecScript s, IWin32Window owner, out Point pt, out string button)
        {
            pt = Point.Empty;
            button = "left";
            var gp = GetActivePanel == null ? null : GetActivePanel();
            if (gp == null) { Status("请先打开游戏标签", true); return false; }
            if (gp.GetRenderWidgetHandle() == IntPtr.Zero) { Status("游戏页面还没加载完", true); return false; }

            bool restore = false, prevFull = false;
            if (s != null && GetFullscreen != null)
            {
                prevFull = GetFullscreen();
                if (prevFull != s.IsFull)
                {
                    if (SetFullscreen != null) SetFullscreen(s.IsFull);
                    WaitSurface(gp, s.SurfaceW, s.SurfaceH);
                    restore = true;
                }
            }
            try
            {
                Rectangle rect;
                if (!gp.GetSurfaceScreenRect(out rect)) { Status("取不到游戏画面位置", true); return false; }
                using (var picker = new PointPickerForm(gp, rect))
                {
                    var dr = owner == null ? picker.ShowDialog() : picker.ShowDialog(owner);
                    if (dr != DialogResult.OK) { Status("已取消点选"); return false; }
                    pt = picker.Picked;
                    button = picker.Button;
                    return true;
                }
            }
            finally
            {
                if (restore && SetFullscreen != null) SetFullscreen(prevFull);
            }
        }

        /// <summary>等窗口切到脚本对应的画面尺寸（点选取坐标必须和脚本同一套坐标）</summary>
        void WaitSurface(GamePanel gp, int wantW, int wantH)
        {
            for (int i = 0; i < 60; i++)
            {
                try { Application.DoEvents(); } catch { }
                Size sz = gp.GetSurfaceSize();
                if (Math.Abs(sz.Width - wantW) <= 2 && Math.Abs(sz.Height - wantH) <= 2) break;
                System.Threading.Thread.Sleep(50);
            }
            try { Application.DoEvents(); } catch { }
            System.Threading.Thread.Sleep(150);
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

        void InsertClick()
        {
            if (_cur == null || _rec.Recording || _player.Running) return;
            Point p;
            string button;
            if (!PickPointForScript(_cur, this, out p, out button)) return;
            int at = _sel >= 0 ? _sel : _cur.Actions.Count;
            _cur.Actions.Insert(at, new RecAction
            {
                Type = RecType.Click,
                X = p.X,
                Y = p.Y,
                Button = string.IsNullOrEmpty(button) ? "left" : button,
            });
            SaveAll();
            RefreshActions();
            SelectRow(at);
            Status("已插入点击 (" + p.X + ", " + p.Y + ") " + RecKeys.ButtonName(button));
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

        internal void CardPlay(RecScript s) { SelectScript(s); Play(s); }
        internal void CardEdit(RecScript s) { if (!_rec.Recording && !_player.Running) { SelectScript(s); ShowEditor(s); } }

        internal void CardDelete(RecScript s)
        {
            if (_rec.Recording || _player.Running) return;
            if (!ConfirmDialog.Ask(this, "删除脚本", "删除脚本「" + s.Name + "」？删除后无法恢复。")) return;

            int idx = _all.IndexOf(s);
            _all.Remove(s);
            if (_cur == s) _cur = _all.Count == 0 ? null : _all[Math.Max(0, Math.Min(_all.Count - 1, idx))];
            _selScript = _cur;
            SaveAll();
            RefreshCards();
            ReRegisterHotkeys();
            _cardsStatus.ForeColor = Theme.TextDim;
            _cardsStatus.Text = "已删除脚本";
        }

        internal void CardSave(RecScript s) { SaveAll(); }
        internal void CardSetHotkey(RecScript s) { SelectScript(s); SetHotkey(s); }

        void ImportScripts()
        {
            if (_rec.Recording || _player.Running) return;
            using (var dlg = new OpenFileDialog())
            {
                dlg.Title = "导入操作脚本";
                dlg.Filter = "DDT 操作脚本 (*.xml)|*.xml|所有文件 (*.*)|*.*";
                dlg.CheckFileExists = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                List<RecScript> list;
                try { list = ScriptStore.LoadFile(dlg.FileName); }
                catch (Exception ex)
                {
                    _cardsStatus.ForeColor = Theme.Err;
                    _cardsStatus.Text = "导入失败：" + ex.Message;
                    return;
                }
                if (list.Count == 0)
                {
                    _cardsStatus.ForeColor = Theme.Err;
                    _cardsStatus.Text = "文件里没有可导入的脚本";
                    return;
                }

                foreach (var s in list)
                {
                    s.Name = UniqueName(string.IsNullOrEmpty(s.Name) ? "导入脚本" : s.Name);
                    _all.Add(s);
                }
                if (_cur == null) _cur = _all[0];
                _selScript = list[0];
                SaveAll();
                RefreshCards();
                ReRegisterHotkeys();
                _cardsStatus.ForeColor = Theme.TextDim;
                _cardsStatus.Text = "已导入 " + list.Count + " 个脚本";
            }
        }

        void ExportScripts()
        {
            if (_rec.Recording || _player.Running) return;
            var s = _selScript;
            if (s == null)
            {
                _cardsStatus.ForeColor = Theme.Err;
                _cardsStatus.Text = "先在列表里选中一个脚本，再点导出";
                return;
            }
            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "导出选中脚本";
                dlg.Filter = "DDT 操作脚本 (*.xml)|*.xml|所有文件 (*.*)|*.*";
                dlg.FileName = "DDT操作脚本-" + SafeFileName(s.Name) + ".xml";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                try { ScriptStore.SaveFile(dlg.FileName, new List<RecScript>(new[] { s })); }
                catch (Exception ex)
                {
                    _cardsStatus.ForeColor = Theme.Err;
                    _cardsStatus.Text = "导出失败：" + ex.Message;
                    return;
                }
                _cardsStatus.ForeColor = Theme.TextDim;
                _cardsStatus.Text = "已导出「" + s.Name + "」：" + dlg.FileName;
            }
        }

        static string SafeFileName(string name)
        {
            string n = string.IsNullOrEmpty(name) ? "脚本" : name.Trim();
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            if (n.Length > 40) n = n.Substring(0, 40);
            return string.IsNullOrEmpty(n) ? "脚本" : n;
        }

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
            readonly IconGlyphButton _edit = new IconGlyphButton { Kind = Icons.Kind.List };
            readonly IconGlyphButton _del = new IconGlyphButton { Kind = Icons.Kind.Delete };
            readonly IconGlyphButton _rename = new IconGlyphButton { Kind = Icons.Kind.Edit };
            Button _descBtn;
            readonly TextBox _times = new DarkTextBox(), _gap = new DarkTextBox();
            readonly SelectBox _speed = new SelectBox();
            static readonly double[] Speeds = { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0, 2.5, 3.0 };

            bool _selected;
            public RecScript Script { get { return _s; } }
            public bool Selected
            {
                get { return _selected; }
                set { if (_selected == value) return; _selected = value; Invalidate(); }
            }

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
                MakeBtn(_rename, "", delegate { _owner.CardRename(_s); }); // 改名（铅笔）
                _edit.ForeColor = Theme.TextDim;
                _del.ForeColor = Theme.Err;
                _rename.ForeColor = Theme.TextDim;

                if (!string.IsNullOrEmpty(s.Desc))
                {
                    _descBtn = new Button();
                    MakeBtn(_descBtn, "查看说明", delegate
                    {
                        ScriptInfoDialog.ShowReadOnly(_owner, _s.Name, _s.Desc);
                    });
                    _descBtn.Font = Theme.UiFont("Segoe UI", 7.5F);
                    _descBtn.ForeColor = Theme.AccentHover;
                    Controls.Add(_descBtn);
                }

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

                var names = new string[Speeds.Length];
                for (int i = 0; i < Speeds.Length; i++) names[i] = Speeds[i].ToString("0.##") + "x";
                _speed.Items = names;
                int si = 0;
                double best = double.MaxValue;
                for (int i = 0; i < Speeds.Length; i++)
                {
                    double d = Math.Abs(Speeds[i] - s.Speed);
                    if (d < best) { best = d; si = i; }
                }
                _speed.SetSelected(si);
                s.Speed = Speeds[si];
                _speed.TextFont = Theme.GetFont("Segoe UI", 8F);
                _speed.PadX = 6;
                _speed.Changed += delegate
                {
                    s.Speed = Speeds[_speed.SelectedIndex];
                    _owner.CardSave(s);
                };

                Controls.Add(_play);
                Controls.Add(_hot);
                Controls.Add(_times);
                Controls.Add(_gap);
                Controls.Add(_speed);
                Controls.Add(_edit);
                Controls.Add(_del);
                Controls.Add(_rename);

                // 点卡片上的输入框/下拉也把这张卡选上，避免导出时选中的是别的脚本
                _times.Enter += delegate { _owner.SelectScript(_s); };
                _gap.Enter += delegate { _owner.SelectScript(_s); };
                _speed.MouseDown += delegate { _owner.SelectScript(_s); };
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

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Left) _owner.SelectScript(_s);
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                int w = Width;
                _play.SetBounds(Dpi.S(8), Dpi.S(30), Dpi.S(58), Dpi.S(22));
                _hot.SetBounds(Dpi.S(72), Dpi.S(30), Math.Max(Dpi.S(60), w - Dpi.S(80)), Dpi.S(22));
                _times.SetBounds(Dpi.S(38), Dpi.S(57), Dpi.S(34), Dpi.S(22));
                _gap.SetBounds(Dpi.S(108), Dpi.S(57), Dpi.S(44), Dpi.S(22));
                _speed.SetBounds(Dpi.S(196), Dpi.S(57), Dpi.S(62), Dpi.S(22));
                _edit.SetBounds(w - Dpi.S(50), Dpi.S(4), Dpi.S(22), Dpi.S(20));
                _del.SetBounds(w - Dpi.S(26), Dpi.S(4), Dpi.S(22), Dpi.S(20));
                _rename.SetBounds(w - Dpi.S(74), Dpi.S(4), Dpi.S(22), Dpi.S(20));
                if (_descBtn != null)
                    _descBtn.SetBounds(w - Dpi.S(136), Dpi.S(4), Dpi.S(58), Dpi.S(20));
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
                Theme.FillRounded(g, r, 6, _selected ? Theme.CardHover : Theme.Card);
                Theme.DrawRounded(g, r, 6, _selected ? Theme.Accent : Theme.Border, _selected ? 2f : 1f);
                if (_selected)
                    using (var b = new SolidBrush(Theme.Accent))
                        g.FillRectangle(b, Dpi.S(2), Dpi.S(12), Dpi.S(3), Height - Dpi.S(24));

                float titleW = _descBtn != null ? Width - Dpi.SF(146f) : Width - Dpi.SF(86f);
                using (var b = new SolidBrush(Theme.TextMain))
                    g.DrawString(_s.Name, Theme.GetFont("Segoe UI", 9F, FontStyle.Bold), b,
                        new RectangleF(Dpi.S(10), Dpi.S(6), Math.Max(Dpi.S(40), titleW), Dpi.S(18)),
                        Theme.SfEllipsis);

                var modeFont = Theme.GetFont("Segoe UI", 8F);
                using (var b = new SolidBrush(_s.IsFull ? Theme.AccentHover : Theme.TextDim))
                    g.DrawString("[" + _s.ModeName + "]", modeFont, b, Dpi.S(10), Dpi.S(84));

                using (var b = new SolidBrush(Theme.TextDim))
                {
                    g.DrawString("次数", Theme.GetFont("Segoe UI", 8F), b, Dpi.S(10), Dpi.S(60));
                    g.DrawString("间隔", Theme.GetFont("Segoe UI", 8F), b, Dpi.S(78), Dpi.S(60));
                    g.DrawString("ms", Theme.GetFont("Segoe UI", 8F), b, Dpi.S(154), Dpi.S(60));
                    g.DrawString("倍速", Theme.GetFont("Segoe UI", 8F), b, Dpi.S(172), Dpi.S(60));
                }
                if (_s._hotkeyConflict)
                    using (var b = new SolidBrush(Theme.Err))
                        g.DrawString("快捷键冲突", modeFont, b, Width - Dpi.S(70), Dpi.S(84));
            }
        }

        // ================= 动作行 =================

        class ActionRow : Control
        {
            readonly RecordingPanel _owner;
            readonly int _index;
            public RecAction Action;
            bool _hot, _sel, _drag, _dragMoved, _dragFront;
            Point _dragStart;
            int _dragOriginTop, _grabDy;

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
                if (e.Button != MouseButtons.Left) return;
                _owner.SelectRow(_index);
                // 左侧拖动柄（两列圆点）按下才进入拖动，避免影响双击编辑
                if (e.X <= Dpi.S(22))
                {
                    _drag = true;
                    _dragMoved = false;
                    _dragFront = false;
                    _dragStart = Control.MousePosition;
                    _dragOriginTop = Top;
                    _grabDy = e.Y;
                    Capture = true;
                    Cursor = Cursors.SizeAll;
                    Invalidate();
                }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (_drag)
                {
                    if (!_dragMoved)
                    {
                        Point d = Control.MousePosition;
                        if (Math.Abs(d.X - _dragStart.X) + Math.Abs(d.Y - _dragStart.Y) >= 4)
                            _dragMoved = true;
                    }
                    if (_dragMoved)
                    {
                        // 拖动的行跟随鼠标移动（夹在列表可视范围内，避免撑出滚动条）
                        var sc = Parent as ScrollableControl;
                        if (sc != null)
                        {
                            Point p = Parent.PointToClient(Control.MousePosition);
                            int contentY = p.Y - sc.AutoScrollPosition.Y;
                            int visTop = -sc.AutoScrollPosition.Y;
                            int newTop = contentY - _grabDy;
                            int minTop = visTop;
                            int maxTop = visTop + Parent.ClientSize.Height - Height;
                            if (maxTop < minTop) maxTop = minTop;
                            Top = Math.Max(minTop, Math.Min(maxTop, newTop));
                            if (!_dragFront) { _dragFront = true; BringToFront(); }
                        }
                        _owner.ShowDropLine(_owner.DropIndexFromScreen(Control.MousePosition));
                        return;
                    }
                    return;
                }
                Cursor = e.X <= Dpi.S(22) ? Cursors.SizeAll : Cursors.Hand;
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (!_drag) return;
                bool moved = _dragMoved;
                _drag = false;
                _dragMoved = false;
                Capture = false;
                Cursor = Cursors.Hand;
                _owner.HideDropLine();
                Top = _dragOriginTop;   // 重排会重建行；没移动时回原位
                Invalidate();
                if (moved) _owner.DropAction(_index);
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
                Theme.FillRounded(g, r, 4, (_drag || _sel) ? Theme.CardHover : (_hot ? Theme.Card : Theme.Panel));
                if (_sel) Theme.DrawRounded(g, r, 4, Theme.Accent, 1f);

                // 左侧拖动柄：两列三行圆点
                float gx = Dpi.SF(7), gy = (Height - Dpi.SF(13)) / 2f;
                using (var b = new SolidBrush(_sel ? Theme.AccentHover : Theme.TextDim))
                {
                    for (int row = 0; row < 3; row++)
                        for (int col = 0; col < 2; col++)
                            g.FillEllipse(b, gx + col * Dpi.SF(5), gy + row * Dpi.SF(5),
                                          Dpi.SF(2.2f), Dpi.SF(2.2f));
                }

                string text = (_index + 1) + ". " + (Action == null ? "" : Action.Describe());
                using (var b = new SolidBrush(_sel ? Theme.TextMain : Theme.TextDim))
                    g.DrawString(text, Theme.GetFont("Segoe UI", 8.5F), b,
                        new RectangleF(Dpi.S(22), Dpi.S(5), Width - Dpi.S(28), Height - Dpi.S(8)),
                        Theme.SfEllipsis);
            }
        }

        // ================= 脚本命名 / 描述 =================

        /// <summary>脚本命名框：名称 + 可选描述；只读模式用于查看说明</summary>
        class ScriptInfoDialog : Form
        {
            readonly DarkTextBox _nameBox = new DarkTextBox();
            readonly DarkTextBox _descBox = new DarkTextBox();
            readonly bool _readOnly;

            ScriptInfoDialog(string name, string desc, bool readOnly)
            {
                _readOnly = readOnly;
                AutoScaleMode = AutoScaleMode.None;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.CenterParent;
                ClientSize = new Size(420, 300);
                BackColor = Theme.Panel;
                ShowInTaskbar = false;
                KeyPreview = true;
                DoubleBuffered = true;

                Controls.Add(Cap("脚本名称", 24, 56));
                _nameBox.Text = name ?? "";
                _nameBox.MaxLength = 60;
                _nameBox.Font = Theme.UiFont("Segoe UI", 10.5F);
                _nameBox.SetBounds(24, 78, ClientSize.Width - 48, 30);
                _nameBox.ReadOnly = readOnly;
                _nameBox.TabStop = !readOnly;
                Controls.Add(_nameBox);

                Controls.Add(Cap("描述（可选，点卡片「查看说明」查看）", 24, 120));
                _descBox.Text = desc ?? "";
                _descBox.MaxLength = 120;
                _descBox.Multiline = true;
                _descBox.AcceptsReturn = true;
                _descBox.WordWrap = true;
                _descBox.Font = Theme.UiFont("Segoe UI", 9.5F);
                _descBox.SetBounds(24, 142, ClientSize.Width - 48, 84);
                _descBox.ReadOnly = readOnly;
                _descBox.TabStop = !readOnly;
                Controls.Add(_descBox);

                if (readOnly)
                {
                    var close = Btn("关闭", ClientSize.Width - 134, 250, 110, Theme.Card, Theme.TextMain, false);
                    close.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
                    Controls.Add(close);
                    CancelButton = close;
                }
                else
                {
                    var ok = Btn("保存", ClientSize.Width - 134, 250, 110, Theme.Accent, Color.White, true);
                    ok.Click += delegate { DialogResult = DialogResult.OK; Close(); };
                    var cancel = Btn("取消", ClientSize.Width - 256, 250, 110, Theme.Card, Theme.TextMain, false);
                    cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
                    Controls.Add(ok);
                    Controls.Add(cancel);
                    AcceptButton = ok;
                    CancelButton = cancel;
                }

                Dpi.Layout(this, true);
            }

            static Label Cap(string text, int x, int y)
            {
                return new Label
                {
                    Text = text,
                    ForeColor = Theme.TextDim,
                    Font = Theme.UiFont("Segoe UI", 9F),
                    AutoSize = true,
                    Location = new Point(x, y),
                };
            }

            static Button Btn(string text, int x, int y, int w, Color back, Color fore, bool bold)
            {
                var b = new Button
                {
                    Text = text,
                    Location = new Point(x, y),
                    Size = new Size(w, 38),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = back,
                    ForeColor = fore,
                    Font = Theme.UiFont("Segoe UI", 10F, bold ? FontStyle.Bold : FontStyle.Regular),
                    Cursor = Cursors.Hand,
                };
                b.FlatAppearance.BorderSize = 0;
                return b;
            }

            public static bool Show(IWin32Window owner, string name, string desc,
                                    out string newName, out string newDesc)
            {
                using (var dlg = new ScriptInfoDialog(name, desc, false))
                {
                    bool ok = dlg.ShowDialog(owner) == DialogResult.OK;
                    newName = dlg._nameBox.Text;
                    newDesc = dlg._descBox.Text;
                    return ok;
                }
            }

            /// <summary>只读查看脚本说明</summary>
            public static void ShowReadOnly(IWin32Window owner, string name, string desc)
            {
                using (var dlg = new ScriptInfoDialog(name, desc, true))
                    dlg.ShowDialog(owner);
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
                return base.ProcessCmdKey(ref msg, keyData);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                using (var b = new SolidBrush(Theme.TextMain))
                    g.DrawString(_readOnly ? "脚本说明" : "脚本命名",
                        Theme.GetFont("Segoe UI", 12F, FontStyle.Bold), b, Dpi.S(24), Dpi.S(16));
                using (var pen = new Pen(Theme.Border, 1))
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x84)
                {
                    base.WndProc(ref m);
                    if ((int)m.Result == 1) m.Result = (IntPtr)2;
                    return;
                }
                base.WndProc(ref m);
            }
        }

        // ================= 点选取点 =================

        /// <summary>覆盖在游戏画面上的取点遮罩：点一下记录坐标，Esc 取消</summary>
        class PointPickerForm : Form
        {
            readonly GamePanel _gp;
            Point _mouse = new Point(-1, -1);
            public Point Picked;
            public string Button = "left";

            public PointPickerForm(GamePanel gp, Rectangle rect)
            {
                _gp = gp;
                AutoScaleMode = AutoScaleMode.None;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                Bounds = rect;
                TopMost = true;
                ShowInTaskbar = false;
                KeyPreview = true;
                BackColor = Color.FromArgb(10, 22, 44);
                Opacity = 0.4;
                Cursor = Cursors.Cross;
                DoubleBuffered = true;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                _mouse = e.Location;
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                Point screen = PointToScreen(e.Location);
                Point surf;
                if (!_gp.ScreenToSurface(screen, out surf)) return;
                Size sz = _gp.GetSurfaceSize();
                Picked = new Point(Math.Max(0, Math.Min(sz.Width - 1, surf.X)),
                                   Math.Max(0, Math.Min(sz.Height - 1, surf.Y)));
                Button = e.Button == MouseButtons.Right ? "right"
                       : e.Button == MouseButtons.Middle ? "middle" : "left";
                DialogResult = DialogResult.OK;
                Close();
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape)
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                    return;
                }
                base.OnKeyDown(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;

                string tip = "点击游戏画面选择位置 · Esc 取消";
                // 注意：Theme.GetFont 返回的是全局缓存实例，不能 using 释放，
                // 否则后续用同一字号/字体的对话框绘制会抛异常（表现为白底 + 红叉）。
                using (var f = Theme.UiFont("Segoe UI", 12F, FontStyle.Bold))
                {
                    var sz = g.MeasureString(tip, f);
                    float x = Math.Max(10, (Width - sz.Width) / 2), y = 14;
                    using (var b = new SolidBrush(Color.FromArgb(0, 0, 0)))
                        g.FillRectangle(b, x - 10, y - 6, sz.Width + 20, sz.Height + 12);
                    using (var b = new SolidBrush(Color.White))
                        g.DrawString(tip, f, b, x, y);
                }

                if (_mouse.X >= 0)
                {
                    using (var pen = new Pen(Color.FromArgb(255, 200, 80), 1))
                    {
                        g.DrawLine(pen, 0, _mouse.Y, Width, _mouse.Y);
                        g.DrawLine(pen, _mouse.X, 0, _mouse.X, Height);
                    }
                }
                using (var pen = new Pen(Color.FromArgb(255, 200, 80), 2))
                    g.DrawRectangle(pen, 1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            }
        }
    }
}
