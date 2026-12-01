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
        readonly IconButton _updBtn = new IconButton();     // 有新版本时显示「新」徽标
        readonly IconButton _speedBtn = new IconButton();   // 已隐藏：变速改为按标签页独立
        readonly AssistButton _assistBtn = new AssistButton();  // 多开助手（托管面板），高亮+图标
        readonly IconButton _toolBtn = new IconButton();    // 工具箱（备忘录等）
        readonly IconButton _setBtn = new IconButton();
        readonly IconButton _minBtn = new IconButton();
        readonly IconButton _sizeBtn = new IconButton();
        readonly IconButton _closeBtn = new IconButton();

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
        public event EventHandler PassRequested;   // 保留：多开助手按钮走这里
        public event EventHandler AssistRequested; // 顶部「多开助手」按钮
        public event EventHandler SettingsRequested;
        public event EventHandler MinimizeRequested;
        public event EventHandler SizeToggleRequested;
        public event EventHandler CloseRequested;

        const int HomeW = 104;
        const int TabW = 200;
        const int TabH = 40;
        const int IconW = 24;
        const int CloseW = 22;

        // Segoe MDL2 Assets
        const string ICON_SOUND = "\uE767";
        const string ICON_MUTE = "\uE74F";
        const string ICON_REFRESH = "\uE72C";
        const string ICON_CLOSE = "\uE8BB";

        // 活跃标签浅色背景（Chrome 风格）
        static readonly Color TabActive = Color.FromArgb(56, 62, 80);

        public TabBar()
        {
            Dock = DockStyle.Top;
            Height = TabH;
            BackColor = Theme.Bg;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;

            _updBtn.Size = new Size(34, 28);
            _updBtn.Text = "新";
            _updBtn.Visible = false;
            _updBtn.Click += delegate
            {
                if (_updUrl.Length > 0)
                {
                    try { System.Diagnostics.Process.Start(_updUrl); } catch { }
                }
            };

            foreach (var b in new[] { _updBtn, _speedBtn, _assistBtn, _toolBtn, _setBtn, _minBtn, _sizeBtn, _closeBtn })
            {
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.FlatAppearance.MouseOverBackColor = Theme.CardHover;
                b.BackColor = Theme.Bg;
                b.ForeColor = Theme.TextDim;
                b.Font = new Font("Segoe MDL2 Assets", 10.5F);
                b.Cursor = Cursors.Hand;
                b.Size = new Size(36, 28);
                Controls.Add(b);
            }
            _updBtn.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold);  // 循环统一设了 MDL2，中文字体要覆盖回来
            _setBtn.Text = "\uE713";   // Setting（齿轮）
            _minBtn.Text = "\uE921";   // ChromeMinimize
            _sizeBtn.Text = "\uE922";  // ChromeMaximize
            _closeBtn.Text = "\uE8BB"; // ChromeClose

            _speedBtn.Visible = false;                    // 全局倍速已废弃
            _assistBtn.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold);
            _assistBtn.Size = new Size(86, 28);
            _assistBtn.BackColor = Theme.Accent;
            _assistBtn.ForeColor = Color.White;
            _assistBtn.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
            _assistBtn.Click += delegate { if (AssistRequested != null) AssistRequested(this, EventArgs.Empty); };
            _toolBtn.Text = "";  // Briefcase（箱子）：工具箱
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
            int right = Width - 8;
            _closeBtn.Location = new Point(right - 36, 6);
            _sizeBtn.Location = new Point(right - 74, 6);
            _minBtn.Location = new Point(right - 112, 6);
            _setBtn.Location = new Point(right - 150, 6); // 设置按钮在最小化左侧
            _toolBtn.Location = new Point(right - 188, 6);    // 工具箱在设置左侧
            _assistBtn.Location = new Point(right - 286, 6);  // 多开助手（图标+文字）在工具箱左侧
            _updBtn.Location = new Point(right - 300, 6);     // 更新徽标在多开助手左侧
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

            var memo = new ToolStripMenuItem("备忘录") { ForeColor = Theme.TextMain };
            memo.Click += delegate { if (MemoRequested != null) MemoRequested(this, EventArgs.Empty); };
            menu.Items.Add(memo);
            menu.Show(_toolBtn, new Point(0, _toolBtn.Height + 2));
        }

        void ShowSpeedMenu()
        {
            var menu = new ContextMenuStrip { ShowImageMargin = false, BackColor = Theme.Panel };
            var panel = new Panel { Size = new Size(268, 126), BackColor = Theme.Panel };

            var label = new Label
            {
                Text = "全局加速 " + _speed.ToString("0.0") + "x",
                ForeColor = Theme.TextMain,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Location = new Point(12, 8),
                AutoSize = true,
            };
            var hint = new Label
            {
                Text = "风险提示：变速可能造成音画不同步、掉线或被判定异常",
                ForeColor = Color.FromArgb(200, 160, 120),
                Font = new Font("Segoe UI", 8.5F),
                Location = new Point(12, 84),
                Size = new Size(244, 34),
            };
            var tickLo = new Label
            {
                Text = "1.0x",
                ForeColor = Theme.TextDim,
                Font = new Font("Segoe UI", 8F),
                Location = new Point(14, 60),
                AutoSize = true,
            };
            var tickHi = new Label
            {
                Text = "3.0x",
                ForeColor = Theme.TextDim,
                Font = new Font("Segoe UI", 8F),
                Location = new Point(228, 60),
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
                Location = new Point(8, 28),
                Size = new Size(252, 34),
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
                Font = new Font("Segoe UI", 8.5F),
                Size = new Size(52, 24),
                Location = new Point(196, 4),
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
            menu.Show(_speedBtn, new Point(0, _speedBtn.Height + 2));
        }

        /// <summary>同步尺寸切换图标：完整窗口显示「还原」，最小窗口显示「最大化」</summary>
        /// <summary>有新版本：标题栏出现「新」徽标，点击打开下载页</summary>
        public void ShowUpdateBadge(string version, string url)
        {
            _updUrl = url ?? "";
            _updBtn.Text = "新";
            _updBtn.ForeColor = Color.FromArgb(255, 130, 90);
            _updBtn.Visible = true;
            LayoutWindowButtons();
        }

        public void ClearUpdateBadge()
        {
            _updBtn.Visible = false;
        }

        string _updUrl = "";

        public void SetFullscreen(bool full)
        {
            _sizeBtn.Text = full ? "\uE923" : "\uE922";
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

        public void RemoveTab(int idx)
        {
            if (idx < 0 || idx >= _titles.Count) return;
            _titles.RemoveAt(idx);
            _muted.RemoveAt(idx);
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
            _titles.RemoveAt(from); _titles.Insert(to, title);
            _muted.RemoveAt(from); _muted.Insert(to, muted);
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
            return new Rectangle(x0 + TabW - 8 - CloseW, 8, CloseW, TabH - 16);
        }

        Rectangle MuteRect(int idx)
        {
            var c = CloseRect(idx);
            return new Rectangle(c.X - 4 - IconW, c.Y, IconW, c.Height);
        }

        Rectangle ReloadRect(int idx)
        {
            var m = MuteRect(idx);
            return new Rectangle(m.X - 2 - IconW, m.Y, IconW, m.Height);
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
                if (!_dragging && (Math.Abs(p.X - _pressPt.X) > 6 || Math.Abs(p.Y - _pressPt.Y) > 6))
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
                            g.DrawLine(pen, x, 12, x, Height - 12);
                        x += TabW;
                    }
                }
            }

            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);

            // 被拖动的标签：跟手绘制在最上层，带一点"抬起"阴影
            if (_dragging && _pressIdx >= 0 && _pressIdx < _titles.Count)
            {
                var shadow = new Rectangle(_dragX + 3, 6, TabW - 4, Height - 10);
                using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                    Theme.FillRounded(g, shadow, 5, b.Color);
                DrawTab(g, _dragX, TabW, _titles[_pressIdx], _selected == _pressIdx, false, true, _pressIdx);
                Theme.DrawRounded(g, new RectangleF(_dragX + 2, 3, TabW - 4, Height - 7), 5, Theme.AccentHover, 1.5f);
            }
        }

        void DrawTab(Graphics g, int x, int w, string title, bool selected, bool hot, bool closable, int idx)
        {
            var rect = new RectangleF(x + 2, 3, w - 4, Height - 7);
            Color bg = selected ? TabActive : (hot ? Theme.Card : Theme.Bg);
            Theme.FillRounded(g, rect, 5, bg);

            Color tc = selected ? Theme.TextMain : Theme.TextDim;
            if (idx == HomeIndex)
            {
                // 首页：MDL2 小房子图标 + 文字（emoji 🏠 在 GDI 下会渲染成方框）
                using (var b = new SolidBrush(tc))
                    g.DrawString("\uE80F", new Font("Segoe MDL2 Assets", 10F), b, x + 14, 11);
                using (var b = new SolidBrush(tc))
                    g.DrawString("账号库", new Font("Segoe UI", 10F, selected ? FontStyle.Bold : FontStyle.Regular), b, x + 38, 9);
                return;
            }

            // 多开时非活跃标签不显示 音量/刷新（避免一排标签挤满小图标），只保留关闭
            bool showAudioIcons = closable && (_titles.Count <= 1 || selected);
            int closeX = x + w - 8 - CloseW;
            int muteX = closeX - 4 - IconW;
            int reloadX = muteX - 2 - IconW;
            int iconLeft = showAudioIcons ? reloadX : closeX;
            int textW = closable ? (iconLeft - (x + 12) - 6) : (w - 24);
            var sf = new StringFormat
            {
                Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap,
                LineAlignment = StringAlignment.Center,
            };
            using (var b = new SolidBrush(tc))
                g.DrawString(title, new Font("Segoe UI", 10F, selected ? FontStyle.Bold : FontStyle.Regular),
                    b, new RectangleF(x + 12, 0, textW, Height), sf);

            if (closable)
            {
                if (showAudioIcons)
                {
                    DrawIcon(g, new Rectangle(reloadX, 8, IconW, TabH - 16), ICON_REFRESH, (hot && _hotIcon == 2 && _hotIconIdx == idx), tc);
                    DrawIcon(g, new Rectangle(muteX, 8, IconW, TabH - 16), _muted[idx] ? ICON_MUTE : ICON_SOUND, (hot && _hotIcon == 1 && _hotIconIdx == idx), tc);
                }
                DrawIcon(g, new Rectangle(closeX, 8, CloseW, TabH - 16), ICON_CLOSE, (hot && _hotIcon == 3 && _hotIconIdx == idx), tc);
            }
        }

        /// <summary>按字形实际墨迹范围居中绘制（避免 MDL2 图标与文字基准线不一致）</summary>
        static void DrawGlyphCentered(Graphics g, RectangleF rect, string glyph, Color color, float emSize)
        {
            using (var path = new GraphicsPath())
            {
                var family = new FontFamily("Segoe MDL2 Assets");
                path.AddString(glyph, family, 0, emSize, new PointF(0, 0), StringFormat.GenericTypographic);
                var bounds = path.GetBounds();
                float dx = rect.X + (rect.Width - bounds.Width) / 2f - bounds.X;
                float dy = rect.Y + (rect.Height - bounds.Height) / 2f - bounds.Y;
                using (var m = new Matrix())
                {
                    m.Translate(dx, dy);
                    path.Transform(m);
                }
                using (var b = new SolidBrush(color))
                    g.FillPath(b, path);
            }
        }

        void DrawIcon(Graphics g, Rectangle r, string glyph, bool hot, Color normal)
        {
            using (var b = new SolidBrush(hot ? Theme.Accent : normal))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(glyph, new Font("Segoe MDL2 Assets", 9.5F), b, r, sf);
            }
        }


    }
}
