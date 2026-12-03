// 屏距计算器（不做图像识别，全靠校准 + 点选，稳定可预期）
//   1 获取位置 —— 截取当前画面右侧的小地图区域，画进面板
//   2 选择目标 —— 在图上点两下：第 1 下=发射位、第 2 下=目标位，自动算屏距与高差
//   风力手填；「一屏像素」可调（画布上的网格会跟着变），网格每 10 格加粗 = 一屏 = 10 距
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class CalcPanel : Panel
    {
        const int HeadH = 8;   // 标题已去掉（tab 上已标明），只留一条分隔线

        readonly IconGlyphButton _closeBtn = new IconGlyphButton { Kind = Icons.Kind.Close };
        readonly Label _lblTeam = new Label();
        readonly Label _lblMe = new Label();
        readonly Label _lblFoeRed = new Label();
        readonly Label _lblFoeBlue = new Label();
        readonly Button _teamRed = new Button();      // 我是红队
        readonly Button _teamBlue = new Button();     // 我是蓝队
        readonly FlowLayoutPanel _meFlow = new FlowLayoutPanel();    // 我（发射位）：己方颜色一行
        readonly FlowLayoutPanel _foeRed = new FlowLayoutPanel();    // 目标·红队一行
        readonly FlowLayoutPanel _foeBlue = new FlowLayoutPanel();   // 目标·蓝队一行
        readonly Button _customBtn = new Button();
        int _selfTeam = -1;                        // -1 未选 / 0 红队 / 1 蓝队
        int _targetTeam = -1;                      // 当前目标所属队伍（0红/1蓝/-1未知）
        int _selSelfIdx = -1;                      // 发射位按钮高亮索引（唯一）
        int _selTargetTeam = -1;                   // 目标按钮高亮：队伍 + 索引（唯一）
        int _selTargetIdx = -1;
        PointF[] _lastRed = new PointF[0];         // 最近一次识别（ROI 坐标）
        PointF[] _lastBlue = new PointF[0];
        readonly MiniMapCanvas _map = new MiniMapCanvas();
        readonly StyleTags _tags = new StyleTags();
        readonly WindTable _windTable = new WindTable();
        readonly CheckBox _tapFire = new DarkCheckBox();
        List<WindTable.Row> _rows = new List<WindTable.Row>();
        bool _tapFiring;
        const string NL = "\n";
        readonly WindInput _wind = new WindInput();
        WindOcr.Result _windOcr;
        double _worldPx = DdtTrajectory.DefaultPxPerUnit;   // 1 距 = 画面宽/10（小窗 1000→100，大窗 1600→160）
        readonly Label _step = new Label();
        readonly Label _dist = new Label();
        readonly Label _advice = new Label();
        readonly Label _detail = new Label();
        readonly Label _capStyle = new Label();
        readonly Label _capWind = new Label();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int vKey);

        /// <summary>空格是否被按住（游戏里按住空格蓄力，这时不打断）</summary>
        static bool SpaceDown
        {
            get
            {
                try { return (GetAsyncKeyState(0x20) & 0x8000) != 0; }
                catch { return false; }
            }
        }

        double _screenPx = 126;      // 一屏像素（自动识别得到，界面不显示）
        readonly Timer _auto = new Timer();   // 计算器打开期间每 3 秒自动重测小地图
        int _failCount;              // 连续识别失败次数（连续 3 次才认为离开战斗）
        double _distance = -1;
        double _height;
        bool _busy;
        int _lastCaptureMs;        // 上一次截图耗时（毫秒）
        int _slowSkip;             // 截图过慢后要跳过的轮数

        readonly Panel _body = new Panel();          // 可滚动内容区
        readonly ThinScrollBar _scroll = new ThinScrollBar();
        int _bodyHeight;

        public Func<GamePanel> GetActivePanel;
        public event EventHandler CloseRequested;

        public CalcPanel()
        {
            Dock = DockStyle.Top;
            Height = 340;
            BackColor = Theme.Panel;
            Visible = false;

            _body.BackColor = Theme.Panel;
            _body.AutoScroll = false;
            Controls.Add(_body);

            _scroll.Width = 6;
            _scroll.ValueChanged += delegate
            {
                _body.Top = HeadH + 4 - Math.Max(0, _scroll.Value);
            };
            Controls.Add(_scroll);

            // 点空白/画布/表格后把焦点还给游戏（风力输入框除外，那里要打字）
            MouseUp += delegate { ReturnFocusToGame(); };
            _body.MouseUp += delegate { ReturnFocusToGame(); };
            _map.MouseUp += delegate { ReturnFocusToGame(); };
            _tags.MouseUp += delegate { ReturnFocusToGame(); };
            _windTable.MouseUp += delegate { ReturnFocusToGame(); };
            _step.MouseUp += delegate { ReturnFocusToGame(); };
            _dist.MouseUp += delegate { ReturnFocusToGame(); };
            _advice.MouseUp += delegate { ReturnFocusToGame(); };
            _detail.MouseUp += delegate { ReturnFocusToGame(); };

            _closeBtn.Text = "\uE8BB";
            _closeBtn.Size = new Size(30, 26);
            _closeBtn.ForeColor = Theme.TextDim;
            _closeBtn.BackColor = Theme.Panel;
            _closeBtn.FlatStyle = FlatStyle.Flat;
            _closeBtn.FlatAppearance.BorderSize = 0;
            _closeBtn.Click += delegate { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); };
            // 关闭按钮已移到右侧选项卡 tab 上（×），面板内不再显示 _closeBtn.Visible = false;

            _auto.Interval = 2000;
            _auto.Tick += delegate { AutoRefresh(); };

            SetupTeamRowLabel(_lblTeam, "我是");
            SetupTeamRowLabel(_lblMe, "发射");
            SetupTeamRowLabel(_lblFoeRed, "目标·红");
            SetupTeamRowLabel(_lblFoeBlue, "目标·蓝");
            foreach (var f in new[] { _meFlow, _foeRed, _foeBlue })
            {
                f.BackColor = Theme.Panel;
                f.WrapContents = false;
                f.Margin = new Padding(0);
            }
            _teamRed.Text = "我是红队";
            _teamBlue.Text = "我是蓝队";
            foreach (var b2 in new[] { _teamRed, _teamBlue })
            {
                b2.Size = new Size(74, 22);
                b2.FlatStyle = FlatStyle.Flat;
                b2.FlatAppearance.BorderSize = 0;
                b2.BackColor = Theme.Card;
                b2.ForeColor = Theme.TextMain;
                b2.Font = Theme.UiFont("Microsoft YaHei UI", 8.5F);
                b2.Cursor = Cursors.Hand;
                b2.Margin = new Padding(1);
            }
            _teamRed.Click += delegate { SetSelfTeam(0); };
            _teamBlue.Click += delegate { SetSelfTeam(1); };
            _body.Controls.Add(_lblTeam); _body.Controls.Add(_teamRed); _body.Controls.Add(_teamBlue);
            _body.Controls.Add(_lblMe); _body.Controls.Add(_meFlow);
            _body.Controls.Add(_lblFoeRed); _body.Controls.Add(_foeRed);
            _body.Controls.Add(_lblFoeBlue); _body.Controls.Add(_foeBlue);

            _customBtn.Text = "自定义";
            _customBtn.Size = new Size(52, 20);
            _customBtn.FlatStyle = FlatStyle.Flat;
            _customBtn.FlatAppearance.BorderSize = 0;
            _customBtn.BackColor = Theme.Card;
            _customBtn.ForeColor = Theme.TextMain;
            _customBtn.Font = Theme.UiFont("Microsoft YaHei UI", 8F);
            _customBtn.Cursor = Cursors.Hand;
            _customBtn.Margin = new Padding(1);
            _customBtn.Click += delegate
            {
                if (!_map.HasImage) { _step.Text = "等自动检测出画面后再自定义"; return; }
                _map.PickMode = MiniMapCanvas.PickModes.Target;
                _step.Text = "在图上点一下目标位置（自动吸附圆点）";
            };
            _body.Controls.Add(_customBtn);

            _body.Controls.Add(_map);
            _map.Picked += delegate { OnPicked(); };

            _wind.ValueChanged += delegate { Recalc(); };
            _body.Controls.Add(_wind);

            _step.ForeColor = Theme.TextDim;
            _step.Font = Theme.UiFont("Microsoft YaHei UI", 8F);
            _step.AutoSize = false;
            _step.Text = "第 1 步：点「获取小地图」";
            _body.Controls.Add(_step);

            _dist.ForeColor = Theme.TextMain;
            _dist.Font = Theme.UiFont("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            _dist.AutoSize = false;
            _dist.Text = "屏距 — · 高差 —";
            _body.Controls.Add(_dist);

            _tags.SetItems(DdtFormula.Styles, "高抛");
            _tags.SelectedChanged += delegate { Recalc(); };
            _body.Controls.Add(_tags);

            // 点击风力表某一行 → 用该行力度直接代打（读「力度帮打」面板的校准值）
            _tapFire.Text = "点击表格行直接代打";
            _tapFire.ForeColor = Theme.TextDim;
            _tapFire.Font = Theme.UiFont("Microsoft YaHei UI", 8F);
            _tapFire.BackColor = Color.Transparent;
            _tapFire.AutoSize = false;
            _tapFire.Checked = Settings.Current.CalcTapFire;
            _tapFire.CheckedChanged += delegate
            {
                Settings.Current.CalcTapFire = _tapFire.Checked;
                Settings.Current.Save();
            };
            _body.Controls.Add(_tapFire);

            _windTable.RowClicked += delegate (object s2, int idx)
            {
                if (!_tapFire.Checked) return;
                TapFire(idx);
            };
            _body.Controls.Add(_windTable);

            _advice.ForeColor = Theme.AccentHover;
            _advice.Font = Theme.UiFont("Segoe UI", 11.5F, FontStyle.Bold);
            _advice.AutoSize = false;
            _advice.Text = "角度 — · 力度 —";
            _body.Controls.Add(_advice);

            _detail.ForeColor = Theme.TextDim;
            _detail.Font = Theme.UiFont("Microsoft YaHei UI", 7.5F);
            _detail.AutoSize = false;
            _body.Controls.Add(_detail);
        }

        /// <summary>
        /// 截图 + 识别（工作线程调用）。saveShot=true 时把整屏截图存到 Data（手动点按钮才存，避免自动刷新刷爆磁盘）。
        /// 诊断信息写入 Data\calc_diag.log，用于核对程序里识别到的内容。
        /// </summary>
        void CaptureOnce(GamePanel gp, bool saveShot, ref Bitmap roiBmp, ref MiniMapInfo info, ref string err)
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                byte[] png = gp.CapturePngForAnalysis();
                sw.Stop();
                _lastCaptureMs = (int)sw.ElapsedMilliseconds;
                if (png == null) { err = "截图失败"; }
                else
                {
                    if (saveShot)
                    {
                        try
                        {
                            Directory.CreateDirectory(Paths.DataDir);
                            File.WriteAllBytes(Path.Combine(Paths.DataDir, "minimap_shot_" + DateTime.Now.ToString("HHmmss") + ".png"), png);
                        }
                        catch { }
                    }
                    using (var ms = new MemoryStream(png))
                    using (var bmp = new Bitmap(ms))
                    {
                        _worldPx = bmp.Width / 10.0;
                        info = ScreenDistanceVision.AnalyzeMiniMap(bmp);
                        try { _windOcr = WindOcr.Read(bmp); }
                        catch (Exception wex) { _windOcr = null; AppendDiag(DateTime.Now.ToString("HH:mm:ss") + " 风力识别异常: " + wex.Message); }
                        // 裁剪范围 = 识别到的面板；识别失败退回右上角固定比例
                        Rectangle crop = (info != null && info.Ok) ? info.Roi
                            : new Rectangle(Math.Max(0, bmp.Width - Math.Max(120, (int)(bmp.Width * 0.25))), 0,
                                            Math.Max(120, (int)(bmp.Width * 0.25)), Math.Max(120, (int)(bmp.Height * 0.24)));
                        if (crop.Right > bmp.Width) crop.Width = bmp.Width - crop.X;
                        if (crop.Bottom > bmp.Height) crop.Height = bmp.Height - crop.Y;
                        roiBmp = bmp.Clone(crop, bmp.PixelFormat);

                        string diag = string.Format("{0:HH:mm:ss} {1}x{2} ok={3} panel=({4},{5},{6}x{7}) box=({8},{9},{10}x{11}) err={5}",
                            DateTime.Now, bmp.Width, bmp.Height, info != null && info.Ok,
                            info != null ? info.Panel.X : -1, info != null ? info.Panel.Y : -1,
                            info != null ? info.Panel.Width : 0, info != null ? info.Panel.Height : 0,
                            info != null && info.BoxWidth > 0 ? (int)info.BoxRect.X : -1,
                            info != null && info.BoxWidth > 0 ? (int)info.BoxRect.Y : -1,
                            info != null ? info.BoxWidth : 0,
                            info != null ? (int)info.BoxRect.Height : 0,
                            err ?? "-") + (info != null && info.Ok ? string.Format(" boxW={0}", info.BoxWidth) : "")
                            + (_windOcr != null ? " 风力[" + _windOcr.Debug + "]" : "") + " cap=" + _lastCaptureMs + "ms";
                        AppendDiag(diag);
                    }
                }
            }
            catch (Exception ex)
            {
                err = ex.Message;
                AppendDiag(DateTime.Now.ToString("HH:mm:ss") + " 异常: " + ex.Message);
            }
        }

        static void AppendDiag(string line)
        {
            try
            {
                Directory.CreateDirectory(Paths.DataDir);
                File.AppendAllText(Path.Combine(Paths.DataDir, "calc_diag.log"), line + Environment.NewLine);
            }
            catch { }
        }

        /// <summary>自动刷新：每 3 秒重测一次，只更新画布标记和标定，不重置用户已选的发射/目标点</summary>
        void AutoRefresh()
        {
            GamePanel gp = GetActivePanel == null ? null : GetActivePanel();
            if (gp == null || _busy) return;

            // 退避：上一帧截图耗时过长（进房间/切场景时 Flash 正忙），强制读帧会把渲染线程堵住，
            // 表现为黑屏卡死 + Chromium 弹「页面脚本拖慢」——这里直接跳过若干轮，等它缓过来。
            if (_slowSkip > 0) { _slowSkip--; return; }
            if (_lastCaptureMs > 1200) { _slowSkip = 2; AppendDiag(DateTime.Now.ToString("HH:mm:ss") + " 截图过慢 " + _lastCaptureMs + "ms，跳过 2 轮"); }
            if (SpaceDown) return;   // 正在按住空格蓄力：不截图、不抢焦点，避免打断

            // 不抢焦点：页面侧有 KeepActiveBrowser 兜着（失焦也不会停帧），
            // 每 3 秒把焦点从游戏/输入框抢走只会打断打字。
            _busy = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Bitmap roiBmp = null; MiniMapInfo info = null; string err = null;
                CaptureOnce(gp, false, ref roiBmp, ref info, ref err);

                try
                {
                    BeginInvoke((Action)delegate
                    {
                        _busy = false;
                        if (!Visible) return;
                        if (roiBmp != null && info != null && info.Ok)
                        {
                            // 识别成功：显示全部结果控件
                            _failCount = 0;
                            SetResultVisible(true);
                            _map.SetImage(roiBmp);
                            _map.SetDots(ToRoi(info.RedDots, info), ToRoi(info.BlueDots, info));
                            ResnapSelections();   // 已选的发射/目标点吸附到新识别的同色圆点
                            AutoAssign();         // 1v1：按「我是红/蓝队」直接锁定双方
                            // 取景框识别宽度含左右各 1px 边框，真实视野是内侧宽度（-2），
                            // 用外框会把 1 距算小约 2%，导致 20 距读成 19.6
                            _screenPx = Math.Max(40, info.BoxWidth - 2);
                            _map.PxPerUnit = _screenPx / 10.0;
                            _map.BoxRect = new RectangleF(info.BoxRect.X - info.Roi.X, info.BoxRect.Y - info.Roi.Y,
                                                          info.BoxRect.Width, info.BoxRect.Height);
                            _map.HasBox = true;
                            _map.PanelRect = new RectangleF(info.Panel.X - info.Roi.X, info.Panel.Y - info.Roi.Y,
                                                            info.Panel.Width, info.Panel.Height);
                            _map.HasPanel = true;
                            if (_windOcr != null && _windOcr.Ok) _wind.SetValue(_windOcr.ArrowLeft, _windOcr.Wind);
                            FillTeamRows();
                            UpdateDistance();
                            _step.Text = string.Format("自动检测 · 面板 {0}x{1} · 取景框 {2}x{3}（绿=面板 红=取景框）",
                                info.Panel.Width, info.Panel.Height, info.BoxWidth, (int)info.BoxRect.Height);
                        }
                        else
                        {
                            // 偶尔一帧识别失败（动画/遮挡）：保留上一次成功结果，连续 3 次失败才判定离开战斗
                            _failCount++;
                            if (_failCount >= 3)
                            {
                                SetResultVisible(false);
                                _map.SetImage(null);
                                _map.HasBox = _map.HasPanel = false;
                                _map.HasFire = _map.HasTarget = false;
                                _distance = -1; _height = 0;
                                _dist.Text = "屏距 — · 高差 —";
                                _advice.Text = "角度 — · 力度 —";
                                _step.Text = "等待进入战斗…（进入后自动识别小地图）";
                            }
                            else
                            {
                                _step.Text = "识别波动（" + _failCount + "/3），保留上次结果";
                            }
                        }
                        _map.Invalidate();
                    });
                }
                catch { }
            });
        }

        /// <summary>识别成功才显示队伍/风力/结果区；未进战斗时全部隐藏，只留提示文字</summary>
        void SetResultVisible(bool ok)
        {
            foreach (var c in new Control[] { _lblTeam, _teamRed, _teamBlue, _lblMe, _meFlow,
                                              _lblFoeRed, _foeRed, _lblFoeBlue, _foeBlue, _customBtn,
                                              _wind, _dist, _advice, _tags, _tapFire, _windTable, _detail })
                c.Visible = ok;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            _auto.Enabled = Visible;   // 计算器打开期间每 3 秒自动重测
            if (Visible)
            {
                SetResultVisible(false);          // 先只显示「等待进入战斗」
                _step.Text = "等待进入战斗…（进入后自动识别小地图）";
                AutoRefresh();                    // 立刻测一次，之后每 3 秒
            }
        }

        // ---------- 目标选择：按队伍列出自动识别到的圆点 ----------
        static PointF[] ToRoi(List<PointF> dots, MiniMapInfo info)
        {
            var arr = new PointF[dots.Count];
            for (int i = 0; i < arr.Length; i++)
                arr[i] = new PointF(dots[i].X - info.Roi.X, dots[i].Y - info.Roi.Y);
            return arr;
        }

        /// <summary>根据识别结果重建按钮：发射位一行（己方颜色）+ 目标红/蓝两行（按 X 从左到右）</summary>
        void FillTeamRows()
        {
            SyncSelectionIndex();   // 先算出唯一的「已选中项」，避免多点同时高亮
            if (_selfTeam < 0)
            {
                _meFlow.Controls.Clear();
                var hint = new Label { Text = "先选「我是红队 / 蓝队」", ForeColor = Theme.TextDim,
                    Font = Theme.UiFont("Microsoft YaHei UI", 8F), AutoSize = true };
                _meFlow.Controls.Add(hint);
                FillFlow(_foeRed, _map.RedDots, 0, false, _selTargetTeam == 0 ? _selTargetIdx : -1);
                FillFlow(_foeBlue, _map.BlueDots, 1, false, _selTargetTeam == 1 ? _selTargetIdx : -1);
                UpdateCustomButton();
                return;
            }
            FillFlow(_meFlow, _selfTeam == 1 ? _map.BlueDots : _map.RedDots, _selfTeam, true, _selSelfIdx);
            FillFlow(_foeRed, _map.RedDots, 0, false, _selTargetTeam == 0 ? _selTargetIdx : -1);
            FillFlow(_foeBlue, _map.BlueDots, 1, false, _selTargetTeam == 1 ? _selTargetIdx : -1);
            UpdateCustomButton();
        }

        /// <summary>把「当前发射位/目标」映射成唯一的 (队伍,索引)：按钮高亮只认这个，
        /// 不再用距离比较（距离比较在圆点靠近时会同时命中好几个）</summary>
        void SyncSelectionIndex()
        {
            _selSelfIdx = -1;
            _selTargetTeam = -1;
            _selTargetIdx = -1;

            if (_selfTeam >= 0 && _map.HasFire)
                _selSelfIdx = IndexOf(_selfTeam == 1 ? _map.BlueDots : _map.RedDots, _map.FirePt);

            if (_map.HasTarget)
            {
                int i = IndexOf(_map.RedDots, _map.TargetPt);
                int j = IndexOf(_map.BlueDots, _map.TargetPt);
                if (i >= 0) { _selTargetTeam = 0; _selTargetIdx = i; }
                else if (j >= 0) { _selTargetTeam = 1; _selTargetIdx = j; }
                // 都对不上 = 自定义点选的目标（不在任何圆点上）
            }
        }

        static int IndexOf(PointF[] dots, PointF pt)
        {
            if (dots == null) return -1;
            int best = -1; float bestD = 2.0f * 2.0f;   // 吸附后应完全重合，2px 容差足够
            for (int i = 0; i < dots.Length; i++)
            {
                float d = Dist2(dots[i], pt);
                if (d <= bestD) { bestD = d; best = i; }
            }
            return best;
        }

        /// <summary>自定义点选的目标不在任何圆点上时，高亮「自定义」按钮</summary>
        void UpdateCustomButton()
        {
            bool custom = _map.HasTarget && _selTargetTeam < 0;
            _customBtn.BackColor = custom ? Theme.Accent : Theme.Card;
        }

        /// <summary>某个点是不是「我自己」（发射位）</summary>
        bool IsSelfPoint(PointF pt)
        {
            return _map.HasFire && Dist2(pt, _map.FirePt) < 2.0f;
        }

        void FillFlow(FlowLayoutPanel flow, PointF[] dots, int team, bool isSelf, int selIdx)
        {
            flow.SuspendLayout();
            foreach (Control c in flow.Controls) c.Dispose();   // 旧按钮要释放，否则每 2 秒刷新一次会泄漏
            flow.Controls.Clear();
            string colorName = team == 1 ? "蓝" : "红";
            Color dotColor = team == 1 ? Color.FromArgb(46, 62, 110) : Color.FromArgb(110, 52, 52);
            for (int i = 0; i < dots.Length; i++)
            {
                var pt = dots[i];
                // 目标行里不显示自己（把自己当目标没有意义）
                if (!isSelf && IsSelfPoint(pt)) continue;
                bool selected = i == selIdx;
                var b = new Button
                {
                    Text = selected ? "✓" + colorName + (i + 1) : colorName + (i + 1),
                    Tag = pt,
                    Size = new Size(selected ? 46 : 36, 20),
                    FlatStyle = FlatStyle.Flat,
                    Font = Theme.UiFont("Microsoft YaHei UI", 8F),
                    Cursor = Cursors.Hand,
                    Margin = new Padding(1),
                    BackColor = selected ? Theme.Accent : dotColor,
                    ForeColor = Color.White,
                };
                b.FlatAppearance.BorderSize = 0;
                b.Click += delegate
                {
                    if (isSelf) SetSelf(pt); else SetTarget(pt, team);
                    FillTeamRows();
                };
                flow.Controls.Add(b);
            }
            flow.ResumeLayout();
        }

        static float Dist2(PointF a, PointF b)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y;
            return dx * dx + dy * dy;
        }

        /// <summary>选择自己是红队还是蓝队：发射位行只显示己方颜色的圆点</summary>
        void SetSelfTeam(int team)
        {
            if (_selfTeam == team) return;
            _selfTeam = team;
            _map.HasFire = false;        // 队伍换了，之前的发射位颜色不对，清掉重选
            _teamRed.BackColor = team == 0 ? Theme.Accent : Theme.Card;
            _teamBlue.BackColor = team == 1 ? Theme.Accent : Theme.Card;
            AutoAssign();                // 已经是 1v1 的话立刻算出来
            FillTeamRows();
        }

        /// <summary>1v1（双方各一个圆点）：按「我是红/蓝队」直接锁定自己与对手。
        /// 只填补还没选的项 —— 用户手动选过的目标不会被每 2 秒的刷新改掉。</summary>
        void AutoAssign()
        {
            if (_selfTeam < 0) return;
            var own = _selfTeam == 1 ? _map.BlueDots : _map.RedDots;
            var foe = _selfTeam == 1 ? _map.RedDots : _map.BlueDots;
            if (own.Length != 1 || foe.Length != 1) return;

            if (!_map.HasFire)
            {
                _map.FirePt = own[0];
                _map.HasFire = true;
            }
            if (!_map.HasTarget)
            {
                _map.TargetPt = foe[0];
                _map.HasTarget = true;
                _targetTeam = _selfTeam == 1 ? 0 : 1;
            }
            UpdateDistance();
        }

        void SetupTeamRowLabel(Label l, string text)
        {
            l.Text = text;
            l.ForeColor = Theme.TextDim;
            l.Font = Theme.UiFont("Microsoft YaHei UI", 9F, FontStyle.Bold);
            l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
        }

        void SetSelf(PointF pt)
        {
            _map.FirePt = pt;
            _map.HasFire = true;
            if (_map.HasTarget && Dist2(pt, _map.TargetPt) < 2.0f)
            {
                _map.HasTarget = false;       // 目标和发射位重合（就是自己）→ 作废
                _targetTeam = -1;
            }
            UpdateDistance();
            Invalidate();
        }

        void SetTarget(PointF pt, int team = -1)
        {
            if (IsSelfPoint(pt)) return;      // 不能把自己当目标
            _map.TargetPt = pt;
            _map.HasTarget = true;
            _targetTeam = team >= 0 ? team : TeamOfPoint(pt);
            _map.PickMode = MiniMapCanvas.PickModes.None;
            UpdateDistance();
            Invalidate();
        }

        /// <summary>判断某个点属于哪一队（就近匹配识别的圆点）</summary>
        int TeamOfPoint(PointF pt)
        {
            float best = float.MaxValue; int team = -1;
            foreach (var d in _map.RedDots)
            {
                float dd = Dist2(d, pt);
                if (dd < best) { best = dd; team = 0; }
            }
            foreach (var d in _map.BlueDots)
            {
                float dd = Dist2(d, pt);
                if (dd < best) { best = dd; team = 1; }
            }
            return team;
        }

        /// <summary>
        /// 刷新后把已选的点重新锁定到当前识别的圆点：
        /// 优先吸最近点（跟住移动的角色）；万一原来那个点消失了，直接锁剩余的最近点，不丢选择。
        /// </summary>
        void ResnapSelections()
        {
            var both = new PointF[_map.RedDots.Length + _map.BlueDots.Length];
            _map.RedDots.CopyTo(both, 0);
            _map.BlueDots.CopyTo(both, _map.RedDots.Length);

            // 发射位 = 己方颜色
            PointF[] own = _selfTeam == 1 ? _map.BlueDots : _map.RedDots;
            if (_map.HasFire)
            {
                var fp = _map.FirePt;
                if (Nearest(ref fp, own)) _map.FirePt = fp;
                else _map.HasFire = false;
            }

            // 目标 = 原队伍优先（可能是给队友加血），没有就锁最近的任意圆点；
            // 但永远排除"我自己"——对手消失后不能把自己当目标。
            if (_map.HasTarget)
            {
                PointF[] pref = _targetTeam == 1 ? _map.BlueDots
                               : _targetTeam == 0 ? _map.RedDots
                               : both;
                var tp = _map.TargetPt;
                if (!NearestExcludingSelf(ref tp, pref))
                {
                    if (NearestExcludingSelf(ref tp, both)) _targetTeam = TeamOfPoint(tp);
                    else { _map.HasTarget = false; _targetTeam = -1; return; }
                }
                _map.TargetPt = tp;
            }
        }

        /// <summary>同 Nearest，但跳过等于"我自己"的点</summary>
        bool NearestExcludingSelf(ref PointF pt, PointF[] dots)
        {
            if (dots == null || dots.Length == 0) return false;
            float best = float.MaxValue;
            PointF snap = pt;
            bool found = false;
            foreach (var d in dots)
            {
                if (IsSelfPoint(d)) continue;
                float dx = d.X - pt.X, dy = d.Y - pt.Y, dd = dx * dx + dy * dy;
                if (dd < best) { best = dd; snap = d; found = true; }
            }
            if (found) pt = snap;
            return found;
        }

        /// <summary>把 pt 吸附到 dots 里最近的一个；dots 为空返回 false（保持原值不变）</summary>
        static bool Nearest(ref PointF pt, PointF[] dots)
        {
            if (dots == null || dots.Length == 0) return false;
            float best = float.MaxValue;
            PointF snap = pt;
            foreach (var d in dots)
            {
                float dx = d.X - pt.X, dy = d.Y - pt.Y, dd = dx * dx + dy * dy;
                if (dd < best) { best = dd; snap = d; }
            }
            pt = snap;
            return true;
        }

        /// <summary>发射位 + 目标齐了才算屏距/高差，然后刷新所有打法</summary>
        void OnPicked()
        {
            UpdateDistance();
        }

        void UpdateDistance()
        {
            if (!_map.HasFire || !_map.HasTarget)
            {
                _distance = -1; _height = 0;
                _dist.Text = _map.HasFire && !_map.HasTarget ? "无可用目标" : "屏距 — · 高差 —";
                Recalc();
                return;
            }
            var f = _map.FirePt;
            var t = _map.TargetPt;
            double ppu = _map.PxPerUnit;

            double dx = t.X - f.X, dy = t.Y - f.Y;
            // 屏距只算水平、高差只算垂直。用直线距离会把竖直落差重复算进屏距，
            // 表现为"水平时对、有落差时屏距虚大"
            _distance = Math.Abs(dx) / ppu;
            _height = -dy / ppu;              // 目标在地图上方（y 更小）→ 正 = 低打高

            _dist.Text = "屏距 " + _distance.ToString("0.0") + " 距 · 高差 " + _height.ToString("+0.0;-0.0;0.0");
            Recalc();
        }

        string _calcKey;   // 上一次计算的输入组合，避免每 2 秒重复算 51 行

        void Recalc()
        {
            string style = string.IsNullOrEmpty(_tags.Selected) ? "高抛" : _tags.Selected;
            if (_distance <= 0)
            {
                _calcKey = null;
                _advice.Text = _map.HasFire ? "无可用目标" : "屏距 —";
                _wind.SetDownwind(null);       // 还没选发射/目标：不确定顺逆
                _windTable.SetRows(null);
                Relayout();     // 表格收起后要重新排版，否则下面留一片空白
                return;
            }

            // 顺风/逆风 = 风向箭头 与「我→目标」方向是否一致：
            //   目标在右、箭头朝右 → 顺风；目标在左、箭头朝右 → 逆风。
            // 反高抛是背对目标打的，顺逆反过来。
            bool arrowLeft = _wind.Left;
            bool shootLeft = _map.TargetPt.X < _map.FirePt.X;
            bool downwind = arrowLeft == shootLeft;
            if (style == "反高抛") downwind = !downwind;
            _wind.SetDownwind(downwind);

            string key = style + "|" + _distance.ToString("0.000") + "|" + _height.ToString("0.000")
                       + "|" + (downwind ? "顺" : "逆") + "|" + (arrowLeft ? "L" : "R")
                       + "|" + _worldPx.ToString("0.0");
            if (key == _calcKey) return;
            _calcKey = key;
            bool canReach = DdtFormula.CanReach(style, _distance, _height, _worldPx);   // 与风力无关，只算一次
            var rows = new List<WindTable.Row>();
            for (int i = 0; i <= 50; i++)
            {
                double w = i * 0.1;
                double signed = downwind ? w : -w;   // DdtFormula 约定：正数顺风
                var r = DdtFormula.Suggest(style, _distance, signed, _height, _worldPx);
                rows.Add(new WindTable.Row { Wind = w, Angle = r.Angle, Power = r.Power, Reachable = canReach && !r.Unreachable && !double.IsNaN(r.Power) });
            }
            _rows = rows;
            _windTable.SetRows(rows);
            Relayout();         // 行数变了 → 控件高度/滚动范围跟着变（之前只在 Resize 时算一次，导致只显示一行）

            // 顶部提示：只用 0 风那一行做概览
            var z = DdtFormula.Suggest(style, _distance, 0, _height, _worldPx);
            _advice.Text = style + " · 无风 " + Math.Round(z.Angle) + "° / " + Math.Round(z.Power) + "力";

            var extra = z.Note;
            if (Math.Abs(_height) > 0.2)
            {
                double dp = DdtTrajectory.PowerDelta(_distance, _height, z.Angle > 0 ? z.Angle : 65, _worldPx);
                extra += NL + "高差 " + _height.ToString("+0.0;-0.0;0.0") + " 距 → 力度 "
                       + dp.ToString("+0.0;-0.0;0") + "（角度不变）";
            }
            if (!DdtFormula.CanReach(style, _distance, _height, _worldPx))
                extra = "高差 " + _height.ToString("+0.0;-0.0;0.0") + " 距：该打法弹道够不到，请改用 高抛 / 半抛 / 小抛" + NL + extra;
            var warn = DdtFormula.Warn(_distance);
            if (warn.Length > 0) extra += NL + warn;
            _detail.Text = extra;
        }

        /// <summary>点表格行代打：取该行力度 + 力度帮打的校准，按住空格发射</summary>
        void TapFire(int idx)
        {
            if (_tapFiring) return;
            if (idx < 0 || idx >= _rows.Count) return;
            var row = _rows[idx];
            if (!row.Reachable) { _step.Text = "这一行打不到（弹道够不着），换打法或加力"; return; }

            var gp = GetActivePanel == null ? null : GetActivePanel();
            if (gp == null) { _step.Text = "没有活动的游戏标签"; return; }

            int power = (int)Math.Round(row.Power);
            double speed = gp.Speed < 1 ? 1.0 : gp.Speed;
            int ms = PowerAssistPanel.TotalHoldMs(power, speed, Settings.Current.PowerAssistBiasMs);

            _tapFiring = true;
            _step.Text = "代打：力度 " + power + "（按住 " + (ms / 1000.0).ToString("0.00") + " 秒）";
            bool ok = gp.BeginHoldSpace(ms, delegate
            {
                _tapFiring = false;
                _step.Text = "已发射：力度 " + power + "（校准 " + Settings.Current.PowerAssistBiasMs + "ms）";
            });
            if (!ok) { _tapFiring = false; _step.Text = "代打失败：标签还没进游戏页"; }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        /// <summary>整块内容排版 + 滚动范围。表格行数 / 标签换行会改变高度，必须能重复调用。</summary>
        void Relayout()
        {
            int keep = Math.Max(0, (HeadH + 4) - _body.Top);    // 保持当前滚动位置
            int w = Math.Max(120, ClientSize.Width - 14);   // 右侧给 6px 滚动条留位
            int viewH = Math.Max(60, ClientSize.Height - (HeadH + 4));
            _closeBtn.Location = new Point(Width - 38, 7);

            // 小地图显示区在计算器顶部
            int mapY = 2;
            int mapH = Math.Max(90, Math.Min(170, (int)(viewH * 0.38)));
            _map.SetBounds(14, mapY, w - 28, mapH);

            // 队伍选择区：我是（红/蓝切换）→ 发射位一行 → 目标红/蓝两行
            int y = mapY + mapH + 2;
            _lblTeam.SetBounds(14, y + 3, 34, 18);
            _teamRed.SetBounds(50, y, 74, 22);
            _teamBlue.SetBounds(128, y, 74, 22);
            y += 26;
            _lblMe.SetBounds(14, y + 3, 34, 18);
            _meFlow.SetBounds(50, y, w - 64, 22);
            y += 26;
            _lblFoeRed.SetBounds(14, y + 3, 40, 18);
            _foeRed.SetBounds(56, y, w - 70, 22);
            y += 24;
            _lblFoeBlue.SetBounds(14, y + 3, 40, 18);
            _foeBlue.SetBounds(56, y, w - 70 - 58, 22);
            _customBtn.SetBounds(w - 14 - 54, y, 52, 20);
            y += 28;

            _wind.SetBounds(14, y, w - 28, 38);
            y += 42;
            _step.SetBounds(14, y, w - 28, 16);
            y += 18;
            _dist.SetBounds(14, y, w - 28, 18);
            y += 20;
            _advice.SetBounds(14, y, w - 28, 22);
            y += 24;
            int tagH = Math.Max(26, _tags.Measure(w - 28));   // 标签按宽度自动换行，高度自适应
            _tags.SetBounds(14, y, w - 28, tagH);
            y += tagH + 4;
            _tapFire.SetBounds(12, y, w - 24, 20);
            y += 24;
            _windTable.SetBounds(14, y, w - 28, _windTable.PreferHeight);
            y += _windTable.PreferHeight + 4;
            _detail.SetBounds(14, y, w - 28, 96);
            y += 96;

            _bodyHeight = y + 18;                                  // 底部留一点内边距
            int scrollMax = Math.Max(0, _bodyHeight - viewH);
            if (keep > scrollMax) keep = scrollMax;
            _body.SetBounds(0, HeadH + 4 - keep, w, _bodyHeight);
            _scroll.SetBounds(Width - 7, HeadH + 4, 6, viewH);
            _scroll.Configure(0, _bodyHeight, viewH, keep);
        }

        /// <summary>把点击后的焦点还给游戏（延迟一点，保证点击本身先被处理）</summary>
        void ReturnFocusToGame()
        {
            var t = new Timer { Interval = 160 };
            t.Tick += delegate
            {
                t.Stop(); t.Dispose();
                try
                {
                    var gp = GetActivePanel == null ? null : GetActivePanel();
                    if (gp != null) gp.FocusGame();
                }
                catch { }
            };
            t.Start();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_bodyHeight <= ClientSize.Height) return;
            int delta = -(e.Delta / 120) * 40;
            int val = Math.Max(0, Math.Min(_bodyHeight - (ClientSize.Height - HeadH - 4), _scroll.Value + delta));
            _scroll.Configure(0, _bodyHeight, Math.Max(60, ClientSize.Height - HeadH - 4), val);
            _body.Top = HeadH + 4 - val;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Border))
            {
                e.Graphics.DrawLine(pen, 0, 0, Width, 0);
                e.Graphics.DrawLine(pen, 0, HeadH - 1, Width, HeadH - 1);
            }
        }
    }
}
