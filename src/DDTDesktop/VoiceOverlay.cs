// 按住说话时的半透明遮罩：讲话中 + 三格音量信号 + 「松手后识别文字」
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class VoiceOverlay : Form
    {
        readonly Timer _timer = new Timer();
        Func<float> _level;
        float _shown;
        bool _recognizing;

        public VoiceOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.FromArgb(20, 22, 28);
            Opacity = 0.86;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Dpi.S(320), Dpi.S(132));
            _timer.Interval = 60;
            _timer.Tick += delegate { Tick(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000;   // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000080;   // WS_EX_TOOLWINDOW（不出现在 Alt+Tab）
                return cp;
            }
        }

        /// <summary>显示在指定屏幕矩形（游戏画面）中央</summary>
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;

        public void ShowFor(Rectangle screenRect, Func<float> levelProvider)
        {
            _level = levelProvider;
            _recognizing = false;
            _shown = 0;
            int w = Dpi.S(320), h = Dpi.S(132);
            Location = new Point(
                screenRect.Left + (screenRect.Width - w) / 2,
                screenRect.Top + (screenRect.Height - h) / 2);
            if (!Visible) Show();
            // 不能用 BringToFront/Activate：会抢走游戏焦点，主窗 Deactivate 会把遮罩藏掉
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            _timer.Start();
            Invalidate();
        }

        /// <summary>松手后切到「识别中…」</summary>
        public void SetRecognizing()
        {
            if (!Visible) return;
            _recognizing = true;
            _level = null;
            Invalidate();
        }

        public void HideOverlay()
        {
            _timer.Stop();
            _level = null;
            _recognizing = false;
            if (Visible) Hide();
        }

        void Tick()
        {
            float target = 0;
            if (!_recognizing && _level != null)
            {
                try { target = Math.Max(0, Math.Min(1, _level())); } catch { }
            }
            // 上升快、回落慢，信号格看起来不抖
            _shown += (target - _shown) * (target > _shown ? 0.45f : 0.18f);
            if (_shown < 0.01f) _shown = 0;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);

            using (var pen = new Pen(Theme.Border, 1))
            using (var path = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), Dpi.S(10)))
                g.DrawPath(pen, path);

            string title = _recognizing ? "识别中…" : "讲话中";
            string hint = _recognizing ? "请稍候" : "松手后识别文字";

            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (var f = new Font("Microsoft YaHei UI", 12.5F, FontStyle.Bold))
            using (var b = new SolidBrush(_recognizing ? Theme.TextDim : Theme.TextMain))
                g.DrawString(title, f, b, new RectangleF(0, Dpi.S(14), Width, Dpi.S(28)), sf);

            // 三格信号：随音量逐格点亮
            int bw = Dpi.S(10), gap = Dpi.S(9);
            int total = bw * 3 + gap * 2;
            int left = (Width - total) / 2;
            int baseBottom = Dpi.S(90);
            int[] heights = { Dpi.S(12), Dpi.S(20), Dpi.S(28) };
            float[] thresholds = { 0.02f, 0.08f, 0.18f };
            for (int i = 0; i < 3; i++)
            {
                bool lit = _recognizing || _shown >= thresholds[i];
                float grow = _recognizing ? 0.55f : (0.45f + 0.55f * _shown);
                int h = Math.Max(Dpi.S(4), (int)(heights[i] * grow));
                var r = new Rectangle(left + i * (bw + gap), baseBottom - h, bw, h);
                using (var path = RoundRect(r, Dpi.S(3)))
                using (var b = new SolidBrush(lit ? Theme.Accent : Color.FromArgb(58, 62, 72)))
                    g.FillPath(b, path);
            }

            using (var f = new Font("Segoe UI", 8.5F))
            using (var b = new SolidBrush(Theme.TextDim))
                g.DrawString(hint, f, b, new RectangleF(0, Dpi.S(102), Width, Dpi.S(20)), sf);
        }

        static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var p = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}
