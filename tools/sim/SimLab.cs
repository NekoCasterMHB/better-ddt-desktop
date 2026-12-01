// 弹道模拟器（可视化）：源码结构（BombObject + EulerVector）+ 《弹经》标定的常数
//   c = 0.0915 距/秒/力度、g = 1.44 距/秒²、k = 0.096、风加速度 = 0.04×风力 距/秒²
// 输入屏距/高差/风/角度/力度，直接画出弹道、落点和各打法的模拟偏差。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class SimLab : Form
    {
        readonly TextBox _dist = new TextBox { Text = "15" };
        readonly TextBox _height = new TextBox { Text = "0" };
        readonly TextBox _angle = new TextBox { Text = "65" };
        readonly TextBox _power = new TextBox { Text = "72" };
        readonly TextBox _wind = new TextBox { Text = "0" };
        readonly ComboBox _style = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly Panel _canvas = new Panel { BackColor = Color.FromArgb(24, 26, 33) };
        readonly Label _info = new Label { ForeColor = Color.FromArgb(210, 214, 224), AutoSize = false };
        readonly TextBox _report = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(28, 30, 38), ForeColor = Color.FromArgb(205, 210, 220), BorderStyle = BorderStyle.None };

        public SimLab()
        {
            Text = "弹道模拟器 · 源码结构 + 《弹经》标定";
            ClientSize = new Size(1040, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(32, 34, 42);
            Font = new Font("Microsoft YaHei UI", 9F);

            var head = new Label
            {
                Text = "弹道：v0 = 0.0915×力度（距/秒）、g = 1.44、k = 0.096、风加速度 = 0.04×风力（距/秒²）     1 距 = 一屏宽/10，1 屏幕高差 = 5 距",
                ForeColor = Color.FromArgb(150, 156, 170),
                Bounds = new Rectangle(14, 6, 1010, 20),
            };
            Controls.Add(head);

            int y = 32;
            AddLabel("屏距", 14, y); AddBox(_dist, 58, y);
            AddLabel("高差(正=高)", 142, y); AddBox(_height, 236, y);
            AddLabel("角度", 324, y); AddBox(_angle, 364, y);
            AddLabel("力度", 434, y); AddBox(_power, 474, y);
            AddLabel("风力(正=顺)", 544, y); AddBox(_wind, 636, y);
            AddButton("按打法填入", 720, y - 1, 92, delegate { FillFromStyle(); });
            _style.Bounds = new Rectangle(820, y - 1, 96, 24);
            Controls.Add(_style);
            AddButton("重绘", 924, y - 1, 48, delegate { Redraw(); });
            y += 34;

            _canvas.Bounds = new Rectangle(14, y, 640, 560);
            _canvas.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;
            _canvas.Paint += CanvasPaint;
            Controls.Add(_canvas);

            _info.Bounds = new Rectangle(664, y, 362, 66);
            _info.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_info);

            _report.Bounds = new Rectangle(664, y + 72, 362, 488);
            _report.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Right;
            Controls.Add(_report);

            foreach (var t in new[] { _dist, _height, _angle, _power, _wind })
                t.TextChanged += delegate { Redraw(); };

            var styles = DdtFormula.Styles;
            _style.Items.AddRange(styles);
            _style.SelectedIndex = Array.IndexOf(styles, "65度");
            if (_style.SelectedIndex < 0) _style.SelectedIndex = 0;
            _style.SelectedIndexChanged += delegate { FillFromStyle(); };

            FillFromStyle();
        }

        void AddLabel(string text, int x, int y)
        {
            Controls.Add(new Label { Text = text, ForeColor = Color.FromArgb(180, 186, 198), Bounds = new Rectangle(x, y + 3, 80, 20), AutoSize = true });
        }
        void AddBox(TextBox b, int x, int y)
        {
            b.Bounds = new Rectangle(x, y, 74, 24);
            b.BackColor = Color.FromArgb(44, 47, 58);
            b.ForeColor = Color.White;
            b.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(b);
        }
        void AddButton(string text, int x, int y, int w, EventHandler onClick)
        {
            var btn = new Button
            {
                Text = text,
                Bounds = new Rectangle(x, y, w, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(58, 92, 168),
                ForeColor = Color.White,
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += onClick;
            Controls.Add(btn);
        }

        double D(TextBox b, double def)
        {
            double v;
            return double.TryParse(b.Text.Trim(), out v) ? v : def;
        }

        void FillFromStyle()
        {
            string style = _style.SelectedItem as string;
            if (string.IsNullOrEmpty(style)) return;
            double dist = D(_dist, 10), h = D(_height, 0), wind = D(_wind, 0);
            var r = DdtFormula.Suggest(style, dist, wind, h, 100);
            _angle.Text = ((int)Math.Round(r.Angle)).ToString();
            _power.Text = r.Power.ToString("0.0");
            Redraw();
        }

        void Redraw()
        {
            double dist = Math.Max(0.5, D(_dist, 10));
            double h = D(_height, 0);
            double ang = Math.Max(1, Math.Min(89, D(_angle, 65)));
            double p = Math.Max(1, Math.Min(100, D(_power, 60)));
            double wind = Math.Max(-10, Math.Min(10, D(_wind, 0)));

            var pts = DdtTrajectory.Trace(p, ang, 100, Math.Min(-2, h - 3), wind);

            double land = DdtTrajectory.RangeAt(p, ang, h, 100, wind);
            double yAt = DdtTrajectory.HeightAt(p, ang, dist * 100.0, 100, wind);
            double need = DdtTrajectory.RequiredPower(dist, h, ang, 100, wind);

            _info.Text = string.Format(
                "角度 {0:0}°  力度 {1:0.0}  风 {7:+0.0;-0.0;0.0}\r\n落点 {2} 距（目标 {3:0.0} 距，偏差 {4}）\r\n" +
                "目标 x 处高度 {5} 距；该角度命中需 {6} 力",
                ang, p,
                double.IsNaN(land) ? "—" : land.ToString("0.00"), dist,
                double.IsNaN(land) ? "—" : (land - dist).ToString("+0.00;-0.00"),
                double.IsNaN(yAt) ? "—" : (yAt / 100.0).ToString("+0.00;-0.00"),
                double.IsNaN(need) ? "超 100" : need.ToString("0.0"), wind);

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("各打法（当前屏距/高差/风力）模拟校验：");
            sb.AppendLine(Pad("打法", 6) + Pad("角度", 6) + Pad("力度", 7) + "落点偏差");
            foreach (var style in DdtFormula.Styles)
            {
                if (style == "反高抛") continue;   // 背对目标打的，正向模拟不适用
                bool reach = DdtFormula.CanReach(style, dist, h, 100);
                var r = DdtFormula.Suggest(style, dist, wind, h, 100);
                reach = reach && !r.Unreachable && !double.IsNaN(r.Power);
                string err;
                if (!reach) err = "打不到";
                else
                {
                    double l = h <= 0.01 ? DdtTrajectory.RangeAt(r.Power, r.Angle, h, 100, wind) : double.NaN;
                    double e = h <= 0.01
                        ? (double.IsNaN(l) ? double.NaN : l - dist)
                        : (DdtTrajectory.HeightAt(r.Power, r.Angle, dist * 100.0, 100, wind) / 100.0 - h);
                    err = double.IsNaN(e) ? "—" : e.ToString("+0.00;-0.00");
                }
                sb.AppendLine(Pad(style, 6) + Pad(((int)Math.Round(r.Angle)) + "°", 6) + Pad(r.Power.ToString("0.0"), 7) + err);
            }
            _report.Text = sb.ToString();

            DrawState = new object[] { pts, dist, h, ang, p, land, wind };
            _canvas.Invalidate();
        }

        static string Pad(string s, int w)
        {
            if (s == null) s = "";
            int len = 0;
            foreach (char ch in s) len += ch > 255 ? 2 : 1;
            while (len < w) { s += " "; len++; }
            return s;
        }

        object[] DrawState;

        void CanvasPaint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (DrawState == null) return;
            var pts = (List<PointF>)DrawState[0];
            double dist = (double)DrawState[1], h = (double)DrawState[2];
            double ang = (double)DrawState[3], p = (double)DrawState[4];
            double land = (double)DrawState[5];
            double wind = (double)DrawState[6];

            double maxX = Math.Max(dist + 3, (double.IsNaN(land) ? dist : land) + 3);
            maxX = Math.Max(maxX, 6);
            double minY = Math.Min(-2, h - 2), maxY = Math.Max(h + 3, 4);
            for (int i = 0; i < pts.Count; i++) { if (pts[i].Y > maxY) maxY = pts[i].Y + 1; }

            double sx = _canvas.Width / (maxX + 1);
            double sy = _canvas.Height / (maxY - minY + 1);
            double s = Math.Min(sx, sy);
            Func<double, float> X = v => (float)(20 + v * s);
            Func<double, float> Y = v => (float)(_canvas.Height - 20 - (v - minY) * s);

            using (var pen = new Pen(Color.FromArgb(44, 48, 58)))
            using (var penB = new Pen(Color.FromArgb(90, 96, 110)))
            {
                for (int i = 0; i <= (int)maxX + 1; i++)
                    g.DrawLine(i % 10 == 0 ? penB : pen, X(i), Y(minY), X(i), Y(maxY));
                for (int i = (int)Math.Floor(minY); i <= (int)maxY; i++)
                    g.DrawLine(i == 0 ? penB : pen, X(0), Y(i), X(maxX + 1), Y(i));
            }

            using (var pen = new Pen(Color.FromArgb(120, 130, 150), 2f))
                g.DrawLine(pen, X(0), Y(0), X(maxX + 1), Y(0));

            using (var pen = new Pen(Color.FromArgb(255, 120, 120), 2f))
            {
                g.DrawLine(pen, X(dist) - 8, Y(h), X(dist) + 8, Y(h));
                g.DrawLine(pen, X(dist), Y(h) - 8, X(dist), Y(h) + 8);
                g.DrawEllipse(pen, X(dist) - 12, Y(h) - 12, 24, 24);
            }

            if (pts.Count > 1)
            {
                var path = new GraphicsPath();
                var arr = new PointF[pts.Count];
                for (int i = 0; i < pts.Count; i++) arr[i] = new PointF(X(pts[i].X), Y(pts[i].Y));
                path.AddLines(arr);
                using (var pen = new Pen(Color.FromArgb(120, 200, 255), 2.2f))
                    g.DrawPath(pen, path);
            }

            if (!double.IsNaN(land))
            {
                using (var b = new SolidBrush(Color.FromArgb(255, 210, 120)))
                    g.FillEllipse(b, X(land) - 4, Y(h) - 4, 8, 8);
            }

            using (var b = new SolidBrush(Color.FromArgb(170, 176, 190)))
            {
                g.DrawString("屏距 " + dist.ToString("0.0") + "  高差 " + h.ToString("+0.0;-0.0;0.0")
                    + "  风 " + wind.ToString("+0.0;-0.0;0.0")
                    + "   " + ang.ToString("0") + "° / " + p.ToString("0.0") + "力",
                    new Font("Microsoft YaHei UI", 9F), b, 16, 8);
            }
        }

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SimLab());
        }
    }
}
