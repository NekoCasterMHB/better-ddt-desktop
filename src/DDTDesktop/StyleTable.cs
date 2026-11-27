// 打法表格：列表头「打法 / 角度 / 力度」，实时按当前屏距、风力、高差算好；
// 最后一行「自定义」可以直接输入角度（>90 视为反向抛）。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class StyleTable : Control
    {
        public string[] Styles = new string[0];
        public double[] Angles = new double[0];
        public double[] Powers = new double[0];
        public string Selected = "";

        public const string CustomName = "自定义";

        readonly TextBox _custom = new TextBox();
        int _hover = -1;

        const int RowH = 18;
        const int HeadH = 20;

        public event EventHandler SelectionChanged;

        public int CustomAngle { get; private set; }   // 0 = 未填

        public StyleTable()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;

            _custom.MaxLength = 3;
            _custom.TextAlign = HorizontalAlignment.Center;
            _custom.BorderStyle = BorderStyle.FixedSingle;
            _custom.Font = new Font("Segoe UI", 8.5F);
            _custom.BackColor = Theme.Card;
            _custom.ForeColor = Theme.TextMain;
            _custom.KeyPress += delegate (object s2, KeyPressEventArgs e)
            {
                if (!char.IsDigit(e.KeyChar) && e.KeyChar != (char)8) e.Handled = true;
            };
            _custom.TextChanged += delegate
            {
                int v;
                CustomAngle = int.TryParse(_custom.Text, out v) ? v : 0;
                if (CustomAngle > 0)
                {
                    Selected = CustomName;
                    if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
                }
                Invalidate();
            };
            Controls.Add(_custom);
        }

        public int PreferHeight { get { return HeadH + RowH * (Math.Max(1, Styles.Length) + 1) + 4; } }

        public void SetData(string[] styles, double[] angles, double[] powers, string selected)
        {
            Styles = styles ?? new string[0];
            Angles = angles ?? new double[0];
            Powers = powers ?? new double[0];
            if (!string.IsNullOrEmpty(selected)) Selected = selected;
            if (string.IsNullOrEmpty(Selected) && Styles.Length > 0) Selected = Styles[0];
            Height = PreferHeight;
            LayoutCustomBox();
            Invalidate();
        }

        void LayoutCustomBox()
        {
            int y = HeadH + Styles.Length * RowH;
            _custom.SetBounds(Width - 156, y + 1, 56, RowH - 2);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutCustomBox();
        }

        int RowAt(int y)
        {
            int i = (y - HeadH) / RowH;
            if (y < HeadH || i < 0 || i > Styles.Length) return -1;
            return i;   // == Styles.Length 表示"自定义"行
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int r = RowAt(e.Y);
            if (r != _hover) { _hover = r; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1; Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int r = RowAt(e.Y);
            if (r < 0) return;
            Selected = (r == Styles.Length) ? CustomName : Styles[r];
            Invalidate();
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, 0, 0, Width, Height);

            using (var b = new SolidBrush(Theme.TextDim))
            using (var f = new Font("Microsoft YaHei UI", 7.5F))
            {
                g.DrawString("打法", f, b, 8, 3);
                var mid = new StringFormat { Alignment = StringAlignment.Center };
                g.DrawString("角度", f, b, new RectangleF(Width - 96, 3, 56, 14), mid);
                var far = new StringFormat { Alignment = StringAlignment.Far };
                g.DrawString("力度", f, b, new RectangleF(0, 3, Width - 8, 14), far);
            }
            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, 0, HeadH - 1, Width, HeadH - 1);

            for (int i = 0; i < Styles.Length; i++)
                DrawRow(g, HeadH + i * RowH, Styles[i], i, Styles[i] == Selected);

            // 自定义行
            int cy = HeadH + Styles.Length * RowH;
            bool csel = Selected == CustomName;
            if (csel)
                using (var b = new SolidBrush(Color.FromArgb(70, Theme.Accent)))
                    g.FillRectangle(b, 2, cy, Width - 4, RowH);
            using (var b = new SolidBrush(csel ? Color.White : Theme.TextMain))
            using (var f = new Font("Microsoft YaHei UI", 8F))
            {
                g.DrawString(CustomName, f, b, 8, cy + 2);
                string ptxt = (Powers.Length > Styles.Length && Powers[Styles.Length] > 0)
                    ? Math.Round(Powers[Styles.Length]).ToString() : "—";
                var far = new StringFormat { Alignment = StringAlignment.Far };
                g.DrawString(ptxt, f, b, new RectangleF(0, cy + 2, Width - 8, RowH), far);
            }
        }

        void DrawRow(Graphics g, int y, string name, int i, bool sel)
        {
            if (sel)
                using (var b = new SolidBrush(Color.FromArgb(70, Theme.Accent)))
                    g.FillRectangle(b, 2, y, Width - 4, RowH);

            Color fg = sel ? Color.White : Theme.TextMain;
            using (var b = new SolidBrush(fg))
            using (var f = new Font("Microsoft YaHei UI", 8F))
            {
                g.DrawString(name, f, b, 8, y + 2);

                string atxt = (i < Angles.Length && Angles[i] != 0) ? Math.Round(Angles[i]) + "°" : "—";
                var mid = new StringFormat { Alignment = StringAlignment.Center };
                g.DrawString(atxt, f, b, new RectangleF(Width - 96, y + 2, 56, RowH), mid);

                string ptxt = (i < Powers.Length && Powers[i] > 0) ? Math.Round(Powers[i]).ToString() : "—";
                var far = new StringFormat { Alignment = StringAlignment.Far };
                g.DrawString(ptxt, f, b, new RectangleF(0, y + 2, Width - 8, RowH), far);
            }
        }
    }
}
