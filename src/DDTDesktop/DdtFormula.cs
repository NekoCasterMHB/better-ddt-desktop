// 弹弹堂常见打法公式（20/30/50/65 度查表、高抛/半抛/小抛/反高抛角度法）
// 约定：
//   屏距 dist  = 1 屏 = 10 距（取自小地图白色方框）
//   风力 wind  = 正数顺风、负数逆风
//   高差 height = 正数表示目标比自己高（低打高），单位"距"
using System;

namespace DDTDesktop
{
    public class ShotAdvice
    {
        public double Angle;
        public double Power;
        public string Note = "";
        public double EffectiveDistance;
    }

    public static class DdtFormula
    {
        // ===== 高差系数（各打法不同，便于以后按实战校准）=====
        // 角度法（高抛/小抛/反高抛）：高超差 1 距 → 角度 −1°、力度 −2
        //    依据：4399 高差课程 "15P 顺风1.0 77°/95力 → 高差1距 76°/93力"
        const double AngleStyleAnglePerUnit = 1.0;
        const double AngleStylePowerPerUnit = 2.0;
        // 半抛：角度灵敏度是 2°/距，高差同样按屏距 1:1 折算 → 实际是 2°/距
        //    依据：4399 "半抛 90−(距离×2)±风×2"；高差按距离折算
        // 查表类（20/30/50/65度）：高差折算成屏距（1:1）后查力度表
        //    依据：4399 高差课程 "算上高差多了一距" → 等效距离 +1

        public static readonly string[] Styles =
        {
            "10度", "20度", "30度", "40度", "50度", "55度", "60度", "65度", "70度", "75度", "高抛", "半抛", "小抛", "4倍抛", "反高抛"
        };

        // 各角度打法的力度表（1~20 距）
        //   T30/T65 采用社区通行表（Mikasa1997/ddtCalculator 等多个来源一致）
        // 以下表均为《弹经》实测值（各章 p21-p63），索引 0 = 1 距
        static readonly double[] T10 = { 17, 28, 36, 43, 50, 55, 60, 65, 69.5, 74, 78, 82, 85.5, 89, 92.5, 95.5, 99 };
        static readonly double[] T20 = { 10, 19, 25, 30, 36, 40, 44, 48, 51, 54, 57, 60, 63, 66, 69, 72, 74, 76, 78, 80 };
        static readonly double[] T30 = { 13, 20, 25, 29.5, 33.5, 37, 40.2, 43.3, 46.5, 49, 52, 54.5, 57, 59.5, 61.5, 64, 66, 68.2, 70.5, 72.5, 74.5, 76.5, 78.5, 80.5, 82.5, 84, 86, 88, 89.5, 91.5 };
        static readonly double[] T40 = { 12, 18, 24, 28, 32, 35.5, 38.5, 41.5, 44, 47, 50, 52, 54.5, 57, 59, 61.5, 63.5, 65.8, 68, 70, 72, 74, 76, 78, 79.5, 81.5, 83.5, 85, 87, 88.5 };
        static readonly double[] T50 = { 13, 19, 24, 28.5, 32.5, 36, 39.5, 42.5, 45.5, 48, 51, 53.5, 56, 58.5, 61, 63.5, 66, 68, 70, 72, 74, 76, 78, 80, 82, 84, 86, 88, 90, 92 };
        static readonly double[] T60 = { 14, 21, 26, 31, 35.5, 39, 42.8, 46.2, 49.5, 52.5, 55.5, 58.5, 61.5, 64, 67, 69.5, 72.2, 74.8, 77.5, 80, 82.5, 85, 87, 89.5, 92, 94, 96, 98.5 };
        static readonly double[] T75 = { 19, 29, 36.5, 43, 49, 54.5, 60.2, 65, 70, 75, 79.5, 84, 88.5, 92.5, 96.7 };
        static readonly double[] T70 = { 17, 25, 31.5, 37, 42, 47, 51.5, 55.8, 60, 64, 67.5, 71, 74.5, 78, 81.5, 85, 88.5, 92, 95, 98.5 };
        /// <summary>55 度 = 50 度 × 1.04（书 p55 原话）</summary>
        static double Table55(double dist) { return Table(T50, dist) * 1.04; }

