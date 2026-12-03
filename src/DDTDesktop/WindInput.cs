// 风向控件：只保留仿游戏内的风力箭头（箭头指向 = 风吹向哪边，和游戏一致），
// 单击切换指向。顺风/逆风不在这里判断 —— 它取决于"我→目标"的方向：
//   箭头和目标同侧 = 顺风；相反 = 逆风。由 CalcPanel 计算后 SetDownwind 喂进来。
// 数值不再手输 —— 下方表格按 0~5.0 每 0.1 一档列出角度/力度。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class WindInput : Control
    {
        bool _left;   // 箭头朝左（逆风）

        public event EventHandler ValueChanged;

        public bool Left { get { return _left; } }      // 箭头朝左

        bool? _downwind;   // true=顺风 / false=逆风 / null=还没选发射位和目标

        /// <summary>由 CalcPanel 按「我→目标」方向判定后设置</summary>
        public void SetDownwind(bool? downwind)
        {
            if (_downwind == downwind) return;
            _downwind = downwind;
            Invalidate();
        }

        public WindInput()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            Cursor = Cursors.Hand;
        }

        /// <summary>由风力识别调用：只采纳方向（数值由表格给出）</summary>
        public void SetValue(bool left, double wind)
        {
            if (_left == left) return;
            _left = left;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        public void Clear()
        {
            if (!_left) return;
            _left = false;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        public void FocusFirst() { }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            _left = !_left;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, ClientRectangle);

            // 标签
            using (var b = new SolidBrush(Theme.TextDim))
                g.DrawString("风向", Theme.UiFont("Segoe UI", 8.5F), b, 2, Height / 2f - 8);

            // 箭头（外框 + 三角形）
            float cx = Width / 2f + 10, cy = Height / 2f;
            const float len = 26f;
            using (var pen = new Pen(Theme.TextMain, 2f))
            {
                float dir = _left ? -1 : 1;
                g.DrawLine(pen, cx - len * dir / 2, cy, cx + len * dir / 2, cy);
                var pts = new[]
                {
                    new PointF(cx + len * dir / 2, cy),
                    new PointF(cx + len * dir / 2 - 8 * dir, cy - 6),
                    new PointF(cx + len * dir / 2 - 8 * dir, cy + 6),
                };
                using (var b = new SolidBrush(Theme.TextMain)) g.FillPolygon(b, pts);
            }

            // 顺/逆风：只对"我→目标"而言（箭头方向本身和游戏一致）
            string rel = _downwind == true ? "顺风" : _downwind == false ? "逆风" : "—";
            Color relColor = _downwind == true ? Theme.AccentHover
                           : _downwind == false ? Theme.TextDim : Theme.TextDim;
            using (var b = new SolidBrush(relColor))
                g.DrawString(rel, Theme.UiFont("Microsoft YaHei UI", 9F, FontStyle.Bold), b,
                    new RectangleF(Width - 62, Height / 2f - 10, 56, 20));
        }
    }
}
