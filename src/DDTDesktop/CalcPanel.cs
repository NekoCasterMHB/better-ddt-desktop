// 屏距计算器（不做图像识别，全靠校准 + 点选，稳定可预期）
//   1 获取位置 —— 截取当前画面右侧的小地图区域，画进面板
//   2 选择目标 —— 在图上点两下：第 1 下=发射位、第 2 下=目标位，自动算屏距与高差
//   风力手填；「一屏像素」可调（画布上的网格会跟着变），网格每 10 格加粗 = 一屏 = 10 距
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class CalcPanel : Panel
    {
        const int HeadH = 40;

        readonly IconButton _closeBtn = new IconButton();
        readonly Button _posBtn = new Button();
        readonly Button _pickBtn = new Button();
        readonly Button _calibBtn = new Button();
        readonly MiniMapCanvas _map = new MiniMapCanvas();
        readonly StyleTable _table = new StyleTable();
        readonly WindInput _wind = new WindInput();
        readonly Label _step = new Label();
        readonly Label _dist = new Label();
        readonly Label _advice = new Label();
        readonly Label _detail = new Label();
        readonly Label _capStyle = new Label();
        readonly Label _capWind = new Label();

        double _screenPx = 126;      // 一屏像素（自动识别得到，界面不显示）
        double _distance = -1;
        double _height;
        bool _busy;

        public Func<GamePanel> GetActivePanel;
        public event EventHandler CloseRequested;

        public CalcPanel()
        {
            Dock = DockStyle.Top;
            Height = 340;
            BackColor = Theme.Panel;
            Visible = false;

            var title = new Label
            {
                Text = "屏距计算",
                ForeColor = Theme.TextMain,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold),
                Location = new Point(14, 11),
                AutoSize = true,
            };
            Controls.Add(title);

            _closeBtn.Text = "\uE8BB";
            _closeBtn.Font = new Font("Segoe MDL2 Assets", 10F);
            _closeBtn.Size = new Size(30, 26);
            _closeBtn.ForeColor = Theme.TextDim;
            _closeBtn.BackColor = Theme.Panel;
            _closeBtn.FlatStyle = FlatStyle.Flat;
            _closeBtn.FlatAppearance.BorderSize = 0;
            _closeBtn.Click += delegate { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); };
            Controls.Add(_closeBtn);

            SetupStepButton(_posBtn, "① 获取小地图", delegate { ScanPositions(); });
            SetupStepButton(_pickBtn, "② 选择目标", delegate { StartPicking(); });
            _pickBtn.Enabled = false;

            SetupStepButton(_calibBtn, "校准一屏", delegate { StartCalib(); });
            _calibBtn.Font = new Font("Microsoft YaHei UI", 7.5F);
            _map.Calibrated += delegate (float px)
            {
                if (px < 40) { _step.Text = "量得太窄，请重新点取景框左右边缘"; return; }
                _screenPx = px;
                _map.PxPerUnit = px / 10.0;
                _step.Text = "已校准：一屏 " + px.ToString("0") + "px";
                if (_distance > 0) OnPicked();
                _map.Invalidate();
            };

            Controls.Add(_map);
            _map.Picked += delegate { OnPicked(); };

            _wind.ValueChanged += delegate { Recalc(); };
            Controls.Add(_wind);

            _step.ForeColor = Theme.TextDim;
            _step.Font = new Font("Microsoft YaHei UI", 8F);
            _step.AutoSize = false;
            _step.Text = "第 1 步：点「获取小地图」";
            Controls.Add(_step);

            _dist.ForeColor = Theme.TextMain;
            _dist.Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            _dist.AutoSize = false;
            _dist.Text = "屏距 — · 高差 —";
            Controls.Add(_dist);

            _table.SetData(DdtFormula.Styles, new double[0], new double[0], "65度");
            _table.SelectionChanged += delegate { Recalc(); };
            Controls.Add(_table);

            _advice.ForeColor = Theme.AccentHover;
            _advice.Font = new Font("Segoe UI", 11.5F, FontStyle.Bold);
            _advice.AutoSize = false;
            _advice.Text = "角度 — · 力度 —";
            Controls.Add(_advice);

            _detail.ForeColor = Theme.TextDim;
            _detail.Font = new Font("Microsoft YaHei UI", 7.5F);
            _detail.AutoSize = false;
            Controls.Add(_detail);
        }

        void SetupStepButton(Button b, string text, EventHandler onClick)
        {
            b.Text = text;
            b.Font = new Font("Microsoft YaHei UI", 8F);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Theme.Card;
            b.ForeColor = Theme.TextMain;
            b.Cursor = Cursors.Hand;
            b.Click += delegate { if (!_busy) onClick(b, EventArgs.Empty); };
            Controls.Add(b);
        }

        void SetStepButton(Button b, bool enabled)
        {
            b.Enabled = enabled;
            b.BackColor = enabled ? Theme.Accent : Theme.Card;
            b.ForeColor = enabled ? Color.White : Theme.TextDim;
        }

        // ---------- 第 1 步：获取位置 ----------
        void ScanPositions()
        {
            GamePanel gp = GetActivePanel == null ? null : GetActivePanel();
            if (gp == null) { _step.Text = "请先打开一个游戏标签"; return; }

            _busy = true;
            SetStepButton(_posBtn, false);
            _step.Text = "正在截取小地图…";

            _distance = -1; _height = 0;
            _wind.Clear();
            _map.ResetPicks();
            SetStepButton(_pickBtn, false);
            _dist.Text = "屏距 — · 高差 —";
            _advice.Text = "角度 — · 力度 —";

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Bitmap roiBmp = null;
                MiniMapInfo info = null;
                string err = null;
                try
                {
                    byte[] png = gp.CapturePngForAnalysis();
                    if (png == null) err = "截图失败";
                    else
                    {
                        try
                        {
                            string ddir = Paths.DataDir;
                            Directory.CreateDirectory(ddir);
                            File.WriteAllBytes(Path.Combine(ddir, "minimap_shot_" + DateTime.Now.ToString("HHmmss") + ".png"), png);
                        }
                        catch { }
                        using (var ms = new MemoryStream(png))
                        using (var bmp = new Bitmap(ms))
                        {
                            info = ScreenDistanceVision.AnalyzeMiniMap(bmp);
                            // 小地图大小随地图不同，从右上角多取一块，保证整块都在
                            // 用识别到的小地图面板当裁剪范围；识别失败退回右上角固定比例
                            Rectangle crop = (info != null && info.Ok) ? info.Roi
                                : new Rectangle(Math.Max(0, bmp.Width - Math.Max(120, (int)(bmp.Width * 0.25))), 0,
                                                Math.Max(120, (int)(bmp.Width * 0.25)), Math.Max(120, (int)(bmp.Height * 0.24)));
                            if (crop.Right > bmp.Width) crop.Width = bmp.Width - crop.X;
                            if (crop.Bottom > bmp.Height) crop.Height = bmp.Height - crop.Y;
                            roiBmp = bmp.Clone(crop, bmp.PixelFormat);
                        }
                    }
                }
                catch (Exception ex) { err = ex.Message; }

                try
                {
                    BeginInvoke((Action)delegate
                    {
                        _busy = false;
                        SetStepButton(_posBtn, true);
                        if (roiBmp == null)
                        {
                            _step.Text = err ?? "截取失败";
                            _map.SetImage(null);
                            return;
                        }
                        _map.SetImage(roiBmp);

                        if (info != null)
                        {
                            _map.SetDots(new PointF(info.Red.X - info.Roi.X, info.Red.Y - info.Roi.Y), info.HasRed,
                                         new PointF(info.Blue.X - info.Roi.X, info.Blue.Y - info.Roi.Y), info.HasBlue);
                        }
                        if (info != null && info.Ok)
                        {
                            // 自动识别成功：用框宽当标定，并在图上画绿线（面板）/红线（取景框）供核对
                            // 注意 BoxRect 是全截图坐标，要换算到 ROI（面板）坐标
                            _screenPx = info.BoxWidth;
                            _map.PxPerUnit = _screenPx / 10.0;
                            _map.BoxRect = new RectangleF(info.BoxRect.X - info.Roi.X, info.BoxRect.Y - info.Roi.Y,
                                                          info.BoxRect.Width, info.BoxRect.Height);
                            _map.HasBox = true;
                            _map.PanelRect = new RectangleF(info.Panel.X - info.Roi.X, info.Panel.Y - info.Roi.Y,
                                                            info.Panel.Width, info.Panel.Height);
                            _map.HasPanel = true;
                            _map.Invalidate();
                            _step.Text = "点两个圆点选发射/目标（绿线=小地图面板，红线=取景框）";
                        }
                        else
                        {
                            _map.HasBox = false;
                            _map.HasPanel = false;
                            _step.Text = "没识别到取景框，按默认 126px 估算";
                        }
                        SetStepButton(_pickBtn, true);
                    });
                }
                catch { }
            });
        }

        void StartCalib()
        {
            if (!_map.HasImage) { _step.Text = "先点「① 获取小地图」"; return; }
            _map.CalibMode = true;
            _map.HasCalibA = false;
            _step.Text = "依次点取景框的左边缘、右边缘";
            _map.Invalidate();
        }

        // ---------- 第 2 步：选择目标 ----------
        void StartPicking()
        {
            _map.ResetPicks();
            _distance = -1; _height = 0;
            _dist.Text = "屏距 — · 高差 —";
            _advice.Text = "角度 — · 力度 —";
            _step.Text = "点一下圆点=发射位，再点另一个=目标位（坐标取识别值）";
        }

        void OnPicked()
        {
            if (!_map.HasFire || !_map.HasTarget) return;
            var f = _map.FirePt;
            var t = _map.TargetPt;
            double ppu = _map.PxPerUnit;

            double dx = t.X - f.X, dy = t.Y - f.Y;
            _distance = Math.Sqrt(dx * dx + dy * dy) / ppu;
            _height = (f.Y - t.Y) / ppu;      // 目标在地图上方（y 更小）→ 正 = 低打高

            _dist.Text = "屏距 " + _distance.ToString("0.0") + " 距 · 高差 " + _height.ToString("+0.0;-0.0;0.0");
            _step.Text = "拖动「一屏」可校准网格；填好风力即出建议";
            Recalc();
        }

        void Recalc()
        {
            double wind = _wind.SignedWind;
            string style = string.IsNullOrEmpty(_table.Selected) ? "65度" : _table.Selected;

            if (_distance <= 0)
            {
                _advice.Text = "角度 — · 力度 —";
                _table.SetData(DdtFormula.Styles, new double[0], new double[0], style);
                return;
            }

            // 一次算完所有打法（角度 + 力度），加上自定义角度那一行
            int n = DdtFormula.Styles.Length;
            var angles = new double[n + 1];
            var powers = new double[n + 1];
            for (int i = 0; i < n; i++)
            {
                var r = DdtFormula.Suggest(DdtFormula.Styles[i], _distance, wind, _height);
                angles[i] = r.Angle;
                powers[i] = r.Power;
            }
            var custom = DdtFormula.SuggestCustom(_table.CustomAngle > 0 ? _table.CustomAngle : 65, _distance, wind, _height);
            angles[n] = _table.CustomAngle > 0 ? custom.Angle : 0;
            powers[n] = _table.CustomAngle > 0 ? custom.Power : 0;
            _table.SetData(DdtFormula.Styles, angles, powers, style);

            var a = (_table.Selected == StyleTable.CustomName)
                ? custom
                : DdtFormula.Suggest(style, _distance, wind, _height);
            _advice.Text = "角度 " + Math.Round(a.Angle) + "° · 力度 " + Math.Round(a.Power);
            var extra = a.Note;
            if (Math.Abs(a.EffectiveDistance - _distance) > 0.05)
                extra += "；折算屏距 " + a.EffectiveDistance.ToString("0.0") + " 距";
            var warn = DdtFormula.Warn(_distance);
            if (warn.Length > 0) extra += "\n" + warn;
            _detail.Text = extra;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int w = Width;
            _closeBtn.Location = new Point(w - 38, 7);

            int by = HeadH + 6;
            int bw = (w - 28 - 12) / 3;
            _posBtn.SetBounds(14, by, bw, 26);
            _pickBtn.SetBounds(14 + bw + 6, by, bw, 26);
            _calibBtn.SetBounds(14 + (bw + 6) * 2, by, bw, 26);

            int mapY = by + 32;
            int mapH = Math.Max(70, Math.Min(150, Height - mapY - 310));   // 给风力区 + 表格留够空间
            _map.SetBounds(14, mapY, w - 28, mapH);

            int windY = mapY + mapH + 2;
            _wind.SetBounds(14, windY, w - 28, 38);   // 框高 28 + 上下留白

            int y = windY + 42;
            _step.SetBounds(14, y, w - 28, 16);
            y += 18;
            _dist.SetBounds(14, y, w - 28, 18);
            y += 20;
            _advice.SetBounds(14, y, w - 28, 22);
            y += 24;
            _table.SetBounds(14, y, w - 28, _table.PreferHeight);
            y += _table.PreferHeight + 4;
            _detail.SetBounds(14, y, w - 28, Math.Max(16, Height - y - 4));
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