        // 《弹经》p21 实测表（1~25 距）。书中 4 距写 43.5，与 3 距 28 / 5 距 38 矛盾，按插值取 33
        static readonly double[] T65 = { 15, 22, 28, 33, 38, 42, 46.5, 50, 53.5, 57, 60.5, 63.5, 66.5, 69.5, 72.5, 75.5, 78.5, 81.5, 84.5, 87, 89.5, 92.5, 95, 97.5, 100 };

        // 《弹经》p84 2倍抛（半抛）力度表（0.5 距一档，1~10 距）
        static readonly double[] T2X = { 61, 61, 61, 61, 61, 61.5, 61.5, 61.5, 62, 62, 62, 62.3, 62.3, 62.8, 63, 63, 63, 63.5, 64, 64 };

        // 《弹经》p93 4倍抛力度表（1~5 距，0.5 距一档）
        static readonly double[] T4X = { 41, 41, 41, 41, 41.5, 41.5, 42, 42, 42.3 };

        /// <summary>按 0.5 距一档的表插值（dt=0.5）</summary>
        static double TableHalf(double[] t, double dist)
        {
            if (dist <= 0.5) return t[0];
            double maxD = 0.5 * t.Length;
            if (dist >= maxD) return t[t.Length - 1];
            int i = (int)Math.Floor((dist - 0.5) / 0.5);
            double frac = (dist - 0.5) / 0.5 - i;
            return t[i] + (t[Math.Min(i + 1, t.Length - 1)] - t[i]) * frac;
        }


        // 60/75 度高差力表（《弹经》p31 / p50，低打高，单位「力」）
        //   行 = 屏距，列 = 高差格数（1 屏幕 = 5 高差 → 1 高差 = 2 距）
        static readonly double[] H60D = { 4, 6, 10, 13, 15, 18, 20, 23 };
        static readonly double[][] H60 =
        {
            new double[] { 2.5, 5.5, 10, 17, 28 },
            new double[] { 2, 4, 6.5, 9.5, 13.5 },
            new double[] { 1.5, 3.5, 5.5, 8, 10.5 },
            new double[] { 1.5, 3, 4.5, 6.5, 8.5 },
            new double[] { 1.5, 2.5, 4, 5.5, 7.5 },
            new double[] { 1, 2.5, 3.5, 5, 6.5 },
            new double[] { 1, 2, 3.5, 4.5, 6 },
            new double[] { 1, 2, 3, 4, 5.5 },
        };
        static readonly double[] H75D = { 3, 5, 8, 10, 13, 15 };
        static readonly double[][] H75 =
        {
            new double[] { 2, 4.5, 7, 11, 16 },
            new double[] { 1.5, 3, 5, 7, 9 },
            new double[] { 1, 2, 3.5, 5, 6 },
            new double[] { 1, 2, 3, 4, 5 },
            new double[] { 1, 1.5, 2.5, 3.5, 4.5 },
            new double[] { 0.7, 1.5, 2.3, 3, 4 },
        };

        /// <summary>二维表插值：dist 在行间线性，高差格数在列间线性</summary>
        static double HeightTable(double[] rows, double[][] tbl, double dist, double units)
        {
            if (dist <= rows[0]) dist = rows[0];
            if (dist >= rows[rows.Length - 1]) dist = rows[rows.Length - 1];
            int i = 0;
            while (i < rows.Length - 2 && dist > rows[i + 1]) i++;
            double ty = (rows[i + 1] - rows[i]) < 1e-6 ? 0 : (dist - rows[i]) / (rows[i + 1] - rows[i]);

            units = Math.Max(0, Math.Min(5, units));
            int c = (int)Math.Floor(units);
            double tx = units - c;
            Func<int, double> colVal = k =>
            {
                if (k <= 0) return 0;
                int cc = Math.Min(k, 5) - 1;
                return tbl[i][cc] + (tbl[i + 1][cc] - tbl[i][cc]) * ty;
            };
            if (c >= 5) return colVal(5);
            return colVal(c) + (colVal(c + 1) - colVal(c)) * tx;
        }

