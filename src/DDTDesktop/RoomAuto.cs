// 房间内「自动准备 / 自动开始」：右下角按钮，多点取色判三态
//   开始（房主）/ 准备（成员）/ 取消（已准备，绝不能点）
//
// 取色点与参考色来自实测中位数帧（med_small.npy / med_big.npy，三态各一张中位数图）：
//   - 前 5 个点是原来手标的（同状态最稳的位置）
//   - 之后 10 个点按「三态之间色差最大」自动挑的，用来避免在其它场景（战斗/结算/弹窗）误判；
//   - 判据：15 点求和距离最小、且必须明显优于次优（best * 1.5 < second），
//     否则一律当作"认不出"（不点）。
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
            Pts = new Point[]
            {
                new Point(939, 529), new Point(974, 519), new Point(912, 531), new Point(968, 532), new Point(927, 526),
                new Point(960, 504), new Point(900, 536), new Point(944, 536), new Point(976, 528), new Point(904, 512),
                new Point(924, 544), new Point(980, 504), new Point(928, 512), new Point(984, 512), new Point(960, 512),
            },
            Start = new Color[]
            {
                Rgb(250, 166, 14), Rgb(247, 249, 254), Rgb(245, 252, 253), Rgb(252, 252, 252), Rgb(251, 255, 246),
                Rgb(24, 5, 13), Rgb(147, 158, 178), Rgb(252, 240, 255), Rgb(189, 124, 53), Rgb(221, 247, 230),
                Rgb(183, 137, 75), Rgb(146, 80, 19), Rgb(44, 19, 5), Rgb(171, 106, 39), Rgb(146, 62, 0),
            },
            Ready = new Color[]
            {
                Rgb(2, 0, 33), Rgb(29, 40, 1), Rgb(5, 13, 0), Rgb(41, 38, 60), Rgb(6, 4, 0),
                Rgb(138, 130, 122), Rgb(4, 12, 0), Rgb(221, 249, 98), Rgb(59, 47, 33), Rgb(128, 160, 34),
                Rgb(65, 60, 54), Rgb(141, 141, 141), Rgb(124, 171, 0), Rgb(177, 177, 180), Rgb(136, 171, 72),
            },
            Cancel = new Color[]
            {
                Rgb(255, 255, 245), Rgb(249, 175, 25), Rgb(255, 182, 25), Rgb(255, 192, 25), Rgb(255, 180, 25),
                Rgb(255, 255, 255), Rgb(236, 174, 36), Rgb(73, 57, 25), Rgb(255, 255, 255), Rgb(42, 53, 76),
                Rgb(224, 224, 224), Rgb(255, 255, 255), Rgb(255, 147, 25), Rgb(255, 255, 255), Rgb(255, 141, 25),
            },
            Click = new Point(930, 520),
        };

        static readonly SizeSet Big = new SizeSet
        {
            Pts = new Point[]
            {
                new Point(1271, 675), new Point(1228, 674), new Point(1212, 681), new Point(1249, 657), new Point(1265, 687),
                new Point(1216, 691), new Point(1276, 661), new Point(1252, 666), new Point(1228, 691), new Point(1204, 661),
                new Point(1222, 656), new Point(1192, 686), new Point(1192, 676), new Point(1216, 671), new Point(1252, 686),
            },
            Start = new Color[]
            {
                Rgb(253, 253, 253), Rgb(250, 253, 251), Rgb(248, 253, 244), Rgb(253, 120, 14), Rgb(248, 253, 246),
                Rgb(183, 139, 68), Rgb(202, 204, 194), Rgb(142, 67, 1), Rgb(137, 76, 5), Rgb(225, 248, 219),
                Rgb(238, 127, 0), Rgb(88, 90, 74), Rgb(163, 149, 156), Rgb(18, 12, 0), Rgb(150, 152, 170),
            },
            Ready = new Color[]
            {
                Rgb(1, 0, 6), Rgb(8, 7, 0), Rgb(4, 9, 0), Rgb(234, 240, 255), Rgb(16, 16, 17),
                Rgb(253, 254, 253), Rgb(33, 33, 33), Rgb(174, 212, 83), Rgb(248, 246, 243), Rgb(181, 209, 89),
                Rgb(11, 2, 0), Rgb(9, 9, 9), Rgb(245, 245, 245), Rgb(177, 222, 26), Rgb(209, 240, 69),
            },
            Cancel = new Color[]
            {
                Rgb(254, 154, 0), Rgb(255, 156, 0), Rgb(255, 157, 0), Rgb(25, 2, 0), Rgb(243, 186, 0),
                Rgb(2, 4, 11), Rgb(227, 122, 0), Rgb(6, 0, 0), Rgb(7, 1, 6), Rgb(57, 63, 82),
                Rgb(126, 76, 49), Rgb(217, 217, 217), Rgb(86, 84, 82), Rgb(255, 137, 0), Rgb(179, 149, 0),
            },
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

        /// <summary>
        /// 多点取色 → 与三种状态参考色求和比对：
        /// 最优必须足够接近（平均每点 &lt; 120）且明显优于次优（1.5 倍），否则当作认不出、绝不点击。
        /// </summary>
        public static State Classify(Color[] samples, int width, out Point click)
        {
            click = Point.Empty;
            if (samples == null || samples.Length < 5 || width < 900) return State.None;
            var set = SetFor(width);
            if (samples.Length != set.Pts.Length) return State.None;

            double ds = 0, dRe = 0, dCa = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                ds += Dist(samples[i], set.Start[i]);
                dRe += Dist(samples[i], set.Ready[i]);
                dCa += Dist(samples[i], set.Cancel[i]);
            }

            double best, second;
            State bestState;
            if (ds <= dRe && ds <= dCa) { best = ds; second = Math.Min(dRe, dCa); bestState = State.Start; }
            else if (dRe <= dCa) { best = dRe; second = Math.Min(ds, dCa); bestState = State.Ready; }
            else { best = dCa; second = Math.Min(ds, dRe); bestState = State.None; }

            // 平均每点 120 以内才算"像"；且要和次优拉开 1.5 倍，避免过渡帧/别的场景蒙对
            const double PerPoint = 120;
            if (best >= PerPoint * samples.Length) return State.None;
            if (best * 1.5 >= second) return State.None;
            if (bestState == State.None) return State.None;   // 取消态：只用于判断，不点击

            click = set.Click;
            return bestState;
        }
    }
}
