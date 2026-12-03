// 自绘标签条：🏠 工作台(固定首页) + 游戏标签（账号名 + 音量/刷新/关闭 三个图标按钮，标签大一号）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class TabBar : Control
    {
        public const int HomeIndex = -1;

        readonly List<string> _titles = new List<string>();
        readonly List<string> _badges = new List<string>();
        readonly List<bool> _muted = new List<bool>();
        int _selected = HomeIndex;
        int _hotIndex = -2;  // 悬停的 tab（-2 无，-1 首页, >=0 游戏）
        int _hotIcon = 0;    // 0 无 / 1 音量 / 2 刷新 / 3 关闭
        int _hotIconIdx = -1;

        // 标签拖动换位状态
        int _pressIdx = -2;
        Point _pressPt;
        bool _dragging;
        int _dragTarget = -1;
        bool _suppressClick;
        int _dragX;            // 拖动中标签的左边缘（跟随鼠标）
        int _dragGrabDX;       // 按下点相对标签左边缘的偏移
        float[] _off;          // 每个标签的动画位移（平滑滑动让出空位）
        Timer _animTimer;

        // 窗口控制按钮（合并进标题栏：右侧依次 最小化 / 尺寸切换 / 关闭）
        readonly RoundedButton _updBtn = new RoundedButton();  // 有新版本时显示绿色椭圆标签
        readonly IconButton _speedBtn = new IconButton();   // 已隐藏：变速改为按标签页独立
        readonly AssistButton _assistBtn = new AssistButton();  // 多开助手（托管面板），高亮+图标
        readonly IconGlyphButton _toolBtn = new IconGlyphButton { Kind = Icons.Kind.Toolbox };    // 工具箱（备忘录等）
        readonly RoundedButton _bossBtn = new RoundedButton();  // 购买 Boss 战（红色圆角）
        readonly IconGlyphButton _setBtn = new IconGlyphButton { Kind = Icons.Kind.Settings };
        readonly IconGlyphButton _minBtn = new IconGlyphButton { Kind = Icons.Kind.Minimize };
        readonly IconGlyphButton _sizeBtn = new IconGlyphButton { Kind = Icons.Kind.Maximize };
        readonly IconGlyphButton _closeBtn = new IconGlyphButton { Kind = Icons.Kind.Close };

        public event EventHandler<int> TabSelected;
        public event EventHandler<int> TabCloseRequested;
        public event EventHandler<int> TabReloadRequested;
        public event EventHandler<int> TabMuteToggleRequested;
        /// <summary>标签被拖动换位：参数为 {原索引, 新索引}。显示层已自行调整，调用方只需同步自己的列表。</summary>
        public event EventHandler<int[]> TabMoveRequested;
        /// <summary>倍速变化（1.0~3.0）</summary>
        public event Action<double> SpeedChanged;
        /// <summary>工具箱 → 备忘录 / 屏距计算 / 自动过回合</summary>
        public event EventHandler MemoRequested;
        public event EventHandler CalcRequested;
        public event EventHandler PowerRequested;
        public event EventHandler RecordRequested;
        public event EventHandler PassRequested;   // 保留：多开助手按钮走这里
        public event EventHandler AssistRequested; // 顶部「多开助手」按钮
        public event EventHandler BossRequested;   // 顶部「购买 Boss 战」按钮
        public event EventHandler SettingsRequested;
        public event EventHandler MinimizeRequested;
        public event EventHandler SizeToggleRequested;
        public event EventHandler CloseRequested;

        static readonly int HomeW = Dpi.S(104);
        static readonly int TabMaxW = Dpi.S(200);
        static readonly int TabMinW = Dpi.S(64);   // 再窄就只剩关闭按钮，没意义
        static readonly int TabH = Dpi.S(40);
        static readonly int IconW = Dpi.S(24);
        static readonly int CloseW = Dpi.S(22);

        /// <summary>
        /// 标签宽度自适应：可用区 = 右侧按钮组左边界 - 账号库宽度。
        /// 之前写死 200，默认 1000px 窗口下第 3 个标签就会压到「多开助手/Boss」按钮上。
        /// </summary>
        int TabW
        {
            get
            {
                int count = _titles.Count;
                if (count <= 0) return TabMaxW;

                // 右侧按钮组最左边界（Boss 键最靠左；更新徽标出现时再往左让）
                int right = Width - Dpi.S(8) - Dpi.S(420);
                if (_updBtn.Visible && _updBtn.Left < right) right = _updBtn.Left;

                int avail = right - HomeW - 8;
                if (avail < TabMinW) avail = TabMinW;
                int w = avail / count;
                if (w > TabMaxW) w = TabMaxW;
                if (w < TabMinW) w = TabMinW;
                return w;
            }
        }


        // 活跃标签浅色背景（Chrome 风格）
        static readonly Color TabActive = Color.FromArgb(56, 62, 80);
        static readonly Color BadgeGreen = Color.FromArgb(46, 168, 94);
        static readonly Color BadgeGreenDim = Color.FromArgb(30, 128, 70);
        readonly Timer _updBlink = new Timer { Interval = 600 };
        bool _updBlinkOn = true;

        public TabBar()
        {
            Dock = DockStyle.Top;
            Height = TabH;
            BackColor = Theme.Bg;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;

            _updBtn.Radius = 11f;                       // 高度一半，椭圆胶囊
            _updBtn.Text = "登录器更新";
            _updBtn.BackColor = BadgeGreen;
            _updBtn.ForeColor = Color.White;
            _updBtn.FlatAppearance.MouseOverBackColor = Color.FromArgb(58, 190, 110);
            _updBtn.Visible = false;
            _updBlink.Tick += delegate
            {
                _updBlinkOn = !_updBlinkOn;
                _updBtn.BackColor = _updBlinkOn ? BadgeGreen : BadgeGreenDim;
                _updBtn.Invalidate();
            };
            _updBtn.Click += delegate
            {
                if (_updUrl.Length == 0) return;
                UpdateDialog.Show(this, _updVersion, _updUrl, _updNotes);
            };

            foreach (var b in new[] { _updBtn, _speedBtn, _assistBtn, _bossBtn, _toolBtn, _setBtn, _minBtn, _sizeBtn, _closeBtn })
            {
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = Theme.CardHover;
                b.BackColor = Theme.Bg;
                b.ForeColor = Theme.TextDim;
                b.Cursor = Cursors.Hand;
                b.Size = new Size(Dpi.S(36), Dpi.S(28));
                Controls.Add(b);
            }
            _updBtn.Font = Theme.UiFont("Microsoft YaHei UI", 8.5F, FontStyle.Bold);
            _updBtn.ForeColor = Color.White;
            FitUpdateBadge();   // 宽度随文字长度自适应

            _speedBtn.Visible = false;                    // 全局倍速已废弃
            _assistBtn.Font = Theme.UiFont("Microsoft YaHei UI", 8.5F, FontStyle.Bold);
            _assistBtn.Size = new Size(Dpi.S(96), Dpi.S(28));
            _assistBtn.BackColor = Theme.Accent;
            _assistBtn.ForeColor = Color.White;
            _assistBtn.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
            _assistBtn.Click += delegate { if (AssistRequested != null) AssistRequested(this, EventArgs.Empty); };
            _bossBtn.Text = "购买 Boss 战";
            _bossBtn.Font = Theme.UiFont("Microsoft YaHei UI", 8.5F, FontStyle.Bold);
            _bossBtn.Size = new Size(Dpi.S(112), Dpi.S(28));
            _bossBtn.BackColor = Color.FromArgb(190, 62, 62);
            _bossBtn.ForeColor = Color.White;
            _bossBtn.FlatAppearance.MouseOverBackColor = Color.FromArgb(216, 84, 84);
            _bossBtn.Click += delegate { if (BossRequested != null) BossRequested(this, EventArgs.Empty); };

            _toolBtn.Click += delegate { ShowToolboxMenu(); };
            _setBtn.Click += delegate { if (SettingsRequested != null) SettingsRequested(this, EventArgs.Empty); };
            _minBtn.Click += delegate { if (MinimizeRequested != null) MinimizeRequested(this, EventArgs.Empty); };
            _sizeBtn.Click += delegate { if (SizeToggleRequested != null) SizeToggleRequested(this, EventArgs.Empty); };
            _closeBtn.Click += delegate { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); };
            _closeBtn.MouseEnter += delegate { _closeBtn.ForeColor = Theme.Err; };
            _closeBtn.MouseLeave += delegate { _closeBtn.ForeColor = Theme.TextDim; };

            LayoutWindowButtons();

            _animTimer = new Timer { Interval = 16 };
            _animTimer.Tick += delegate { PumpAnimation(); };
        }

        void LayoutWindowButtons()
        {
            int right = Width - Dpi.S(8);
            _closeBtn.Location = new Point(right - Dpi.S(36), Dpi.S(6));
            _sizeBtn.Location = new Point(right - Dpi.S(74), Dpi.S(6));
            _minBtn.Location = new Point(right - Dpi.S(112), Dpi.S(6));
            _setBtn.Location = new Point(right - Dpi.S(150), Dpi.S(6)); // 设置按钮在最小化左侧
            _toolBtn.Location = new Point(right - Dpi.S(188), Dpi.S(6));    // 工具箱在设置左侧
            _assistBtn.Location = new Point(right - Dpi.S(286), Dpi.S(6));  // 多开助手（图标+文字）在工具箱左侧
            _bossBtn.Location = new Point(right - Dpi.S(420), Dpi.S(6));    // 购买 Boss 战（红色）在多开助手左侧
            // 更新徽标紧贴在「购买 Boss 战」左侧（原来写死 right-300，会与 86px 宽的助手按钮重叠 20px；
            // 助手左侧的空隙只有 22px，放不下 34px 的徽标，所以继续往左让）
            _updBtn.Location = new Point(_bossBtn.Left - _updBtn.Width - Dpi.S(8),
                                         (Height - _updBtn.Height) / 2);
        }

        double _speed = 1.0;
        double _speedApplied = 1.0;
        readonly Timer _speedDebounce = new Timer();

        public double Speed { get { return _speed; } }

        public void SetSpeed(double v, bool notify)
        {
            if (v < 1.0) v = 1.0;
            if (v > 3.0) v = 3.0;
            _speed = v;
            _speedBtn.Text = v.ToString("0.0") + "x";
            _speedBtn.ForeColor = v > 1.001 ? Theme.AccentHover : Theme.TextDim;
            if (notify && SpeedChanged != null) { _speedApplied = v; SpeedChanged(v); }
        }

        void CommitSpeed()
        {
            if (SpeedChanged == null) return;
            if (Math.Abs(_speed - _speedApplied) < 0.001) return;
            _speedApplied = _speed;
            SpeedChanged(_speed);
        }

        void ShowToolboxMenu()
        {
            var menu = new ContextMenuStrip { ShowImageMargin = false, BackColor = Theme.Panel };
            menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColorTable()); // 高亮不再用系统亮蓝

            // 屏距计算默认隐藏：需在设置→关于里连点项目名 10 次后勾选启用
            if (Settings.Current.CalcEnabled)
            {
                var calc = new ToolStripMenuItem("屏距计算") { ForeColor = Theme.TextMain };
                calc.Click += delegate { if (CalcRequested != null) CalcRequested(this, EventArgs.Empty); };
                menu.Items.Add(calc);
            }

            var power = new ToolStripMenuItem("力度帮打") { ForeColor = Theme.TextMain };
            power.Click += delegate { if (PowerRequested != null) PowerRequested(this, EventArgs.Empty); };
            menu.Items.Add(power);

            var rec = new ToolStripMenuItem("操作录制") { ForeColor = Theme.TextMain };
            rec.Click += delegate { if (RecordRequested != null) RecordRequested(this, EventArgs.Empty); };
            menu.Items.Add(rec);

            var memo = new ToolStripMenuItem("备忘录") { ForeColor = Theme.TextMain };
            memo.Click += delegate { if (MemoRequested != null) MemoRequested(this, EventArgs.Empty); };
            menu.Items.Add(memo);
            menu.Show(_toolBtn, new Point(0, _toolBtn.Height + Dpi.S(2)));
        }

        void ShowSpeedMenu()
        {
            var menu = new ContextMenuStrip { ShowImageMargin = false, BackColor = Theme.Panel };
            var panel = new Panel { Size = new Size(Dpi.S(268), Dpi.S(126)), BackColor = Theme.Panel };

            var label = new Label
            {
                Text = "全局加速 " + _speed.ToString("0.0") + "x",
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 9.5F, FontStyle.Bold),
                Location = new Point(Dpi.S(12), Dpi.S(8)),
                AutoSize = true,
            };
            var hint = new Label
            {
                Text = "风险提示：变速可能造成音画不同步、掉线或被判定异常",
                ForeColor = Color.FromArgb(200, 160, 120),
                Font = Theme.UiFont("Segoe UI", 8.5F),
                Location = new Point(Dpi.S(12), Dpi.S(84)),
                Size = new Size(Dpi.S(244), Dpi.S(34)),
            };
            var tickLo = new Label
            {
                Text = "1.0x",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 8F),
                Location = new Point(Dpi.S(14), Dpi.S(60)),
                AutoSize = true,
            };
            var tickHi = new Label
            {
                Text = "3.0x",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 8F),
                Location = new Point(Dpi.S(228), Dpi.S(60)),
                AutoSize = true,
            };
            var bar = new TrackBar
            {
                Minimum = 2,                      // 2..6 → 1.0x..3.0x，步长 0.5
                Maximum = 6,
                Value = (int)Math.Round(_speed * 2),
                TickFrequency = 1,
                SmallChange = 1,
                LargeChange = 1,
                TickStyle = TickStyle.BottomRight,
                Location = new Point(Dpi.S(8), Dpi.S(28)),
                Size = new Size(Dpi.S(252), Dpi.S(34)),
            };
            // 拖动过程中只更新显示，松手（或键盘停顿 400ms）后再应用变速，避免连续注入/抖动
            _speedDebounce.Interval = 400;
            _speedDebounce.Tick += delegate { _speedDebounce.Stop(); CommitSpeed(); };

            bar.ValueChanged += delegate
            {
                double v = bar.Value / 2.0;
                label.Text = "全局加速 " + v.ToString("0.0") + "x";
                SetSpeed(v, false);
                _speedDebounce.Stop();
                _speedDebounce.Start();
            };
            // 点击轨道直接跳到点击位置（默认行为是按 LargeChange 整块跳，体验很差）
            bar.MouseDown += delegate (object s3, MouseEventArgs me)
            {
                if (me.Button != MouseButtons.Left) return;
                int span = bar.Maximum - bar.Minimum;
                const int thumb = 12;
                int usable = Math.Max(1, bar.Width - thumb);
                int thumbCenter = thumb / 2 + (int)Math.Round((double)(bar.Value - bar.Minimum) / span * usable);
                if (Math.Abs(me.X - thumbCenter) <= thumb / 2 + 1) return;   // 按在滑块本体上：交给拖拽
                int x = Math.Max(0, Math.Min(usable, me.X - thumb / 2));
                int target = bar.Minimum + (int)Math.Round((double)x / usable * span);
                if (target < bar.Minimum) target = bar.Minimum;
                if (target > bar.Maximum) target = bar.Maximum;
                bar.Value = target;
            };
            bar.MouseUp += delegate { _speedDebounce.Stop(); CommitSpeed(); };
            bar.MouseCaptureChanged += delegate
            {
                if (!bar.Capture) { _speedDebounce.Stop(); CommitSpeed(); }
            };

            var reset = new IconButton
            {
                Text = "重置",
                Font = Theme.UiFont("Segoe UI", 8.5F),
                Size = new Size(Dpi.S(52), Dpi.S(24)),
                Location = new Point(Dpi.S(196), Dpi.S(4)),
                ForeColor = Theme.TextDim,
                BackColor = Theme.Card,
                FlatStyle = FlatStyle.Flat,
            };
            reset.FlatAppearance.BorderSize = 0;
            reset.Click += delegate
            {
                bar.Value = 2;             // 回到 1.0x
                _speedDebounce.Stop();
                CommitSpeed();
            };
            panel.Controls.Add(reset);

            panel.Controls.Add(label);
            panel.Controls.Add(bar);
            panel.Controls.Add(tickLo);
            panel.Controls.Add(tickHi);
            panel.Controls.Add(hint);
            menu.Items.Add(new ToolStripControlHost(panel) { AutoSize = false, Size = panel.Size });
            menu.Show(_speedBtn, new Point(0, _speedBtn.Height + Dpi.S(2)));
        }

        /// <summary>同步尺寸切换图标：完整窗口显示「还原」，最小窗口显示「最大化」</summary>
        /// <summary>有新版本：标题栏出现「新」徽标，点击打开下载页</summary>
        public void ShowUpdateBadge(string version, string url, string notes)
        {
            _updVersion = version ?? "";
            _updUrl = url ?? "";
            _updNotes = notes ?? "";
            _updBtn.Text = "登录器更新";
            FitUpdateBadge();
            _updBtnOn();
            LayoutWindowButtons();
        }

        void _updBtnOn()
        {
            _updBtn.Visible = true;
            _updBlinkOn = true;
            _updBtn.BackColor = BadgeGreen;
            _updBtn.Invalidate();
            _updBlink.Start();
        }

        public void ClearUpdateBadge()
        {
            _updBlink.Stop();
            _updBtn.Visible = false;
        }

        /// <summary>按当前文字实测宽度调整胶囊宽度（不同 DPI/字体下都不会出现省略号）</summary>
        void FitUpdateBadge()
        {
            string t = _updBtn.Text ?? "";
            Size sz = TextRenderer.MeasureText(t, _updBtn.Font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            int w = Math.Max(Dpi.S(72), sz.Width + Dpi.S(24));
            _updBtn.Size = new Size(w, Dpi.S(22));
            _updBtn.Radius = 11f;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _updBlink.Stop(); _updBlink.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        string _updUrl = "";
        string _updVersion = "";
        string _updNotes = "";

        public void SetFullscreen(bool full)
        {
            _sizeBtn.Kind = full ? Icons.Kind.Restore : Icons.Kind.Maximize;
            _sizeBtn.Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutWindowButtons();
        }

        public int GameTabCount
        {
            get { return _titles.Count; }
        }

        void EnsureOffsets()
        {
            if (_off == null || _off.Length != _titles.Count) _off = new float[_titles.Count];
        }

        /// <summary>拖动时其它标签的目标位移：右移腾位 / 左移补位</summary>
        float TargetOffset(int i)
        {
            if (!_dragging || _pressIdx < 0 || _dragTarget < 0 || i == _pressIdx) return 0f;
            if (_pressIdx < _dragTarget && i > _pressIdx && i <= _dragTarget) return -TabW;
            if (_pressIdx > _dragTarget && i >= _dragTarget && i < _pressIdx) return TabW;
            return 0f;
        }

        void PumpAnimation()
        {
            EnsureOffsets();
            bool moving = false;
            for (int i = 0; i < _titles.Count; i++)
            {
                float target = TargetOffset(i);
                float d = target - _off[i];
                if (Math.Abs(d) < 0.6f) _off[i] = target;
                else { _off[i] += d * 0.35f; moving = true; }
            }
            Invalidate();
            if (!moving && !_dragging) _animTimer.Stop();
        }

        bool Animating
        {
            get
            {
                if (_dragging) return true;
                if (_off == null) return false;
                for (int i = 0; i < _off.Length; i++) if (Math.Abs(_off[i]) > 0.5f) return true;
                return false;
            }
        }

        public void AddTab(string title)
        {
            _titles.Add(title);
            _muted.Add(false);
            _badges.Add("");
            EnsureOffsets();
            Selected = _titles.Count - 1;
            Invalidate();
        }

        public void SetTabTitle(int idx, string title)
        {
            if (idx >= 0 && idx < _titles.Count) { _titles[idx] = title; Invalidate(); }
        }

        public void SetMuted(int idx, bool muted)
        {
            if (idx >= 0 && idx < _muted.Count) { _muted[idx] = muted; Invalidate(); }
        }

        /// <summary>标签右侧轻量状态角标（"托管" / "自埋" / "2.0x"），空字符串表示不显示</summary>
        public void SetBadge(int idx, string text)
        {
            if (idx < 0) return;
            while (_badges.Count <= idx) _badges.Add("");
            if (_badges[idx] == (text ?? "")) return;
            _badges[idx] = text ?? "";
            Invalidate();
        }

        public void RemoveTab(int idx)
        {
            if (idx < 0 || idx >= _titles.Count) return;
            _titles.RemoveAt(idx);
            _muted.RemoveAt(idx);
            if (idx < _badges.Count) _badges.RemoveAt(idx);
            EnsureOffsets();
            if (_selected == idx) Selected = HomeIndex;
            else if (_selected > idx) Selected--;
            Invalidate();
        }

        public new int Selected
        {
            get { return _selected; }
            set
            {
                _selected = value;
                Invalidate();
                if (TabSelected != null) TabSelected(this, _selected);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ReleaseCapture();

        /// <summary>
        /// 标题栏拖动：标签/图标/按钮照常点击，只有标签栏的**空白区域**当作标题栏可拖动窗口。
        /// 注意 HTCAPTION 只用来让 Windows 判定"这里是标题栏"，真正拖动必须转交给顶层窗体：
        /// 直接让 DefWindowProc 处理 WM_NCLBUTTONDOWN 会把**子控件自己**移走（标题栏被拖跑的元凶）。
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84 /*WM_NCHITTEST*/)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1 /*HTCLIENT*/)
                {
                    int lp = m.LParam.ToInt32();
                    var screen = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                    var pt = PointToClient(screen);
                    if (pt.Y >= 0 && pt.Y < TabH && HitTest(pt) == -2) // -2 = 不在任何标签上
                        m.Result = (IntPtr)2 /*HTCAPTION*/;
                }
                return;
            }
            if (m.Msg == 0xA1 /*WM_NCLBUTTONDOWN*/ && (int)m.WParam == 2 /*HTCAPTION*/)
            {
                var form = FindForm();
                if (form != null)
                {
                    ReleaseCapture();                                   // 松开子控件的鼠标捕获
                    SendMessage(form.Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // 让顶层窗体进入系统移动循环
                }
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == 0xA3 /*WM_NCLBUTTONDBLCLK*/)
            {
                // 拖动区双击不做最大化
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>交换标签显示顺序（含静音状态与当前选中索引的跟随）</summary>
        public void MoveTab(int from, int to)
        {
            if (from < 0 || from >= _titles.Count || to < 0 || to >= _titles.Count || from == to) return;
            string title = _titles[from];
            bool muted = _muted[from];
            string badge = _badges.Count > from ? _badges[from] : "";
            _titles.RemoveAt(from); _titles.Insert(to, title);
            _muted.RemoveAt(from); _muted.Insert(to, muted);
            if (_badges.Count > from) { _badges.RemoveAt(from); _badges.Insert(Math.Min(to, _badges.Count), badge); }
            EnsureOffsets();
            if (_selected == from) _selected = to;
            else if (from < _selected && to >= _selected) _selected--;
            else if (from > _selected && to <= _selected) _selected++;
            Invalidate();
        }

        int HitTest(Point p)
        {
            if (p.X < HomeW) return HomeIndex;
            int x = HomeW;
            for (int i = 0; i < _titles.Count; i++)
            {
                if (p.X >= x && p.X < x + TabW) return i;
                x += TabW;
            }
            return -2;
        }

        // 图标区域（右起：关闭 / 音量 / 刷新）
        Rectangle CloseRect(int idx)
        {
            int x0 = HomeW + idx * TabW;
            return new Rectangle(x0 + TabW - Dpi.S(8) - CloseW, Dpi.S(8), CloseW, TabH - Dpi.S(16));
        }

        Rectangle MuteRect(int idx)
        {
            var c = CloseRect(idx);
            return new Rectangle(c.X - Dpi.S(4) - IconW, c.Y, IconW, c.Height);
        }

        Rectangle ReloadRect(int idx)
        {
            var m = MuteRect(idx);
            return new Rectangle(m.X - Dpi.S(2) - IconW, m.Y, IconW, m.Height);
        }

        int HitIcon(Point p, int idx)
        {
            if (idx < 0) return 0;
            if (CloseRect(idx).Contains(p)) return 3;
            // 与绘制保持一致：多开时非活跃标签没有音量/刷新图标
            if (_titles.Count > 1 && idx != _selected) return 0;
            if (MuteRect(idx).Contains(p)) return 1;
            if (ReloadRect(idx).Contains(p)) return 2;
            return 0;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = HitTest(e.Location);
            if (idx < 0 || HitIcon(e.Location, idx) != 0) { _pressIdx = -2; return; }
            _pressIdx = idx;
            _pressPt = e.Location;
            _dragging = false;
            _dragTarget = idx;
            _dragGrabDX = e.Location.X - (HomeW + idx * TabW);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = e.Location;

            // 拖动换位：按住标签横向移动超过 6px 才进入拖动态（避免影响单击切换）
            if (_pressIdx >= 0 && (e.Button & MouseButtons.Left) != 0)
            {
                if (!_dragging && (Math.Abs(p.X - _pressPt.X) > Dpi.S(6) || Math.Abs(p.Y - _pressPt.Y) > Dpi.S(6)))
                    _dragging = true;
                if (_dragging)
                {
                    int n = _titles.Count;
                    int to = (int)Math.Floor((p.X - HomeW) / (double)TabW);
                    if (to < 0) to = 0;
                    if (to > n - 1) to = n - 1;
                    _dragTarget = to;
                    // 标签左边缘跟随鼠标，限制在标签带范围内
                    int minX = HomeW;
                    int maxX = HomeW + (n - 1) * TabW;
                    _dragX = Math.Max(minX, Math.Min(maxX, p.X - _dragGrabDX));
                    _hotIndex = -2; _hotIcon = 0; _hotIconIdx = -1;
                    Cursor = Cursors.SizeWE;
                    if (!_animTimer.Enabled) _animTimer.Start();
                    Invalidate();
                    return;
                }
            }

            int idx = HitTest(p);
            int newHot = (idx == -2) ? -2 : idx;
            int icon = HitIcon(p, idx);
            if (newHot != _hotIndex || icon != _hotIcon || idx != _hotIconIdx)
            {
                _hotIndex = newHot;
                _hotIcon = icon;
                _hotIconIdx = (icon != 0) ? idx : -1;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            bool moved = _dragging && _pressIdx >= 0 && _dragTarget >= 0 && _dragTarget != _pressIdx;
            int from = _pressIdx, to = _dragTarget;
            int dropX = _dragX;
            _pressIdx = -2;
            _dragging = false;
            _dragTarget = -1;
            Cursor = Cursors.Hand;
            if (moved)
            {
                _suppressClick = true;   // 拖动结束后的那次 click 不再当成切换
                MoveTab(from, to);
                // 其它标签已滑到位，位移清零；被拖的那个从鼠标位置滑回自己的槽位
                EnsureOffsets();
                for (int i = 0; i < _off.Length; i++) _off[i] = 0f;
                _off[to] = dropX - (HomeW + to * TabW);
                if (TabMoveRequested != null) TabMoveRequested(this, new int[] { from, to });
            }
            if (!_animTimer.Enabled) _animTimer.Start();
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_dragging) return;      // 拖动中移出控件不算离开
            _hotIndex = -2; _hotIcon = 0; _hotIconIdx = -1;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (_suppressClick) { _suppressClick = false; return; }
            if (e.Button != MouseButtons.Left) return;
            var p = e.Location;
            int idx = HitTest(p);
            if (idx == -2) return;
            int icon = HitIcon(p, idx);
            if (icon == 3)
            {
                if (TabCloseRequested != null) TabCloseRequested(this, idx);
                return;
            }
            if (icon == 2)
            {
                if (TabReloadRequested != null) TabReloadRequested(this, idx);
                return;
            }
            if (icon == 1)
            {
                if (TabMuteToggleRequested != null) TabMuteToggleRequested(this, idx);
                return;
            }
            if (idx != _selected) Selected = idx;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Bg))
                g.FillRectangle(b, 0, 0, Width, Height);

            EnsureOffsets();
            bool animating = Animating;

            DrawTab(g, 0, HomeW, "账号库", _selected == HomeIndex, _hotIndex == HomeIndex, false, -1);

            // 普通标签：按动画位移绘制（拖动时其它标签平滑让位/补位）
            for (int i = 0; i < _titles.Count; i++)
            {
                if (_dragging && i == _pressIdx) continue;   // 被拖的那个最后画在鼠标下
                int x = HomeW + i * TabW + (int)Math.Round(_off[i]);
                DrawTab(g, x, TabW, _titles[i], _selected == i, _hotIndex == i, true, i);
            }

            // Chrome 风格分隔线：动画/拖动期间不画，避免和相邻标签错位
            if (!animating)
            {
                using (var pen = new Pen(Theme.Border, 1))
                {
                    int x = HomeW;
                    for (int i = 0; i < _titles.Count; i++)
                    {
                        bool leftActive = (i == 0) ? (_selected == HomeIndex) : (_selected == i - 1);
                        bool rightActive = (_selected == i);
                        bool leftHot = (i == 0) ? (_hotIndex == HomeIndex) : (_hotIndex == i - 1);
                        bool rightHot = (_hotIndex == i);
                        if (!leftActive && !rightActive && !leftHot && !rightHot)
                            g.DrawLine(pen, x, Dpi.S(12), x, Height - Dpi.S(12));
                        x += TabW;
                    }
                }
            }

            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, 0, Height - Dpi.S(1), Width, Height - Dpi.S(1));

            // 被拖动的标签：跟手绘制在最上层，带一点"抬起"阴影
            if (_dragging && _pressIdx >= 0 && _pressIdx < _titles.Count)
            {
                var shadow = new Rectangle(_dragX + Dpi.S(3), Dpi.S(6), TabW - Dpi.S(4), Height - Dpi.S(10));
                using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                    Theme.FillRounded(g, shadow, 5, b.Color);
                DrawTab(g, _dragX, TabW, _titles[_pressIdx], _selected == _pressIdx, false, true, _pressIdx);
                Theme.DrawRounded(g, new RectangleF(_dragX + Dpi.S(2), Dpi.S(3), TabW - Dpi.S(4), Height - Dpi.S(7)), 5, Theme.AccentHover, 1.5f);
            }
        }

        void DrawTab(Graphics g, int x, int w, string title, bool selected, bool hot, bool closable, int idx)
        {
            var rect = new RectangleF(x + Dpi.S(2), Dpi.S(3), w - Dpi.S(4), Height - Dpi.S(7));
            Color bg = selected ? TabActive : (hot ? Theme.Card : Theme.Bg);
            Theme.FillRounded(g, rect, 5, bg);

            Color tc = selected ? Theme.TextMain : Theme.TextDim;
            if (idx == HomeIndex)
            {
                // 首页：MDL2 小房子图标 + 文字（emoji 🏠 在 GDI 下会渲染成方框）
                using (var b = new SolidBrush(tc))
                    Icons.Draw(g, Icons.Kind.Home,
                        new RectangleF(x + Dpi.S(13), Dpi.S(10), Dpi.S(16), Dpi.S(16)), tc, 1f);
                using (var b = new SolidBrush(tc))
                    g.DrawString("账号库", Theme.GetFont("Segoe UI", 10F, selected ? FontStyle.Bold : FontStyle.Regular), b, x + Dpi.S(38), Dpi.S(9));
                return;
            }

            // 多开时非活跃标签不显示 音量/刷新（避免一排标签挤满小图标），只保留关闭
            // 宽度不足时（多开标签被压窄）只保留关闭按钮，否则图标会画到标签外
            bool showAudioIcons = closable && w >= Dpi.S(150) && (_titles.Count <= 1 || selected);
            int closeX = x + w - Dpi.S(8) - CloseW;
            int muteX = closeX - Dpi.S(4) - IconW;
            int reloadX = muteX - Dpi.S(2) - IconW;
            int iconLeft = showAudioIcons ? reloadX : closeX;
            string badge = (idx >= 0 && idx < _badges.Count) ? _badges[idx] : "";
            var fBadge = Theme.GetFont("Segoe UI", 7.5F);
            int badgeW = 0;
            if (!string.IsNullOrEmpty(badge) && w >= Dpi.S(120))
                badgeW = (int)Math.Ceiling(g.MeasureString(badge, fBadge).Width) + Dpi.S(6);
            int textW = closable ? Math.Max(Dpi.S(6), iconLeft - (x + Dpi.S(12)) - Dpi.S(6) - badgeW) : Math.Max(Dpi.S(6), w - Dpi.S(24));
            using (var b = new SolidBrush(tc))
                g.DrawString(title, Theme.GetFont("Segoe UI", 10F, selected ? FontStyle.Bold : FontStyle.Regular),
                    b, new RectangleF(x + Dpi.S(12), 0, textW, Height), Theme.SfEllipsisCenter);

            if (badgeW > 0)
                using (var b = new SolidBrush(Theme.TextDim))
                    g.DrawString(badge, fBadge, b,
                        new RectangleF(iconLeft - badgeW, 0, badgeW - Dpi.S(2), Height), Theme.SfEllipsisCenter);

            if (closable)
            {
                if (showAudioIcons)
                {
                    DrawIcon(g, new Rectangle(reloadX, Dpi.S(8), IconW, TabH - Dpi.S(16)), Icons.Kind.Refresh, (hot && _hotIcon == 2 && _hotIconIdx == idx), tc);
                    DrawIcon(g, new Rectangle(muteX, Dpi.S(8), IconW, TabH - Dpi.S(16)), _muted[idx] ? Icons.Kind.Mute : Icons.Kind.Sound, (hot && _hotIcon == 1 && _hotIconIdx == idx), tc);
                }
                DrawIcon(g, new Rectangle(closeX, Dpi.S(8), CloseW, TabH - Dpi.S(16)), Icons.Kind.Close, (hot && _hotIcon == 3 && _hotIconIdx == idx), tc);
            }
        }

        void DrawIcon(Graphics g, Rectangle r, Icons.Kind kind, bool hot, Color normal)
        {
            Icons.Draw(g, kind, r, hot ? Theme.Accent : normal, 1f);
        }


    }
}
