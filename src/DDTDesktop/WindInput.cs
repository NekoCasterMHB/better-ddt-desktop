// 风力输入区：仿游戏内的风力箭头（单击切换指向）+ 两个大号数字框（十位/个位），
// 点区域自动聚焦第一个框，输入一位自动跳到第二个框，第二位输完触发计算。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class WindInput : Control
    {
        readonly TextBox _int = new TextBox();
        readonly TextBox _dec = new TextBox();
        bool _left;   // 箭头朝左

        public event EventHandler ValueChanged;

        public WindInput()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;

            SetupBox(_int, 0);
            SetupBox(_dec, 1);

            _int.TextChanged += delegate { Raise(); };
            _dec.TextChanged += delegate { Raise(); };

            Controls.Add(_int);
            Controls.Add(_dec);
        }

        void SetupBox(TextBox b, int which)
        {
            b.MaxLength = 1;
            b.TextAlign = HorizontalAlignment.Center;
            b.BorderStyle = BorderStyle.FixedSingle;
            b.Font = new Font("Segoe UI", 14F, FontStyle.Bold);
            b.BackColor = Theme.Panel;
            b.ForeColor = Theme.TextMain;
            b.KeyPress += delegate (object s, KeyPressEventArgs e)
            {
                if (e.KeyChar == (char)8)        // 退格：清空本格
                {
                    e.Handled = true;
                    if (b.Text.Length > 0) { b.Text = ""; Raise(); }
                    return;
                }
                if (!char.IsDigit(e.KeyChar)) { e.Handled = true; return; }

                e.Handled = true;                 // 自己处理：已有数字时直接替换
                b.Text = e.KeyChar.ToString();
                b.SelectAll();

                // 整数位输完自动跳到小数位；小数位输完就停在原地
                if (which == 0) { _dec.Focus(); _dec.SelectAll(); }
                Raise();
            };
            b.Enter += delegate { b.SelectAll(); };   // 进焦点即全选，直接打字就是替换
        }

        /// <summary>当前风力：整数位 + 小数位（比如 2 / 3 → 2.3）</summary>
        public double Wind
        {
            get
            {
                int hi = ParseDigit(_int.Text), lo = ParseDigit(_dec.Text);
                return hi + lo / 10.0;
            }
        }

        /// <summary>箭头是否朝左（朝左按逆风处理）</summary>
        public bool Left { get { return _left; } }

        /// <summary>带符号的风力：朝左为负</summary>
        public double SignedWind { get { return _left ? -Wind : Wind; } }

        static int ParseDigit(string s)
        {
            int v;
            return (!string.IsNullOrEmpty(s) && int.TryParse(s, out v)) ? v : 0;
        }

        /// <summary>自动填值（OCR 用）：left=逆风，wind=0.0~9.9</summary>
        public void SetValue(bool left, double wind)
        {
            _left = left;
            int hi = (int)Math.Floor(wind);
            int lo = (int)Math.Round((wind - hi) * 10);
            if (hi > 9) hi = 9;
            if (lo > 9) lo = 9;
            if (lo < 0) lo = 0;
            _int.Text = hi.ToString();
            _dec.Text = lo.ToString();
            Raise();
        }

        public void Clear()
        {
            _int.Text = "";
            _dec.Text = "";
        }

        public void FocusFirst() { try { _int.Focus(); } catch { } }

        void Raise()
        {
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        Rectangle ArrowRect { get { return new Rectangle(40, 6, 40, 26); } }

        /// <summary>线框箭头（主干 + 箭头两条边，圆头圆角），等价于 Lucide 的 arrow-left/right</summary>
        static void DrawArrow(Graphics g, Rectangle r, bool left)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Color.FromArgb(210, 216, 232), 2f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                float cy = r.Top + r.Height / 2f;
                float x0 = r.Left + 3, x1 = r.Right - 3;
                float head = 6f;

                g.DrawLine(pen, x0, cy, x1, cy);
                if (!left)
                    g.DrawLines(pen, new[]
                    {
                        new PointF(x1 - head, cy - head), new PointF(x1, cy),
                        new PointF(x1 - head, cy + head)
                    });
                else
                    g.DrawLines(pen, new[]
                    {
                        new PointF(x0 + head, cy - head), new PointF(x0, cy),
                        new PointF(x0 + head, cy + head)
                    });
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (ArrowRect.Contains(e.Location))
            {
                _left = !_left;       // 单击切换风向
                Raise();
                return;
            }
            FocusFirst();             // 点这块区域 → 直接开始输入
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int x = 100;
            int y = 5;
            _int.SetBounds(x, y, 38, 28);
            _dec.SetBounds(x + 52, y, 38, 28);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, 0, 0, Width, Height);

            using (var b = new SolidBrush(Theme.TextDim))
                g.DrawString("风力", new Font("Microsoft YaHei UI", 8F), b, 6, 14);

            // 箭头：开源线框图标风格（Lucide arrow-left/right 的几何），单击切换方向
            DrawArrow(g, ArrowRect, _left);

            // 小数点
            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString(".", new Font("Segoe UI", 14F, FontStyle.Bold), b, 139, 3);
        }
    }
}
