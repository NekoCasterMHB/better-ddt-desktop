// 主题与 GDI+ 绘制辅助
using System;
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
    /// <summary>带图标的高亮按钮（Segoe MDL2 图标 + 中文文字，自绘避免字体混排问题）</summary>
    public class AssistButton : IconButton
    {
        public string Glyph = "";     // Game controller（手柄）
        public string Label = "多开助手";

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, ClientRectangle);
            Color fg = Enabled ? ForeColor : Color.Gray;
            using (var gf = new Font("Segoe MDL2 Assets", 10.5F))
            using (var tb = new SolidBrush(fg))
                g.DrawString(Glyph, gf, tb, 9, (Height - gf.Height) / 2f - 1);
            using (var tf = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold))
            using (var tb = new SolidBrush(fg))
                g.DrawString(Label, tf, tb, 29, (Height - tf.Height) / 2f - 1);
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
