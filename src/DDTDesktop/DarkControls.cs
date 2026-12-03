// 深色原生控件替代：CheckBox / RadioButton / TextBox / ComboBox。
// WinForms 原生控件在高对比主题下会露出白底，这里统一改成与 Theme 一致的暗色外观。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DDTDesktop
{
    public static class DarkControls
    {
        /// <summary>让系统滚动条使用暗色主题（Win10 1809+ 有效，旧系统会静默忽略）</summary>
        public static void DarkenScrollbar(Control c)
        {
            if (c == null) return;
            if (c.IsHandleCreated) Apply(c.Handle);
            else c.HandleCreated += delegate { Apply(c.Handle); };
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hWnd, string subApp, string subIdList);

        static void Apply(IntPtr h)
        {
            try { SetWindowTheme(h, "DarkMode_Explorer", null); } catch { }
        }

        /// <summary>
        /// 显式铺设父容器底色。透明自绘控件如果没有清背景，
        /// WM_PAINT 复用的表面里会残留窗口其他区域的旧像素（重影/花屏）。
        /// </summary>
        public static void PaintParent(Graphics g, Control c)
        {
            Color bg = Theme.Bg;
            Control p = c == null ? null : c.Parent;
            while (p != null)
            {
                if (p.BackColor.A == 255) { bg = p.BackColor; break; }
                p = p.Parent;
            }
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, c.ClientRectangle);
        }

        public static void Prepare(Graphics g)
        {
            try { g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit; } catch { }
            g.SmoothingMode = SmoothingMode.AntiAlias;
        }
    }

    /// <summary>深色复选框：自绘方框 + 对勾，文字走 TextRenderer（ClearType）</summary>
    public class DarkCheckBox : CheckBox
    {
        bool _hot;

        public DarkCheckBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            ForeColor = Theme.TextMain;
            Font = Theme.UiFont("Microsoft YaHei UI", 9F);
            Cursor = Cursors.Hand;
            MouseEnter += delegate { _hot = true; Invalidate(); };
            MouseLeave += delegate { _hot = false; Invalidate(); };
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size t = TextRenderer.MeasureText(Text, Font);
            return new Size(t.Width + Dpi.S(28), Math.Max(Dpi.S(20), t.Height + Dpi.S(4)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            DarkControls.Prepare(g);
            DarkControls.PaintParent(g, this);
            int box = Dpi.S(15);
            int top = Math.Max(0, (Height - box) / 2);
            var r = new RectangleF(Dpi.S(1) + .5f, top + .5f, box, box);
            Theme.FillRounded(g, r, Dpi.SF(3f), Checked ? Theme.Accent : Theme.Card);
            Theme.DrawRounded(g, r, Dpi.SF(3f), Checked ? Theme.AccentHover : (_hot ? Theme.AccentHover : Theme.Border), 1f);
            if (Checked)
            {
                using (var pen = new Pen(Color.White, Math.Max(1.6f, Dpi.SF(1.6f))))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    float x = r.X, y = r.Y, w = r.Width, h = r.Height;
                    g.DrawLine(pen, x + w * .24f, y + h * .52f, x + w * .43f, y + h * .71f);
                    g.DrawLine(pen, x + w * .43f, y + h * .71f, x + w * .77f, y + h * .30f);
                }
            }
            TextRenderer.DrawText(g, Text, Font,
                new Rectangle(Dpi.S(22), 0, Math.Max(1, Width - Dpi.S(22)), Height),
                Enabled ? ForeColor : Theme.TextDim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>深色单选框：自绘圆环 + 圆点</summary>
    public class DarkRadioButton : RadioButton
    {
        bool _hot;

        public DarkRadioButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            ForeColor = Theme.TextMain;
            Font = Theme.UiFont("Microsoft YaHei UI", 9F);
            Cursor = Cursors.Hand;
            MouseEnter += delegate { _hot = true; Invalidate(); };
            MouseLeave += delegate { _hot = false; Invalidate(); };
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size t = TextRenderer.MeasureText(Text, Font);
            return new Size(t.Width + Dpi.S(28), Math.Max(Dpi.S(20), t.Height + Dpi.S(4)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            DarkControls.Prepare(g);
            DarkControls.PaintParent(g, this);
            int box = Dpi.S(15);
            int top = Math.Max(0, (Height - box) / 2);
            var r = new RectangleF(Dpi.S(1) + .5f, top + .5f, box, box);
            using (var b = new SolidBrush(Checked ? Theme.Accent : Theme.Card))
                g.FillEllipse(b, r);
            using (var pen = new Pen(Checked ? Theme.AccentHover : (_hot ? Theme.AccentHover : Theme.Border), 1f))
                g.DrawEllipse(pen, r);
            if (Checked)
                using (var b = new SolidBrush(Color.White))
                {
                    float d = r.Width * .38f;
                    g.FillEllipse(b, r.X + (r.Width - d) / 2f, r.Y + (r.Height - d) / 2f, d, d);
                }
            TextRenderer.DrawText(g, Text, Font,
                new Rectangle(Dpi.S(22), 0, Math.Max(1, Width - Dpi.S(22)), Height),
                Enabled ? ForeColor : Theme.TextDim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>深色输入框：无系统边框，自己画 1px 暗色边框（聚焦时高亮）</summary>
    public class DarkTextBox : TextBox
    {
        public bool DrawBorder = true;
        bool _focus;

        public DarkTextBox()
        {
            BorderStyle = BorderStyle.None;
            BackColor = Theme.Card;
            ForeColor = Theme.TextMain;
        }

        protected override void OnEnter(EventArgs e) { base.OnEnter(e); _focus = true; Invalidate(); }
        protected override void OnLeave(EventArgs e) { base.OnLeave(e); _focus = false; Invalidate(); }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F /*WM_PAINT*/ && DrawBorder)
            {
                try
                {
                    using (var g = Graphics.FromHwnd(Handle))
                    using (var pen = new Pen(_focus ? Theme.AccentHover : Theme.Border, 1f))
                        g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                }
                catch { }
            }
        }
    }

    /// <summary>深色下拉框：FlatStyle + 自绘列表项；关闭态用系统绘制但底色/字色已是暗色</summary>
    public class DarkComboBox : ComboBox
    {
        public bool DrawBorder = true;

        public DarkComboBox()
        {
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.Card;
            ForeColor = Theme.TextMain;
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = Dpi.S(22);
            DropDownStyle = ComboBoxStyle.DropDownList;
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            // 系统绘制的下拉箭头按钮是亮色，FlatStyle/BackColor 都管不到它；
            // WM_PAINT 之后用暗色覆盖右侧按钮区，再自己画箭头。
            if (m.Msg == 0x000F /*WM_PAINT*/ && DrawBorder)
            {
                try
                {
                    using (var g = Graphics.FromHwnd(Handle))
                    {
                        int bw = Dpi.S(21);
                        var r = new Rectangle(Width - bw, 1, bw - 2, Math.Max(1, Height - 2));
                        using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, r);
                        using (var pen = new Pen(Theme.Border, 1f))
                        {
                            if (DrawBorder) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
                            g.DrawLine(pen, Width - bw, 1, Width - bw, Height - 2);
                        }
                        float cx = Width - bw / 2f, cy = Height / 2f;
                        float a = Dpi.SF(3.2f);
                        using (var pen = new Pen(Theme.TextDim, Math.Max(1.2f, Dpi.SF(1.2f))))
                        {
                            pen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                            pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                            g.DrawLine(pen, cx - a, cy - a / 2f, cx, cy + a / 2f);
                            g.DrawLine(pen, cx, cy + a / 2f, cx + a, cy - a / 2f);
                        }
                    }
                }
                catch { }
            }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0)
            {
                e.DrawBackground();
                return;
            }
            bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (var b = new SolidBrush(sel ? Theme.Accent : Theme.Card))
                e.Graphics.FillRectangle(b, e.Bounds);
            using (var b = new SolidBrush(sel ? Color.White : Theme.TextMain))
                e.Graphics.DrawString(Items[e.Index].ToString(), e.Font ?? Font, b,
                    new RectangleF(e.Bounds.X + Dpi.S(6), e.Bounds.Y, e.Bounds.Width - Dpi.S(8), e.Bounds.Height),
                    Theme.SfEllipsisCenter);
        }
    }
}

namespace DDTDesktop
{
    /// <summary>
    /// 圆角输入容器：内部放 TextBox / ComboBox，提供 10px 内边距、圆角边框与聚焦高亮。
    /// 原生 TextBox 不能圆角也不能加 padding，只能用一个自绘壳把它包起来。
    /// </summary>
    public class DarkField : Panel
    {
        public Control Inner;
        public Control Accessory;      // 右侧附加控件（如密码眼睛）
        public int Radius = 9;
        public int PadX = 12;
        public int AccessoryW = 36;
        bool _focus;

        public DarkField(Control inner)
        {
            Inner = inner;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Controls.Add(inner);
            inner.BackColor = Theme.Card;
            var tb = inner as DarkTextBox;
            if (tb != null) tb.DrawBorder = false;
            var cb = inner as DarkComboBox;
            if (cb != null) cb.DrawBorder = false;
            inner.Enter += delegate { _focus = true; Invalidate(); };
            inner.Leave += delegate { _focus = false; Invalidate(); };
        }

        public void SetAccessory(Control c, int width)
        {
            Accessory = c;
            if (width > 0) AccessoryW = width;
            Controls.Add(c);
            LayoutInner();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutInner();
        }

        void LayoutInner()
        {
            if (Inner == null) return;
            int h = Inner.Height;
            if (h <= 0 || h > Height - Dpi.S(10)) h = Math.Max(Dpi.S(16), Height - Dpi.S(10));
            int right = Accessory != null ? AccessoryW : PadX;
            Inner.SetBounds(PadX, Math.Max(0, (Height - h) / 2),
                Math.Max(Dpi.S(20), Width - PadX - right), h);
            if (Accessory != null)
                Accessory.SetBounds(Width - AccessoryW, Math.Max(0, (Height - Accessory.Height) / 2),
                    Accessory.Width, Accessory.Height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            DarkControls.Prepare(g);
            DarkControls.PaintParent(g, this);
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillRounded(g, r, Dpi.SF(Radius), Theme.Card);
            Theme.DrawRounded(g, r, Dpi.SF(Radius), _focus ? Theme.AccentHover : Theme.Border, 1f);
        }
    }
}