        /// <summary>60/75 度的高差力度修正（1 屏幕 = 5 高差 = 10 距）</summary>
        static double HeightTablePower(string style, double dist, double height)
        {
            double units = Math.Abs(height) / 2.0;
            double v = style == "60度"
                ? HeightTable(H60D, H60, dist, units)
                : HeightTable(H75D, H75, dist, units);
            return height >= 0 ? v : -v;
        }


        // 《弹经》p72 高抛平地风补表：行 1~23 距，列依次 1顺/1逆/2顺/2逆/3顺/3逆/4顺/4逆/5顺/5逆
        static readonly double[][] HFW =
        {
            new double[] { 2, -2, 5, -4.5, 9, -7, 14, -10, 22, -14 },
            new double[] { 1, -1, 2, -2, 4, -4, 6, -6, 9, -8 },
            new double[] { 0.7, -0.7, 1.5, -1.5, 2.5, -2.5, 3.5, -3.5, 5, -5 },
            new double[] { 0.5, -0.5, 1, -1, 1.5, -2, 2.5, -3, 4, -4 },
            new double[] { 0.4, -0.4, 0.7, -0.7, 1, -1.5, 1.7, -2, 2.5, -3 },
            new double[] { 0.3, -0.3, 0.5, -0.5, 1, -1, 1.5, -1.5, 2, -2.5 },
            new double[] { 0.2, -0.2, 0.4, -0.4, 0.5, -1, 1, -1, 1.5, -2 },
            new double[] { 0.1, -0.1, 0.3, -0.3, 0.3, -0.5, 0.6, -0.8, 1, -1.5 },
            new double[] { 0.1, -0.1, 0.1, -0.1, 0.2, -0.4, 0.3, -0.7, 0.6, -1.2 },
            new double[] { 0, 0, 0, -0.2, 0, -0.3, 0.1, -0.6, 0.2, -1 },
            new double[] { 0, 0, 0, 0, -0.1, 0, 0, -0.3, 0.1, -0.7 },
            new double[] { 0, 0, -0.1, 0.1, -0.2, 0, 0, 0, -0.2, -0.4 },
            new double[] { 0, 0, -0.1, 0.1, -0.2, 0.2, -0.3, 0.1, -0.4, -0.2 },
            new double[] { -0.1, 0.1, -0.2, 0.2, -0.3, 0.2, -0.4, 0.1, -0.4, -0.2 },
            new double[] { -0.2, 0.2, -0.3, 0.2, -0.4, 0.3, -0.6, 0.1, -0.7, -0.1 },
            new double[] { -0.2, 0.2, -0.4, 0.3, -0.5, 0.3, -0.7, 0.3, -0.8, 0.2 },
            new double[] { -0.3, 0.2, -0.5, 0.4, -0.7, 0.4, -0.9, 0.4, -1, 0.3 },
            new double[] { -0.3, 0.2, -0.6, 0.4, -0.8, 0.5, -1, 0.5, -1.2, 0.5 },
            new double[] { -0.3, 0.3, -0.7, 0.5, -0.9, 0.6, -1.2, 0.7, -1.4, 0.7 },
            new double[] { -0.3, 0.3, -0.7, 0.6, -1, 0.7, -1.3, 0.8, -1.5, 0.9 },
            new double[] { -0.4, 0.3, -0.8, 0.6, -1.2, 0.9, -1.5, 1.1, -1.7, 1.1 },
            new double[] { -0.4, 0.4, -0.8, 0.8, -1.2, 1.1, -1.6, 1.3, -1.9, 1.3 },
            new double[] { -0.4, 0.5, -0.8, 0.8, -1.3, 1.2, -1.7, 1.5, -2.1, 1.7 },
        };

