// 备忘录：主窗口右侧的窄面板。启动时只读，点「编辑」进入编写模式，输入自动保存。
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DDTDesktop
{
    /// <summary>只读时不获得焦点（否则 Windows 一定会画输入竖线），并自己处理滚轮</summary>
    public class MemoBox : TextBox
    {
        public bool Locked;
        public event EventHandler WheelScrolled;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool HideCaret(IntPtr hWnd);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        protected override void WndProc(ref Message m)
        {
            const int WM_SETFOCUS = 0x0007;
            const int WM_MOUSEWHEEL = 0x020A;
            const int EM_LINESCROLL = 0x00B6;

            if (m.Msg == WM_SETFOCUS && Locked)
            {
                // 不调用基类：不建光标、不进入输入状态
                m.Result = IntPtr.Zero;
                HideCaret(Handle);
                return;
            }
            if (m.Msg == WM_MOUSEWHEEL)
            {
                int delta = (short)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                int lines = -(delta / 120) * 3;
                if (lines != 0)
                {
                    SendMessage(Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)lines);
                    if (WheelScrolled != null) WheelScrolled(this, EventArgs.Empty);
                }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }
    }

    public class MemoPanel : Panel
    {
        static readonly int HeadH = Dpi.S(40);
        static readonly int PanelW = Dpi.S(280);

        readonly MemoBox _box = new MemoBox();
        readonly IconButton _editBtn = new IconButton();
        readonly IconGlyphButton _closeBtn = new IconGlyphButton { Kind = Icons.Kind.Close };
        readonly Timer _saveTimer = new Timer();
        readonly ThinScrollBar _scroll = new ThinScrollBar();
        readonly string _path;
        bool _editing;

        public event EventHandler CloseRequested;

        public MemoPanel()
        {
            Dock = DockStyle.Fill;
            Width = PanelW;
            BackColor = Theme.Panel;
            Visible = false;

            _path = Paths.Data("memo.txt");

            var title = new Label
            {
                Text = "备忘录",
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 10F, FontStyle.Bold),
                Location = new Point(Dpi.S(14), Dpi.S(11)),
                AutoSize = true,
            };
            Controls.Add(title);

            _editBtn.Text = "编辑";
            _editBtn.Font = Theme.UiFont("Segoe UI", 9F);
            _editBtn.Size = new Size(Dpi.S(56), Dpi.S(26));
            _editBtn.ForeColor = Theme.TextMain;
            _editBtn.BackColor = Theme.Card;
            _editBtn.FlatStyle = FlatStyle.Flat;
            _editBtn.FlatAppearance.BorderSize = 0;
            _editBtn.Click += delegate { ToggleEdit(); };
            Controls.Add(_editBtn);

            _closeBtn.Text = "\uE8BB";
            _closeBtn.Size = new Size(Dpi.S(30), Dpi.S(26));
            _closeBtn.ForeColor = Theme.TextDim;
            _closeBtn.BackColor = Theme.Panel;
            _closeBtn.FlatStyle = FlatStyle.Flat;
            _closeBtn.FlatAppearance.BorderSize = 0;
            _closeBtn.Click += delegate { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); };
            // 关闭按钮已移到右侧选项卡 tab 上（×），面板内不再显示 _closeBtn.Visible = false;

            _box.Multiline = true;
            _box.BorderStyle = BorderStyle.None;
            _box.BackColor = Theme.Panel;
            _box.ForeColor = Theme.TextMain;
            _box.Font = Theme.UiFont("Microsoft YaHei UI", 9.5F);
            _box.ScrollBars = ScrollBars.None;   // 用自绘窄滚动条
            _box.WordWrap = true;
            _box.ReadOnly = true;
            _box.ShortcutsEnabled = true;
            _box.TabStop = false;
            _box.TextChanged += delegate
            {
                UpdateScroll();
                if (!_editing) return;
                _saveTimer.Stop();
                _saveTimer.Start();
            };
            Controls.Add(_box);

            _scroll.Width = 6;
            _scroll.Dock = DockStyle.Right;
            _scroll.ValueChanged += delegate
            {
                int target = _scroll.Value;
                int cur = (int)SendMessage(_box.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
                if (target != cur)
                    SendMessage(_box.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)(target - cur));
            };
            Controls.Add(_scroll);

            _saveTimer.Interval = 800;
            _saveTimer.Tick += delegate { _saveTimer.Stop(); Save(); };

            _box.WheelScrolled += delegate { BeginInvoke((Action)UpdateScroll); };
            Load();
            ApplyMode();
            UpdateScroll();
        }

        void Load()
        {
            string text = null;
            try
            {
                if (File.Exists(_path)) text = File.ReadAllText(_path, System.Text.Encoding.UTF8);
            }
            catch { }

            // 空备忘录、还是旧版欢迎语 / 旧版默认内容 → 写入默认副本小抄（用户自己写过的内容不动）
            string seed = MemoDefaults.LegacySeed.Replace("\n", "\r\n").Trim();
            bool empty = string.IsNullOrWhiteSpace(text);
            bool legacy = !empty && (text.Trim() == seed || text.Trim() == MemoDefaults.LegacySeed.Trim());
            bool oldDefault = !empty && text.TrimStart().StartsWith(MemoDefaults.LegacyDefaultHead, StringComparison.Ordinal);
            if (empty || legacy || oldDefault)
            {
                _box.Text = MemoDefaults.Content.Replace("\r\n", "\n").Replace("\n", "\r\n");
                Save();
                return;
            }
            _box.Text = text;
        }

        void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                File.WriteAllText(_path, _box.Text ?? "", System.Text.Encoding.UTF8);
            }
            catch { }
        }

        void ToggleEdit()
        {
            if (_editing) { _saveTimer.Stop(); Save(); }
            _editing = !_editing;
            ApplyMode();
            if (_editing) { try { _box.Focus(); _box.SelectionStart = _box.TextLength; } catch { } }
        }

        void ApplyMode()
        {
            _box.ReadOnly = !_editing;
            _box.Locked = !_editing;
            _box.BackColor = Theme.Panel;   // 与备忘录面板底色（外面那圈）一致
            _editBtn.Text = _editing ? "完成" : "编辑";
            _editBtn.ForeColor = _editing ? Theme.AccentHover : Theme.TextMain;
            try { _box.TabStop = _editing; } catch { }
        }

        const int EM_GETFIRSTVISIBLELINE = 0xCE;
        const int EM_LINESCROLL = 0xB6;

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>根据文本行数与可视高度刷新窄滚动条（不需要时自动隐藏）</summary>
        void UpdateScroll()
        {
            try
            {
                if (_box == null || !_box.IsHandleCreated) return;
                int lineH = Math.Max(1, _box.Font.Height + 2);
                int visible = Math.Max(1, _box.ClientSize.Height / lineH);
                int total = _box.GetLineFromCharIndex(_box.TextLength) + 1;
                int first = (int)SendMessage(_box.Handle, EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero);
                _scroll.Configure(0, total, visible, first);
            }
            catch { }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int lines = -(e.Delta / 120) * 3;
            if (lines != 0)
            {
                SendMessage(_box.Handle, EM_LINESCROLL, IntPtr.Zero, (IntPtr)lines);
                UpdateScroll();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int w = Width;
            _closeBtn.Location = new Point(w - Dpi.S(38), Dpi.S(7));
            _editBtn.Location = new Point(w - Dpi.S(38) - Dpi.S(4) - _editBtn.Width, Dpi.S(7));
            _box.SetBounds(Dpi.S(12), HeadH + Dpi.S(2), Math.Max(Dpi.S(40), w - Dpi.S(24)), Math.Max(Dpi.S(40), Height - HeadH - Dpi.S(6)));
            _scroll.SetBounds(w - Dpi.S(7), HeadH + Dpi.S(4), Dpi.S(6), Math.Max(Dpi.S(20), Height - HeadH - Dpi.S(10)));
            UpdateScroll();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Border))
            {
                e.Graphics.DrawLine(pen, 0, 0, 0, Height);          // 左分隔线
                e.Graphics.DrawLine(pen, 0, HeadH - 1, Width, HeadH - 1); // 标题分隔线
            }
        }

        /// <summary>切到编辑模式（外部打开时用）</summary>
        public bool Editing { get { return _editing; } }

        public void FocusEdit()
        {
            if (!_editing) ToggleEdit();
        }
    }
}
