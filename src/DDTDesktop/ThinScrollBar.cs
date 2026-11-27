// 极窄滚动条（默认 6px）：只在需要时显示，拇指圆角，支持拖拽与点击轨道。
// 用于备忘录这类自绘面板，替换掉 WinForms 原生的大块滚动条。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class ThinScrollBar : Control
    {
        int _min, _max = 0, _value, _viewport = 1;
        bool _dragging;
        int _dragStartY;
        int _dragStartValue;
        bool _hover;

        public event EventHandler ValueChanged;

        public ThinScrollBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Width = 6;
            BackColor = Theme.Panel;
            Cursor = Cursors.Default;
            Visible = false;
        }

        public int Value { get { return _value; } }

        public void Configure(int min, int max, int viewport, int value)
        {
            _min = min;
            _max = Math.Max(min, max);
            _viewport = Math.Max(1, viewport);
            _value = Math.Max(_min, Math.Min(value, Math.Max(_min, _max - _viewport)));
            Visible = (_max - _min) > _viewport;
            Invalidate();
        }

        int TrackTop { get { return 4; } }
        int TrackHeight { get { return Math.Max(1, Height - 8); } }

        float ThumbPos
        {
            get
            {
                int span = Math.Max(1, _max - _min);
                return (float)(_value - _min) / span * TrackHeight;
            }
        }

        int ThumbHeight
        {
            get
            {
                int span = Math.Max(1, _max - _min);
                int h = (int)((float)_viewport / span * TrackHeight);
                return Math.Max(28, Math.Min(TrackHeight, h));
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 轨道
            var track = new RectangleF(1, TrackTop, Math.Max(2, Width - 2), TrackHeight);
            using (var path = Theme.RoundedRect(track, 3))
            using (var b = new SolidBrush(Color.FromArgb(30, 34, 44)))
                g.FillPath(b, path);

            // 拇指
            float y = TrackTop + ThumbPos;
            int th = ThumbHeight;
            if (y + th > TrackTop + TrackHeight) y = TrackTop + TrackHeight - th;
            var thumb = new RectangleF(0.5f, y, Math.Max(3, Width - 1), th);
            using (var path = Theme.RoundedRect(thumb, 3))
            using (var b = new SolidBrush(_dragging || _hover ? Theme.AccentHover : Color.FromArgb(86, 92, 110)))
                g.FillPath(b, path);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            float thumbTop = TrackTop + ThumbPos;
            if (e.Y >= thumbTop && e.Y <= thumbTop + ThumbHeight)
            {
                _dragging = true;
                _dragStartY = e.Y;
                _dragStartValue = _value;
            }
            else
            {
                // 点击轨道：翻一屏
                int delta = e.Y < thumbTop ? -_viewport : _viewport;
                SetValue(_value + delta);
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            int usable = Math.Max(1, TrackHeight - ThumbHeight);
            int span = Math.Max(1, _max - _min - _viewport);
            int dy = e.Y - _dragStartY;
            int v = _dragStartValue + (int)Math.Round((double)dy / usable * span);
            SetValue(v);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _dragging = false;
            Invalidate();
        }

        void SetValue(int v)
        {
            int max = Math.Max(_min, _max - _viewport);
            v = Math.Max(_min, Math.Min(v, max));
            if (v == _value) return;
            _value = v;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }
}
