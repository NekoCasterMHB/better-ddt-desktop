// 与应用整体风格一致的下拉选择框：圆角深色框 + 右侧箭头，
// 点击弹出与工具箱菜单同款（Theme.Panel 底、TextMain 字）的下拉菜单。
// WinForms 原生 ComboBox 的按钮部分由系统绘制，无法做成暗色，所以自绘。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class SelectBox : Control
    {
        public string[] Items = new string[0];
        public event EventHandler Changed;

        // 嵌进圆角输入框（DarkField）时可关掉自身的底/边框，只画文字和箭头
        public bool DrawFrame = true;
        public int Radius = 5;
        public int PadX = 9;
        public Font TextFont;

        int _sel;
        bool _hot;

        public int SelectedIndex
        {
            get { return _sel; }
            set
            {
                if (value < 0) value = 0;
                if (Items.Length > 0 && value >= Items.Length) value = Items.Length - 1;
                if (_sel == value) return;
                _sel = value;
                Invalidate();
            }
        }

        /// <summary>程序内设置（不触发 Changed）</summary>
        public void SetSelected(int idx)
        {
            if (idx < 0) idx = 0;
            if (Items.Length > 0 && idx >= Items.Length) idx = Items.Length - 1;
            _sel = idx;
            Invalidate();
        }

        public SelectBox()
        {
            Height = 24;
            BackColor = Theme.Panel;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (DrawFrame)
            {
                using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, ClientRectangle);

                var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
                Theme.FillRounded(g, r, Dpi.SF(Radius), _hot ? Theme.CardHover : Theme.Card);
                Theme.DrawRounded(g, r, Dpi.SF(Radius), Theme.Border, 1f);
            }

            if (Items.Length > 0)
            {
                using (var b = new SolidBrush(Theme.TextMain))
                    g.DrawString(Items[Math.Max(0, Math.Min(Items.Length - 1, _sel))],
                        TextFont ?? Theme.GetFont("Segoe UI", 8.5F), b,
                        new RectangleF(PadX, 0, Width - PadX - 24, Height), Theme.SfEllipsisCenter);
            }
            // 右侧箭头
            using (var pen = new Pen(Theme.TextDim, 1.4f))
            {
                float x = Width - 14, y = Height / 2f - 2;
                g.DrawLine(pen, x - 4, y, x, y + 4);
                g.DrawLine(pen, x, y + 4, x + 4, y);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = false; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || Items.Length == 0) return;

            var menu = new ContextMenuStrip { ShowImageMargin = false, BackColor = Theme.Panel };
            menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColorTable()); // 与其它菜单统一暗色
            for (int i = 0; i < Items.Length; i++)
            {
                int idx = i;
                var it = new ToolStripMenuItem((i == _sel ? "✓ " : "   ") + Items[i])
                {
                    ForeColor = Theme.TextMain,
                    BackColor = Theme.Panel,
                };
                it.Click += delegate
                {
                    bool changed = _sel != idx;
                    _sel = idx;
                    Invalidate();
                    if (changed && Changed != null) Changed(this, EventArgs.Empty);
                };
                menu.Items.Add(it);
            }
            menu.Show(this, new Point(0, Height + 2));
        }
    }
}
