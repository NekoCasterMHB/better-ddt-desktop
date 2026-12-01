// 房间内「自动准备 / 自动开始」：右下角按钮，5 点取色判三态
//   开始（房主）/ 准备（成员）/ 取消（已准备，绝不能点）
// 坐标与参考色来自用户实测截图（1000×600 与 1600×900 两套），
// 单点容易踩到光效动画，5 点求和判别，容错更好。
using System;
using System.Drawing;

namespace DDTDesktop
{
    public static class RoomAuto
    {
        public enum State { None, Start, Ready }

        struct SizeSet
        {
            public Point[] Pts;
            public Color[] Start, Ready, Cancel;
            public Point Click;
        }

        static Color Rgb(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        static readonly SizeSet Small = new SizeSet
        {
            Pts = new Point[] { new Point(939, 529), new Point(974, 519), new Point(912, 531), new Point(968, 532), new Point(927, 526) },
            Start = new Color[] { Rgb(250, 166, 14), Rgb(247, 249, 254), Rgb(245, 252, 253), Rgb(252, 252, 252), Rgb(251, 255, 246) },
            Ready = new Color[] { Rgb(2, 0, 33), Rgb(29, 40, 1), Rgb(5, 13, 0), Rgb(41, 38, 60), Rgb(6, 4, 0) },
            Cancel = new Color[] { Rgb(255, 255, 245), Rgb(249, 175, 25), Rgb(255, 182, 25), Rgb(255, 192, 25), Rgb(255, 180, 25) },
            Click = new Point(930, 520),
        };

        static readonly SizeSet Big = new SizeSet
        {
            Pts = new Point[] { new Point(1271, 675), new Point(1228, 674), new Point(1212, 681), new Point(1249, 657), new Point(1265, 687) },
            Start = new Color[] { Rgb(253, 253, 253), Rgb(250, 253, 251), Rgb(248, 253, 244), Rgb(253, 120, 14), Rgb(248, 253, 246) },
            Ready = new Color[] { Rgb(1, 0, 6), Rgb(8, 7, 0), Rgb(4, 9, 0), Rgb(234, 240, 255), Rgb(16, 16, 17) },
            Cancel = new Color[] { Rgb(254, 154, 0), Rgb(255, 156, 0), Rgb(255, 157, 0), Rgb(25, 2, 0), Rgb(243, 186, 0) },
            Click = new Point(1236, 672),
        };

        static SizeSet SetFor(int width) { return width >= 1500 ? Big : Small; }

        /// <summary>按画面宽度选表（小窗 1000 / 大窗 1600）</summary>
        public static bool Region(int width, out Point[] pts, out Point click)
        {
            if (width < 900) { pts = null; click = Point.Empty; return false; }
            var set = SetFor(width);
            pts = set.Pts; click = set.Click;
            return true;
        }

        static double Dist(Color a, Color b)
        {
            double dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
            return Math.Sqrt(dr * dr + dg * dg + db * db);
        }

        /// <summary>5 点取色 → 与三种状态参考色求和比对，最优且足够接近才认</summary>
        public static State Classify(Color[] samples, int width, out Point click)
        {
            click = Point.Empty;
            if (samples == null || samples.Length != 5 || width < 900) return State.None;
            var set = SetFor(width);

            double ds = 0, dRe = 0, dCa = 0;
            for (int i = 0; i < 5; i++)
            {
                ds += Dist(samples[i], set.Start[i]);
                dRe += Dist(samples[i], set.Ready[i]);
                dCa += Dist(samples[i], set.Cancel[i]);
            }

            // 实测：正确状态 74~366，错误状态 1000+，阈值取 600 留足余量
            const double MaxScore = 600;
            if (ds <= dRe && ds <= dCa && ds < MaxScore) { click = set.Click; return State.Start; }
            if (dRe < ds && dRe <= dCa && dRe < MaxScore) { click = set.Click; return State.Ready; }
            return State.None;      // 取消或认不出：绝不点击
        }
    }
}
