// 小地图画布：显示小地图截图，叠加"1 距"网格（网格宽度由 1 屏像素 / 10 计算），
// 用户在上面点两下确定发射位和目标位。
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

        public PointF RedPt, BluePt;    // 识别到的红/蓝点中心（图像坐标）
        public bool HasRed, HasBlue;

        public PointF FirePt, TargetPt;
        public bool HasFire, HasTarget;

        public event EventHandler Picked;

        // 手动校准：点两下量出取景框宽度（= 一屏）
        public bool CalibMode;
        public PointF CalibA;
        public bool HasCalibA;
        public event Action<float> Calibrated;

        public MiniMapCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Cross;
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
            HasFire = HasTarget = false;
            HasBox = false;
            FitImage();
            Invalidate();
        }

        public void SetDots(PointF red, bool hasRed, PointF blue, bool hasBlue)
        {
            RedPt = red; HasRed = hasRed;
            BluePt = blue; HasBlue = hasBlue;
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
            if (HasFire && HasTarget && !CalibMode) return;

            float rx = (float)((e.X - _fit.X) / _scale);
            float ry = (float)((e.Y - _fit.Y) / _scale);
            if (rx < 0 || ry < 0 || rx >= _img.Width || ry >= _img.Height) return;

            if (CalibMode)
            {
                if (!HasCalibA) { CalibA = new PointF(rx, ry); HasCalibA = true; }
                else
                {
                    float dx = rx - CalibA.X;
                    CalibMode = false;
                    HasCalibA = false;
                    if (Calibrated != null) Calibrated(Math.Abs(dx));
                }
                Invalidate();
                return;
            }

            // 点在圆点附近就吸附到识别中心；否则按点击位置（任意点选）
            PointF snap;
            if (!SnapToDot(rx, ry, out snap)) snap = new PointF(rx, ry);

            if (!HasFire) { FirePt = snap; HasFire = true; }
            else
            {
                if (Math.Abs(snap.X - FirePt.X) < 1 && Math.Abs(snap.Y - FirePt.Y) < 1) return; // 同一个点
                TargetPt = snap;
                HasTarget = true;
                if (Picked != null) Picked(this, EventArgs.Empty);
            }
            Invalidate();
        }

        /// <summary>把点击位置吸附到最近的识别圆点（半径按 1.5 距）</summary>
        bool SnapToDot(float x, float y, out PointF snap)
        {
            snap = PointF.Empty;
            float rad = (float)Math.Max(10, _pxPerUnit * 1.5);
            float best = float.MaxValue;
            bool found = false;

            if (HasRed)
            {
                float d = DistSq(x, y, RedPt);
                if (d <= rad * rad && d < best) { best = d; snap = RedPt; found = true; }
            }
            if (HasBlue)
            {
                float d = DistSq(x, y, BluePt);
                if (d <= rad * rad && d < best) { best = d; snap = BluePt; found = true; }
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
                    g.DrawString("先点「获取小地图」", new Font("Microsoft YaHei UI", 8.5F), b, new RectangleF(0, 0, Width, Height), sf);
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

            // 识别到的圆点：画一个细圈标出来
            if (HasRed && !(HasFire && DistSq(FirePt.X, FirePt.Y, RedPt) < 1) && !(HasTarget && DistSq(TargetPt.X, TargetPt.Y, RedPt) < 1))
                DrawRing(g, RedPt, Color.FromArgb(255, 90, 90));
            if (HasBlue && !(HasFire && DistSq(FirePt.X, FirePt.Y, BluePt) < 1) && !(HasTarget && DistSq(TargetPt.X, TargetPt.Y, BluePt) < 1))
                DrawRing(g, BluePt, Color.FromArgb(110, 160, 255));

            if (CalibMode && HasCalibA)
                DrawRing(g, CalibA, Color.FromArgb(255, 200, 80));

            if (HasFire) DrawMark(g, FirePt, Color.FromArgb(120, 200, 255), "发");
            if (HasTarget) DrawMark(g, TargetPt, Color.FromArgb(255, 120, 120), "标");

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
