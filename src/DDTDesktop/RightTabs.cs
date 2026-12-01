// 右侧工具列的选项卡条：只要开着工具就显示（单个也显示），点击切换，
// 每个 tab 右侧自带 × 关闭（工具面板自己的关闭按钮不再显示）。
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
        int _hotClose = -1;

        static RectangleF TabRect(int i, int n, int w, int h)
        {
            float tabW = w / (float)Math.Max(1, n);
            return new RectangleF(i * tabW + 3, 4, tabW - 6, h - 8);
        }

        static RectangleF CloseRect(RectangleF tab)
        {
            return new RectangleF(tab.Right - 17, tab.Top + (tab.Height - 13) / 2f, 13, 13);
        }

        /// <summary>用户点击切换（参数为新索引）；程序内 SetItems 不会触发</summary>
        public event Action<int> SelectedChanged;
        /// <summary>点了 tab 上的 ×（参数为索引）</summary>
        public event Action<int> CloseRequested;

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
            for (int i = 0; i < _labels.Count; i++)
            {
                var r = TabRect(i, _labels.Count, Width, Height);
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        int HitClose(Point p)
        {
            if (_labels.Count == 0) return -1;
            for (int i = 0; i < _labels.Count; i++)
            {
                var r = TabRect(i, _labels.Count, Width, Height);
                if (CloseRect(r).Contains(p)) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            int c = HitClose(e.Location);
            if (h != _hot || c != _hotClose)
            {
                _hot = h; _hotClose = c;
                Cursor = c >= 0 ? Cursors.Default : Cursors.Hand;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hot != -1 || _hotClose != -1) { _hot = -1; _hotClose = -1; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int c = HitClose(e.Location);
            if (c >= 0)
            {
                if (CloseRequested != null) CloseRequested(c);
                return;
            }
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

            for (int i = 0; i < n; i++)
            {
                var rect = TabRect(i, n, Width, Height);
                bool active = i == _selected;
                Color bg = active ? Theme.Card : (i == _hot ? Theme.CardHover : Theme.Panel);
                if (bg != Theme.Panel) Theme.FillRounded(g, rect, 5, bg);

                // 文字区域避开右侧的 ×
                var textRect = new RectangleF(rect.X + 6, rect.Y, Math.Max(10, rect.Width - 26), rect.Height);
                using (var b = new SolidBrush(active ? Theme.TextMain : Theme.TextDim))
                {
                    var sf = new StringFormat
                    {
                        Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center,
                        Trimming = StringTrimming.EllipsisCharacter,
                        FormatFlags = StringFormatFlags.NoWrap,
                    };
                    g.DrawString(_labels[i], new Font("Segoe UI", 9F, active ? FontStyle.Bold : FontStyle.Regular),
                        b, textRect, sf);
                }

                // × 关闭
                var cr = CloseRect(rect);
                if (i == _hotClose)
                {
                    using (var b = new SolidBrush(Theme.CardHover))
                        Theme.FillRounded(g, cr, 3, Theme.CardHover);
                }
                using (var pen = new Pen(i == _hotClose ? Theme.Err : Theme.TextDim, 1.4f))
                {
                    float pad = 3.5f;
                    g.DrawLine(pen, cr.Left + pad, cr.Top + pad, cr.Right - pad, cr.Bottom - pad);
                    g.DrawLine(pen, cr.Right - pad, cr.Top + pad, cr.Left + pad, cr.Bottom - pad);
                }

                if (active)
                {
                    using (var b = new SolidBrush(Theme.AccentHover))
                        g.FillRectangle(b, rect.X + 10, Height - 3, Math.Max(4, rect.Width - 20), 2);
                }
            }

            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
        }
    }
}