        /// <summary>高抛「平地风补」：按距离与风档查表插值，返回力度修正</summary>
        static double FlatWindAdjust(double dist, double wind)
        {
            if (Math.Abs(wind) < 0.05) return 0;
            double d = Math.Max(1, Math.Min(HFW.Length, dist));
            int r0 = (int)Math.Floor(d) - 1;
            int r1 = Math.Min(r0 + 1, HFW.Length - 1);
            double ty = d - Math.Floor(d);

            double m = Math.Min(5.0, Math.Abs(wind));
            int c0 = Math.Max(0, (int)Math.Floor(m) - 1);      // 档位索引 0..4
            int c1 = Math.Min(4, c0 + 1);
            double tx = m - Math.Floor(m);
            bool up = wind > 0;                                 // 顺风取偶数列

            Func<int, int, double> cell = (row, bracket) => HFW[row][bracket * 2 + (up ? 0 : 1)];
            double v00 = cell(r0, c0), v01 = cell(r0, c1);
            double v10 = cell(r1, c0), v11 = cell(r1, c1);
            double v0 = v00 + (v01 - v00) * tx;
            double v1 = v10 + (v11 - v10) * tx;
            return v0 + (v1 - v0) * ty;
        }

        /// <summary>
        /// 大高差 + 大风时的「高差风补距」（《弹经》p63 总纲，p95 实例）：
        ///   风补距 = 0.2 × 风力 × 屏幕数
        /// 高差越大，风能吹的横向路程越短；顺风把落点推远 → 查表距离要减，逆风反之。
        /// </summary>
        public static double ThrowWindDist(double wind, double height)
        {
            double screens = Math.Abs(height) / 10.0;
            if (screens < 0.5 || Math.Abs(wind) < 0.5) return 0;   // 小高差/小风走平地口径即可
            return -0.2 * wind * screens;
        }

        /// <summary>抛类打法的"每屏幕高差力度"（《弹经》实测，低打高为正）</summary>
        static double ThrowHeightPerScreen(string style, bool up)
        {
            switch (style)
            {
                case "高抛": return up ? 4.0 : -3.0;    // 书 p74（20距 −3.5 见注释）
                case "半抛": return up ? 5.0 : -4.0;    // 书 p84
                case "4倍抛": return up ? 10.0 : -8.0;  // 书 p95：0.5屏+5、0.8屏+8、1屏+11~12
                default: return double.NaN;             // 未实测：交给弹道模型
            }
        }

        // 《弹经》：高抛基准力度（无风平地）随距离略升
        static readonly double[] HighBaseD = { 0.5, 1.5, 2.5, 3.0, 5.0, 10.0, 12.0, 17.0, 20.0 };
        static readonly double[] HighBaseP = { 60, 79, 85, 95, 95, 95.7, 96.0, 97.0, 98.5 };

        /// <summary>高抛基准力度（按《弹经》实测锚点线性插值）</summary>
        static double HighThrowBasePower(double dist)
        {
            if (dist <= HighBaseD[0]) return HighBaseP[0];
            for (int i = 1; i < HighBaseD.Length; i++)
                if (dist <= HighBaseD[i])
                {
                    double t = (dist - HighBaseD[i - 1]) / (HighBaseD[i] - HighBaseD[i - 1]);
                    return HighBaseP[i - 1] + (HighBaseP[i] - HighBaseP[i - 1]) * t;
                }
            return HighBaseP[HighBaseP.Length - 1];
        }

        /// <summary>查表（按 1~20 距线性插值，超范围取端点）</summary>
        static double Table(double[] t, double dist)
        {
            if (dist <= 1) return t[0];
            if (dist >= t.Length) return t[t.Length - 1];
            int i = (int)Math.Floor(dist);
            double frac = dist - i;
            return t[i - 1] + (t[i] - t[i - 1]) * frac;
        }

        /// <summary>
        /// 小数风力修正：角度按 round(风×系数) 取整后，剩余的小数部分折算成力度。
        /// 经验规则：0.2 风 ≈ 1 力（高抛用 0.1 风 ≈ 1 力）。顺风减力、逆风加力。
        /// 返回带符号的力度修正量（直接加到表值上）。
        /// </summary>
        static double WindFractionPower(double wind, double anglePerWind, bool downwind, double powerPerWind)
        {
            double wa = wind * anglePerWind;
            double rem = wa - Math.Round(wa);
            if (Math.Abs(rem) < 0.001) return 0;
            double adj = Math.Round(Math.Abs(rem) * powerPerWind);
            return downwind ? -adj : adj;
        }


