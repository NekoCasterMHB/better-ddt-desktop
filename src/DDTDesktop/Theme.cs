// 主题与 GDI+ 绘制辅助
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(24, 26, 34);
        public static readonly Color Panel = Color.FromArgb(32, 35, 46);
        public static readonly Color Card = Color.FromArgb(42, 46, 60);
        public static readonly Color CardHover = Color.FromArgb(52, 58, 76);
        public static readonly Color Accent = Color.FromArgb(70, 120, 220);
        public static readonly Color AccentHover = Color.FromArgb(90, 145, 240);
        public static readonly Color TextMain = Color.FromArgb(230, 233, 240);
        public static readonly Color TextDim = Color.FromArgb(150, 158, 175);
        public static readonly Color Border = Color.FromArgb(60, 66, 84);
        public static readonly Color Ok = Color.FromArgb(120, 200, 140);
        public static readonly Color Err = Color.FromArgb(230, 120, 120);

        // ---- GDI 资源复用 ----
        // 自绘控件每次 OnPaint 都 new Font/new StringFormat 会持续泄漏 GDI 句柄
        // （长期挂机 / 标签拖动动画时尤其明显），这里集中缓存，全进程只建一次。
        static readonly Dictionary<string, Font> _fonts = new Dictionary<string, Font>();

        public static Font GetFont(string family, float size, FontStyle style = FontStyle.Regular)
        {
            // PerMonitorV2 下字体按显示器 DPI 原生放大；只有调试强制缩放时才手动乘系数。
            float px = size;
            if (Dpi.DebugScale > 1f) px = size * Dpi.DebugScale;
            string key = family + "|" + px.ToString("0.###") + "|" + (int)style;
            Font f;
            if (!_fonts.TryGetValue(key, out f))
            {
                f = new Font(family, px, style);
                _fonts[key] = f;
            }
            return f;
        }

        /// <summary>
        /// 用来替换散落的 new Font(...)：按 DPI 缩放字号，但每次都返回新实例。
        /// 原有代码里有 using/Dispose 字体的地方，若返回缓存实例会把全局字体释放掉。
        /// </summary>
        public static Font UiFont(string family, float size, FontStyle style = FontStyle.Regular)
        {
            float px = size;
            if (Dpi.DebugScale > 1f) px = size * Dpi.DebugScale;
            return new Font(family, px, style);
        }

        public static readonly StringFormat SfEllipsis = new StringFormat
        {
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
        };

        public static readonly StringFormat SfEllipsisCenter = new StringFormat
        {
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
            LineAlignment = StringAlignment.Center,
        };

        public static readonly StringFormat SfCenter = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
        };

        public static readonly StringFormat SfCenterEllipsis = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
        };

        public static readonly StringFormat SfFar = new StringFormat
        {
            Alignment = StringAlignment.Far,
        };

        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRounded(Graphics g, RectangleF r, float radius, Color c)
        {
            using (var path = RoundedRect(r, radius))
            using (var b = new SolidBrush(c))
                g.FillPath(b, path);
        }

        public static void DrawRounded(Graphics g, RectangleF r, float radius, Color c, float width)
        {
            using (var path = RoundedRect(r, radius))
            using (var pen = new Pen(c, width))
                g.DrawPath(pen, path);
        }
    }

    /// <summary>
    /// 不显示焦点虚框的按钮：标题栏上的图标按钮被点击后会获得焦点，
    /// WinForms 默认会在按钮内部画出焦点矩形（就是那条方框线），这里禁掉。
    /// </summary>
    /// <summary>带图标的高亮按钮（圆角 + 矢量手柄图标 + 中文文字）</summary>
    public class AssistButton : IconButton
    {
        public string Label = "多开助手";
        public float Radius = 7f;
        bool _hot;

        public AssistButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint, true);
            Cursor = Cursors.Hand;
            MouseEnter += delegate { _hot = true; Invalidate(); };
            MouseLeave += delegate { _hot = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 先铺父容器底色，圆角外的区域才不会露出黑边
            using (var pb = new SolidBrush(Parent != null ? Parent.BackColor : Theme.Bg))
                g.FillRectangle(pb, ClientRectangle);

            Color hover = FlatAppearance.MouseOverBackColor;
            Color bg = Enabled ? (_hot && !hover.IsEmpty ? hover : BackColor) : Theme.Card;
            Theme.FillRounded(g, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), Dpi.SF(Radius), bg);

            Color fg = Enabled ? ForeColor : Color.Gray;
            float ih = Dpi.S(16);
            Icons.Draw(g, Icons.Kind.Gamepad,
                new RectangleF(Dpi.S(9), (Height - ih) / 2f, ih, ih), fg, 1f);
            // 用 GDI TextRenderer（ClearType）而不是 GDI+ DrawString，否则小字号中文会发虚
            var tf = Theme.GetFont("Microsoft YaHei UI", 8.5F, FontStyle.Bold);
            TextRenderer.DrawText(g, Label, tf,
                new Rectangle(Dpi.S(30), 0, Math.Max(1, Width - Dpi.S(34)), Height), fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>圆角实心按钮（标题栏上的「购买 Boss 战」等），自绘避免 WinForms 的直角边框</summary>
    public class RoundedButton : IconButton
    {
        public float Radius = 7f;
        bool _hot;

        public RoundedButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint, true);
            Cursor = Cursors.Hand;
            MouseEnter += delegate { _hot = true; Invalidate(); };
            MouseLeave += delegate { _hot = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pb = new SolidBrush(Parent != null ? Parent.BackColor : Theme.Bg))
                g.FillRectangle(pb, ClientRectangle);

            Color hover = FlatAppearance.MouseOverBackColor;
            Color bg = Enabled ? (_hot && !hover.IsEmpty ? hover : BackColor) : Theme.Card;
            Theme.FillRounded(g, new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), Dpi.SF(Radius), bg);

            var tr = new Rectangle(Dpi.S(6), 0, Math.Max(1, Width - Dpi.S(12)), Height);
            TextRenderer.DrawText(g, Text, Font, tr,
                Enabled ? ForeColor : Theme.TextDim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    public class IconButton : Button
    {
        public IconButton()
        {
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }
        protected override bool ShowFocusCues { get { return false; } }
        protected override bool ShowKeyboardCues { get { return false; } }
    }
}
