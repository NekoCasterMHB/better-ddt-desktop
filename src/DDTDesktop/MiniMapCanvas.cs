// 小地图画布：显示小地图截图，叠加"1 距"网格（网格宽度由 1 屏像素 / 10 计算）。
// 目标/自己通过下方的队伍按钮选择；也可用「自定义位置」后点画布手动指定目标。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class MiniMapCanvas : Control
    {
        Bitmap _img;
        RectangleF _fit;
        double _scale = 1;
        double _pxPerUnit = 12.6;   // 1 距 = 多少图像像素

        public RectangleF BoxRect;      // 自动识别到的取景框（ROI 坐标），画红线核对
        public bool HasBox;

        public RectangleF PanelRect;    // 识别到的小地图面板（ROI 坐标），画绿线核对
        public bool HasPanel;

        public bool HasImage { get { return _img != null; } }

        public PointF[] RedDots = new PointF[0];    // 识别到的全部圆点（ROI 坐标，从左到右）
        public PointF[] BlueDots = new PointF[0];

        public PointF RedPt, BluePt;    // 兼容字段：第一个红/蓝点
        public bool HasRed, HasBlue;

        public PointF FirePt, TargetPt;   // 我（发射位）/ 目标
        public bool HasFire, HasTarget;

        public event EventHandler Picked;   // 目标确定（按钮或自定义点选）后触发 → 重算角度/力度

        // 自定义点选模式：None = 不响应画布点击；Target = 下一击设为目标；Self = 设为自己
        public enum PickModes { None, Target, Self }
        public PickModes PickMode;

        // 目标高亮闪烁
        readonly Timer _blink = new Timer();
        bool _blinkOn = true;

        public MiniMapCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Cross;

            _blink.Interval = 350;
            _blink.Tick += delegate { _blinkOn = !_blinkOn; if (HasTarget) Invalidate(); };
            _blink.Start();
        }

        /// <summary>1 距对应多少图像像素（= 一屏像素 / 10）</summary>
        public double PxPerUnit
        {
            get { return _pxPerUnit; }
            set
            {
                if (value < 1) value = 1;
                if (Math.Abs(_pxPerUnit - value) > 0.001) { _pxPerUnit = value; Invalidate(); }
            }
        }

        public void SetImage(Bitmap roi)
        {
            if (_img != null) _img.Dispose();
            _img = roi == null ? null : new Bitmap(roi);
            FitImage();
            Invalidate();
        }

        public void SetDots(PointF[] red, PointF[] blue)
        {
            RedDots = red ?? new PointF[0];
            BlueDots = blue ?? new PointF[0];
            HasRed = RedDots.Length > 0;
            HasBlue = BlueDots.Length > 0;
            if (HasRed) RedPt = RedDots[0];
            if (HasBlue) BluePt = BlueDots[0];
            Invalidate();
        }

        public void ResetPicks()
        {
            HasFire = HasTarget = false;
            Invalidate();
        }

        void FitImage()
        {
            if (_img == null) { _fit = RectangleF.Empty; return; }
            float sx = (float)Width / _img.Width;
            float sy = (float)Height / _img.Height;
            _scale = Math.Min(sx, sy);
            float dw = (float)(_img.Width * _scale), dh = (float)(_img.Height * _scale);
            _fit = new RectangleF((Width - dw) / 2f, (Height - dh) / 2f, dw, dh);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            FitImage();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (_img == null || e.Button != MouseButtons.Left) return;
            if (PickMode == PickModes.None) return;

            float rx = (float)((e.X - _fit.X) / _scale);
            float ry = (float)((e.Y - _fit.Y) / _scale);
            if (rx < 0 || ry < 0 || rx >= _img.Width || ry >= _img.Height) return;

            // 点在圆点附近就吸附到识别中心；否则按点击位置
            PointF snap;
            if (!SnapToDot(rx, ry, out snap)) snap = new PointF(rx, ry);

            if (PickMode == PickModes.Self) { FirePt = snap; HasFire = true; PickMode = PickModes.None; }
            else { TargetPt = snap; HasTarget = true; PickMode = PickModes.None; }

            if (Picked != null) Picked(this, EventArgs.Empty);
            Invalidate();
        }

        /// <summary>把点击位置吸附到最近的识别圆点（半径按 1.5 距）</summary>
        bool SnapToDot(float x, float y, out PointF snap)
        {
            snap = PointF.Empty;
            float rad = (float)Math.Max(10, _pxPerUnit * 1.5);
            float best = float.MaxValue;
            bool found = false;
            foreach (var p in RedDots)
            {
                float d = DistSq(x, y, p);
                if (d <= rad * rad && d < best) { best = d; snap = p; found = true; }
            }
            foreach (var p in BlueDots)
            {
                float d = DistSq(x, y, p);
                if (d <= rad * rad && d < best) { best = d; snap = p; found = true; }
            }
            return found;
        }

        static float DistSq(float x, float y, PointF p)
        {
            float dx = x - p.X, dy = y - p.Y;
            return dx * dx + dy * dy;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, 0, 0, Width, Height);

            if (_img == null)
            {
                using (var b = new SolidBrush(Theme.TextDim))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("打开屏距计算后自动检测小地图", new Font("Microsoft YaHei UI", 8.5F), b, new RectangleF(0, 0, Width, Height), sf);
                }
                return;
            }

            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(_img, _fit);

            DrawGrid(g);

            // 识别到的小地图面板：1px 绿线（外扩 1px，避免被图像边缘盖住）
            if (HasPanel)
            {
                var pf = new RectangleF(_fit.X + (float)(PanelRect.X * _scale) - 1, _fit.Y + (float)(PanelRect.Y * _scale) - 1,
                                        (float)(PanelRect.Width * _scale) + 2, (float)(PanelRect.Height * _scale) + 2);
                using (var pen = new Pen(Color.FromArgb(80, 220, 90), 1f))
                    g.DrawRectangle(pen, pf.X, pf.Y, pf.Width, pf.Height);
            }

            // 自动识别到的取景框：1px 红线，用来核对识别是否准确
            if (HasBox)
            {
                var rf = new RectangleF(_fit.X + (float)(BoxRect.X * _scale), _fit.Y + (float)(BoxRect.Y * _scale),
                                        (float)(BoxRect.Width * _scale), (float)(BoxRect.Height * _scale));
                using (var pen = new Pen(Color.FromArgb(255, 40, 40), 1f))
                    g.DrawRectangle(pen, rf.X, rf.Y, rf.Width, rf.Height);
            }

            // 全部识别到的圆点：细圈（红队/蓝队），已选中的不重复画
            foreach (var p in RedDots)
                if (!(HasFire && DistSq(FirePt.X, FirePt.Y, p) < 1) && !(HasTarget && DistSq(TargetPt.X, TargetPt.Y, p) < 1))
                    DrawRing(g, p, Color.FromArgb(255, 90, 90));
            foreach (var p in BlueDots)
                if (!(HasFire && DistSq(FirePt.X, FirePt.Y, p) < 1) && !(HasTarget && DistSq(TargetPt.X, TargetPt.Y, p) < 1))
                    DrawRing(g, p, Color.FromArgb(110, 160, 255));

            if (HasFire) DrawMark(g, FirePt, Color.FromArgb(120, 220, 140), "我");
            if (HasTarget)
            {
                // 目标：闪烁高亮
                if (_blinkOn)
                {
                    var pt = Map(TargetPt);
                    using (var pen = new Pen(Color.FromArgb(255, 80, 80), 2f))
                        g.DrawEllipse(pen, pt.X - 10, pt.Y - 10, 20, 20);
                }
                DrawMark(g, TargetPt, Color.FromArgb(255, 120, 120), "目");
            }

            if (HasFire && HasTarget)
            {
                using (var pen = new Pen(Color.FromArgb(230, 220, 120), 1.2f))
                {
                    pen.DashStyle = DashStyle.Dash;
                    g.DrawLine(pen, Map(FirePt), Map(TargetPt));
                }
            }
        }

        /// <summary>按 1 距画网格，每 10 格（一屏）加粗</summary>
        void DrawGrid(Graphics g)
        {
            if (_pxPerUnit < 2) return;
            float step = (float)(_pxPerUnit * _scale);
            if (step < 3) return;
            int i = 0;
            using (var thin = new Pen(Color.FromArgb(70, 200, 230, 255), 1f))
            using (var bold = new Pen(Color.FromArgb(110, 255, 220, 120), 1.2f))
            {
                for (float x = _fit.Left; x <= _fit.Right; x += step, i++)
                    g.DrawLine(i % 10 == 0 ? bold : thin, x, _fit.Top, x, _fit.Bottom);
                i = 0;
                for (float y = _fit.Top; y <= _fit.Bottom; y += step, i++)
                    g.DrawLine(i % 10 == 0 ? bold : thin, _fit.Left, y, _fit.Right, y);
            }
        }

        PointF Map(PointF p)
        {
            return new PointF(_fit.X + (float)(p.X * _scale), _fit.Y + (float)(p.Y * _scale));
        }

        void DrawRing(Graphics g, PointF p, Color c)
        {
            var pt = Map(p);
            using (var pen = new Pen(c, 1f))
                g.DrawEllipse(pen, pt.X - 8, pt.Y - 8, 16, 16);
        }

        void DrawMark(Graphics g, PointF p, Color c, string label)
        {
            var pt = Map(p);
            using (var pen = new Pen(c, 1.6f))
            {
                g.DrawEllipse(pen, pt.X - 6, pt.Y - 6, 12, 12);
                g.DrawLine(pen, pt.X - 10, pt.Y, pt.X + 10, pt.Y);
                g.DrawLine(pen, pt.X, pt.Y - 10, pt.X, pt.Y + 10);
            }
            using (var b = new SolidBrush(c))
                g.DrawString(label, new Font("Microsoft YaHei UI", 7F), b, pt.X + 7, pt.Y - 16);
        }
    }
}