        /// <summary>按打法给出建议角度/力度</summary>
        public static ShotAdvice Suggest(string style, double dist, double wind, double height, double pxPerUnit = DdtTrajectory.DefaultPxPerUnit)
        {
            var a = new ShotAdvice();
            if (dist < 0) dist = 0;
            a.EffectiveDistance = dist;

            switch (style)
            {
                case "10度":
                    a.Angle = 10;
                    a.Power = Table(T10, dist) + DdtTrajectory.PowerDelta(dist, height, 10, pxPerUnit);
                    a.Note = "10 度：定角，力度查表；高差按弹道修正";
                    break;

                case "40度":
                    a.Angle = 40;
                    a.Power = Table(T40, dist) + DdtTrajectory.PowerDelta(dist, height, 40, pxPerUnit);
                    a.Note = "40 度：定角，力度查表（=50度×0.97）；高差按弹道修正";
                    break;

                case "55度":
                    a.Angle = 55;
                    a.Power = Table55(dist) + DdtTrajectory.PowerDelta(dist, height, 55, pxPerUnit);
                    a.Note = "55 度：定角，力度 = 50度表×1.04；高差按弹道修正";
                    break;

                case "60度":
                    a.Angle = 60 + wind * 2;
                    a.Power = Table(T60, dist) + HeightTablePower("60度", dist, height)
                              + WindFractionPower(wind, 2, wind > 0, 5);
                    a.Note = "60 度：角度 = 60 + 风力×2，力度查表；高差查《弹经》高差力表";
                    break;

                case "75度":
                    a.Angle = 75 + wind * 2;
                    a.Power = Table(T75, dist) + HeightTablePower("75度", dist, height)
                              + WindFractionPower(wind, 2, wind > 0, 5);
                    a.Note = "75 度：角度 = 75 + 风力×2，力度查表；高差查《弹经》高差力表";
                    break;

                case "70度":
                    a.Angle = 70;
                    a.Power = Table(T70, dist) + DdtTrajectory.PowerDelta(dist, height, 70, pxPerUnit);
                    a.Note = "70 度：角度 = 70，力度查表；高差按弹道修正";
                    break;

                case "20度":
                    a.Angle = 20;
                    a.Power = Table(T20, dist) + DdtTrajectory.PowerDelta(dist, height, 20, pxPerUnit);
                    a.Note = "20 度打法几乎不吃风，力度按距离查表；高差按弹道修正";
                    break;

                case "30度":
                    // 社区通行打法：定角变力——角度恒 30，风力直接折算成力度（顺风减、逆风加）
                    a.Angle = 30;
                    a.Power = Table(T30, dist) - wind + DdtTrajectory.PowerDelta(dist, height, 30, pxPerUnit);
                    a.Note = "30 度：定角变力，力度 = 表值 − 风力（顺风减、逆风加）；高差按弹道修正力度";
                    break;

                case "50度":
                    a.Angle = 50 + wind * 2;
                    a.Power = Table(T50, dist) + DdtTrajectory.PowerDelta(dist, height, 50, pxPerUnit)
                              + WindFractionPower(wind, 2, wind > 0, 5);
                    a.Note = "50 度：角度 = 50 + 风力×2，余数风按 0.2风=1力 修正力度；高差按弹道修正";
                    break;

                case "65度":
                    a.Angle = 65 + wind * 2.3;   // 65度对风更敏感，系数 1.15×2
                    {
                        // 《弹经》65 度高差距离法：高差 n 屏幕 → 距离 ±2n，另补 (12−距离)×(屏幕−0.2) 力
                        double screen = Math.Abs(height) / 10.0;
                        double dEff = dist + (height >= 0 ? 2.0 : -1.5) * screen;   // 书 p30：低打高+2屏，高打低−1.5屏
                        double extra = (12 - dist) * screen * screen;   // 书：补力=(12-距离)×屏幕²
                        a.Power = Table(T65, dEff) + (height >= 0 ? extra : 0)
                                  + WindFractionPower(wind, 2.3, wind > 0, 5);
                        a.EffectiveDistance = dEff;
                    }
                    a.Note = "65 度：角度 = 65 + 风力×2.3，力度查表；高差按「距离±2×屏幕 + 补力」";
                    break;

                case "高抛":
                    // 4399 高差课程：高差按「屏距 1:1」折算（+1距高 → 距离+1 → 角度−1），
                    // 打高处时力度每距 −2（例：15P 顺风1.0 77°/95 → 高差1距 76°/93）
                    // 角度只能取整，所以高差全部折进力度（蓄力条是连续的）
                    double wd = ThrowWindDist(wind, height);
                    double wf = (Math.Abs(height) / 10.0 >= 0.5) ? 0.2 : 2.0;   // 大高差时风对角度作用小 10 倍（书 p63）
                    a.Angle = Math.Round(90 - dist + wind * wf);
                    double baseP = HighThrowBasePower(wind == 0 ? dist : dist + wd);
                    a.Power = baseP + WindFractionPower(wind, 2, wind > 0, 10)
                              + (wf > 1 ? FlatWindAdjust(dist, wind) : 0)   // 平地才用风补表
                              + ThrowHeightPerScreen("高抛", height >= 0) * Math.Abs(height) / 10.0;
                    a.Note = "高抛：角度 = 90 − 屏距，力度 95~98.5；高差 低打高+4/高打低−3 每屏幕"
                           + (Math.Abs(wd) > 0.05 ? "；高差风补 " + wd.ToString("+0.0;-0.0") + " 距" : "");
                    break;

                case "半抛":
                    a.Angle = Math.Round(90 - dist * 2 + wind * 2);
                    a.Power = TableHalf(T2X, dist + ThrowWindDist(wind, height)) + WindFractionPower(wind, 2, wind > 0, 10)
                              + ThrowHeightPerScreen("半抛", height >= 0) * Math.Abs(height) / 10.0;
                    a.Note = "半抛(2倍抛)：角度 = 90 − 屏距×2，力度查表 61~64；高差 低打高+5/高打低−4 每屏幕";
                    break;

                case "4倍抛":
                    a.Angle = Math.Round(90 - dist * 4 + wind * 2);
                    a.Power = TableHalf(T4X, dist + ThrowWindDist(wind, height)) + WindFractionPower(wind, 2, wind > 0, 10)
                              + ThrowHeightPerScreen("4倍抛", height >= 0) * Math.Abs(height) / 10.0;
                    a.Note = "4倍抛：角度 = 90 − 屏距×4，力度 41~42.3（5 距内用）；高差按抛类总纲";
                    break;

                case "小抛":
                    a.Angle = Math.Round(90 - dist + wind * 2);
                    a.Power = 41 + WindFractionPower(wind, 2, wind > 0, 10)
                              + DdtTrajectory.PowerDelta(dist, height, a.Angle, pxPerUnit);
                    a.Note = "小抛：角度 = 90 − 屏距 + 风力×2（取整），力度 41（适合 5 距内）；高差折进力度";
                    break;

                case "反高抛":
                    a.Angle = Math.Round(90 + dist + wind * 2);
                    a.Power = 92 + DdtTrajectory.PowerDelta(dist, height, 180 - a.Angle, pxPerUnit);
                    a.Note = "反高抛（背对目标）：角度 = 90 + 屏距 + 风力×2，力度 92；高差折进力度";
                    break;

                default:
                    a.Angle = 65 + wind * 2;
                    a.Power = Table(T65, dist) + DdtTrajectory.PowerDelta(dist, height, 65, pxPerUnit);
                    a.Note = "默认按 65 度打法";
                    break;
            }

            if (a.Angle > 90) a.Angle = 90;   // 游戏角度上限 90（书中 93 角属超限，实际需转身打）
            if (a.Angle < -10) a.Angle = -10;
            if (a.Power > 100) a.Power = 100;
            if (a.Power < 5) a.Power = 5;
            return a;
        }

