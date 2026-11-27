// 右侧工具列的选项卡条：同时打开多个工具时出现，点击切换当前显示的工具
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class RightTabs : Control
    {
        readonly List<string> _labels = new List<string>();
        int _selected;
        int _hot = -1;

        /// <summary>用户点击切换（参数为新索引）；程序内 SetItems 不会触发</summary>
        public event Action<int> SelectedChanged;

        public int Selected { get { return _selected; } }

        public RightTabs()
        {
            Height = 32;
            BackColor = Theme.Panel;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public void SetItems(List<string> labels, int selected)
        {
            _labels.Clear();
            if (labels != null) _labels.AddRange(labels);
            _selected = selected;
            if (_selected < 0 || _selected >= _labels.Count) _selected = 0;
            Invalidate();
        }

        int HitTest(Point p)
        {
            if (_labels.Count == 0) return -1;
            int i = p.X * _labels.Count / Math.Max(1, Width);
            return (i < 0 || i >= _labels.Count) ? -1 : i;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            if (h != _hot) { _hot = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hot != -1) { _hot = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int i = HitTest(e.Location);
            if (i < 0 || i == _selected) return;
            _selected = i;
            Invalidate();
            if (SelectedChanged != null) SelectedChanged(i);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Panel))
                g.FillRectangle(b, ClientRectangle);

            int n = _labels.Count;
            if (n == 0)
            {
                using (var pen = new Pen(Theme.Border))
                    g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
                return;
            }

            float tabW = Width / (float)n;
            for (int i = 0; i < n; i++)
            {
                var rect = new RectangleF(i * tabW + 3, 4, tabW - 6, Height - 8);
                bool active = i == _selected;
                Color bg = active ? Theme.Card : (i == _hot ? Theme.CardHover : Theme.Panel);
                if (bg != Theme.Panel) Theme.FillRounded(g, rect, 5, bg);

                using (var b = new SolidBrush(active ? Theme.TextMain : Theme.TextDim))
                {
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(_labels[i], new Font("Segoe UI", 9F, active ? FontStyle.Bold : FontStyle.Regular),
                        b, rect, sf);
                }
                if (active)
                {
                    using (var b = new SolidBrush(Theme.AccentHover))
                        g.FillRectangle(b, rect.X + 10, Height - 3, rect.Width - 20, 2);
                }
            }

            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }
    }
}
