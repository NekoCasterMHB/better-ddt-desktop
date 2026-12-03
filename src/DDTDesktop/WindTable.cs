// 「风力 角度 力度」表：按选中的打法 + 当前屏距/高差，列出 0~5.0 每 0.1 一档的建议
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class WindTable : Control
    {
        public class Row
        {
            public double Wind;
            public double Angle;
            public double Power;
            public bool Reachable = true;
        }

        static readonly List<Row> Empty = new List<Row>();
        List<Row> _rows = Empty;

        /// <summary>点了某一行（参数 = 行索引），屏距页用它做“点行代打”</summary>
        public event EventHandler<int> RowClicked;
        int _hot = -1;

        const int RowH = 18;
        const int HeadH = 20;

        public WindTable()
        {
            BackColor = Theme.Panel;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>两列并排，行数减半</summary>
        int RowsPerCol { get { return (Math.Max(1, _rows.Count) + 1) / 2; } }

        public int PreferHeight { get { return HeadH + RowsPerCol * RowH + 2; } }

        public void SetRows(List<Row> rows)
        {
            _rows = rows ?? Empty;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, ClientRectangle);
            using (var font = Theme.UiFont("Segoe UI", 8.5F))
            using (var fontB = Theme.UiFont("Segoe UI", 8.5F, FontStyle.Bold))
            {
                int halfW = (Width - 12) / 2;
                int bx0 = 4, bx1 = 4 + halfW + 8;      // 两列的起点
                int[] cols = { bx0, bx1 };

                // 表头（两列各一组）
                using (var b = new SolidBrush(Theme.TextDim))
                {
                    foreach (int x in cols)
                    {
                        g.DrawString("风力", fontB, b, x + 4, 2);
                        g.DrawString("角度", fontB, b, x + halfW / 2 - 10, 2);
                        g.DrawString("力度", fontB, b, x + halfW - 40, 2);
                    }
                }
                using (var pen = new Pen(Theme.Border))
                    g.DrawLine(pen, 6, HeadH - 2, Width - 6, HeadH - 2);

                int per = RowsPerCol;
                for (int i = 0; i < _rows.Count; i++)
                {
                    var r = _rows[i];
                    int col = i / per;
                    if (col > 1) break;
                    int row = i % per;
                    int x = cols[col];
                    int y = HeadH + row * RowH;
                    if (i == _hot)
                    {
                        using (var b = new SolidBrush(Theme.CardHover))
                            g.FillRectangle(b, x, y, halfW, RowH);
                    }
                    else if (i % 2 == 1)
                    {
                        using (var b = new SolidBrush(Theme.Card))
                            g.FillRectangle(b, x, y, halfW, RowH);
                    }
                    using (var b = new SolidBrush(Theme.TextMain))
                    {
                        g.DrawString(r.Wind.ToString("0.0"), font, b, x + 4, y + 1);
                        g.DrawString(r.Reachable ? ((int)Math.Round(r.Angle)) + "°" : "—", font, b, x + halfW / 2 - 10, y + 1);
                        // 力度保留 1 位：整数角度下风力差异主要靠力度体现，取整会看不出变化
                        g.DrawString(r.Reachable ? r.Power.ToString("0.0") : "—", font, b, x + halfW - 40, y + 1);
                    }
                }
            }
        }

        /// <summary>鼠标位置 → 行索引（两列并排），找不到返回 -1</summary>
        int Hit(Point pt)
        {
            if (pt.Y < HeadH) return -1;
            int halfW = (Width - 12) / 2;
            int col = pt.X >= 4 + halfW + 8 ? 1 : 0;
            int row = (pt.Y - HeadH) / RowH;
            int per = RowsPerCol;
            if (row < 0 || row >= per) return -1;
            int idx = col * per + row;
            return idx >= 0 && idx < _rows.Count ? idx : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = Hit(e.Location);
            if (i != _hot) { _hot = i; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hot != -1) { _hot = -1; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            int i = Hit(e.Location);
            if (i < 0) return;
            if (RowClicked != null) RowClicked(this, i);
        }
    }
}