        /// <summary>
        /// 自定义角度：用"高抛 / 半抛"两个已知点拟合力度曲线
        ///   P=60 → 半抛可达 距离 = (90-角)/2 ；P=95 → 高抛可达 距离 = 90-角
        ///   ⇒ P = 60 + 70 × (距离/(90-角) − 0.5)
        /// 角度 > 90 视为反向抛（镜像成 180−角度 再算）
        /// </summary>
        public static ShotAdvice SuggestCustom(double angle, double dist, double wind, double height,
                                              double pxPerUnit = DdtTrajectory.DefaultPxPerUnit)
        {
            var a = new ShotAdvice();
            bool reverse = angle > 90;
            double eff = reverse ? 180 - angle : angle;
            double d = dist;                        // 屏距只算水平；高差折进力度
            a.EffectiveDistance = d;
            if (eff < 5) eff = 5;
            if (eff > 89) eff = 89;
            double denom = Math.Max(1, 90 - eff);
            a.Angle = angle;
            a.Power = 60 + 70 * (d / denom - 0.5)
                      + DdtTrajectory.PowerDelta(dist, height, reverse ? 180 - eff : eff, pxPerUnit);
            if (a.Power > 100) a.Power = 100;
            if (a.Power < 5) a.Power = 5;
            a.Note = (reverse ? "反向抛（角度 > 90，按 180−角度 计算）；" : "")
                   + "自定义角度：风力请按 ±风力×2 自行修正角度";
            return a;
        }

