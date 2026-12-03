// 打法标签条：一排可点的小标签，选中项高亮（替代原来的大表格）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class StyleTags : Control
    {
        public event EventHandler SelectedChanged;

        readonly List<string> _items = new List<string>();
        int _sel;
        int _hot = -1;
        readonly List<Rectangle> _rects = new List<Rectangle>();

        public string Selected
        {
            get { return _sel >= 0 && _sel < _items.Count ? _items[_sel] : ""; }
        }

        public int SelectedIndex
        {
            get { return _sel; }
        }

        /// <summary>未选中标签的底色（放在卡片里时用 Theme.Panel，放在面板上时用 Theme.Card）</summary>
        public Color ChipBack = Theme.Card;

        public StyleTags()
        {
            BackColor = Theme.Panel;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public void SetItems(string[] items, string selected)
        {
            _items.Clear();
            _items.AddRange(items);
            _sel = 0;
            for (int i = 0; i < _items.Count; i++) if (_items[i] == selected) { _sel = i; break; }
            Invalidate();
        }

        /// <summary>按宽度自动换行，返回所需高度</summary>
        public int Measure(int width)
        {
            LayoutTags(width);
            return _rects.Count == 0 ? 0 : _rects[_rects.Count - 1].Bottom + 1;
        }

        void LayoutTags(int width)
        {
            _rects.Clear();
            var font = Theme.UiFont("Segoe UI", 8.5F);
            int x = 0, y = 0, lineH = 22;
            using (var g = CreateGraphics())
            {
                foreach (var s in _items)
                {
                    int w = (int)g.MeasureString(s, font).Width + 16;
                    if (x + w > width && x > 0) { x = 0; y += lineH + 4; }
                    _rects.Add(new Rectangle(x, y, w, lineH));
                    x += w + 4;
                }
            }
            font.Dispose();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, ClientRectangle);
            LayoutTags(Width);

            using (var font = Theme.UiFont("Segoe UI", 8.5F))
            {
                for (int i = 0; i < _rects.Count && i < _items.Count; i++)
                {
                    var r = _rects[i];
                    bool on = i == _sel;
                    Theme.FillRounded(g, new RectangleF(r.X, r.Y, r.Width, r.Height), 5,
                        on ? Theme.Accent : (i == _hot ? Theme.CardHover : ChipBack));
                    using (var b = new SolidBrush(on ? Color.White : Theme.TextMain))
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                        g.DrawString(_items[i], font, b, r, sf);
                }
            }
        }

        int Hit(Point p)
        {
            for (int i = 0; i < _rects.Count; i++) if (_rects[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = Hit(e.Location);
            if (i != _hot) { _hot = i; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = -1; Invalidate(); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int i = Hit(e.Location);
            if (i < 0 || i == _sel) return;
            _sel = i;
            Invalidate();
            if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
        }
    }
}