        /// <summary>
        /// 该打法在当前高差下能不能打到（弹道高度/射程限制）。
        /// 平射类（20/30/50/65）仰角小，目标高过弹道最高点就打不到，需换 高抛/半抛。
        /// </summary>
        public static bool CanReach(string style, double dist, double height, double pxPerUnit = DdtTrajectory.DefaultPxPerUnit)
        {
            if (dist <= 0) return true;
            if (height <= 0) return true;      // 打低处不受弹道高度限制

            // 用弹道模型直接判断：该角度是否需要 >100 力，或角度打法是否需要 >89°
            switch (style)
            {
                case "10度": return DdtTrajectory.RequiredPower(dist, height, 10, pxPerUnit) <= 100;
                case "20度": return DdtTrajectory.RequiredPower(dist, height, 20, pxPerUnit) <= 100;
                case "40度": return DdtTrajectory.RequiredPower(dist, height, 40, pxPerUnit) <= 100;
                case "55度": return DdtTrajectory.RequiredPower(dist, height, 55, pxPerUnit) <= 100;
                case "60度": return DdtTrajectory.RequiredPower(dist, height, 60, pxPerUnit) <= 100;
                case "70度": return DdtTrajectory.RequiredPower(dist, height, 70, pxPerUnit) <= 100;
                case "75度": return DdtTrajectory.RequiredPower(dist, height, 75, pxPerUnit) <= 100;
                case "30度": return DdtTrajectory.RequiredPower(dist, height, 30, pxPerUnit) <= 100;
                case "50度": return DdtTrajectory.RequiredPower(dist, height, 50, pxPerUnit) <= 100;
                case "65度": return DdtTrajectory.RequiredPower(dist, height, 65, pxPerUnit) <= 100;
                case "高抛": return DdtTrajectory.RequiredPower(dist, height, 90 - dist, pxPerUnit) <= 100;
                case "小抛": return DdtTrajectory.RequiredPower(dist, height, 90 - dist, pxPerUnit) <= 100;
                case "半抛": return DdtTrajectory.RequiredPower(dist, height, 90 - dist * 2, pxPerUnit) <= 100;
                case "4倍抛": return dist <= 5.2;   // 书：5 距之外不建议用 4倍抛
                default: return true;
            }
        }

        /// <summary>距离超出 1 屏时的提示</summary>
        public static string Warn(double dist)
        {
            if (dist > 10) return "超过 1 屏：高抛类需按屏差修正（每多 1 屏角度约 −1）";
            return "";
        }
    }
}
