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
        /// <summary>连调角度都打不到（需要 &gt;100 力）</summary>
        public bool Unreachable;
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
            "20度", "30度", "40度", "50度", "55度", "60度", "65度", "70度", "75度", "高抛", "半抛", "小抛", "4倍抛", "反高抛"
        };

        // 各角度打法的力度表（1~20 距）
        //   T30/T65 采用社区通行表（Mikasa1997/ddtCalculator 等多个来源一致）
        // 以下表均为《弹经》实测值（各章 p21-p63），索引 0 = 1 距
        static readonly double[] T10 = { 17, 28, 36, 43, 50, 55, 60, 65, 69.5, 74, 78, 82, 85.5, 89, 92.5, 95.5, 99 };
        // 《弹经》p40 20度表（原来用的是社区另一个版本，整体偏低约 2 力）
        static readonly double[] T20 = { 14, 22, 28, 33, 38, 42, 45.5, 49.2, 52.5, 56, 59, 62, 64.5, 67, 69.5, 72, 74.5, 77, 79.5, 81.5, 83.5, 86, 88, 90, 92, 94, 96, 98, 100 };
        static readonly double[] T30 = { 13, 20, 25, 29.5, 33.5, 37, 40.2, 43.3, 46.5, 49, 52, 54.5, 57, 59.5, 61.5, 64, 66, 68.2, 70.5, 72.5, 74.5, 76.5, 78.5, 80.5, 82.5, 84, 86, 88, 89.5, 91.5 };
        static readonly double[] T40 = { 12, 18, 24, 28, 32, 35.5, 38.5, 41.5, 44, 47, 50, 52, 54.5, 57, 59, 61.5, 63.5, 65.8, 68, 70, 72, 74, 76, 78, 79.5, 81.5, 83.5, 85, 87, 88.5 };
        static readonly double[] T50 = { 13, 19, 24, 28.5, 32.5, 36, 39.5, 42.5, 45.5, 48, 51, 53.5, 56, 58.5, 61, 63.5, 66, 68, 70, 72, 74, 76, 78, 80, 82, 84, 86, 88, 90, 92 };
        static readonly double[] T60 = { 14, 21, 26, 31, 35.5, 39, 42.8, 46.2, 49.5, 52.5, 55.5, 58.5, 61.5, 64, 67, 69.5, 72.2, 74.8, 77.5, 80, 82.5, 85, 87, 89.5, 92, 94, 96, 98.5 };
        static readonly double[] T75 = { 19, 29, 36.5, 43, 49, 54.5, 60.2, 65, 70, 75, 79.5, 84, 88.5, 92.5, 96.7 };
        static readonly double[] T70 = { 17, 25, 31.5, 37, 42, 47, 51.5, 55.8, 60, 64, 67.5, 71, 74.5, 78, 81.5, 85, 88.5, 92, 95, 98.5 };
        /// <summary>55 度 = 50 度 × 1.04（书 p55 原话）</summary>
        static double Table55(double dist) { return Table(T50, dist) * 1.04; }

        // 65 度力度表：1~20 距用社区实测表（ddtCalculator 等多来源一致，长距离实测更准），
        // 21~25 距沿用《弹经》p21 的后段（书表 1~20 整体比社区高 0.5~2 力，长距离会明显打远）
        static readonly double[] T65 = { 13, 21, 27, 32, 37, 41, 45, 49, 53, 56, 59.5, 63, 66, 69, 72, 75, 78, 81, 83.5, 86.5, 89.5, 92.5, 95, 97.5, 100 };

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
            double units = Math.Abs(height);   // 60/75 度表：1高差 = 1距（5高差 = 1屏 = 5距）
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
            double screens = Math.Abs(height) / 5.0;   // 《弹经》"1屏幕高差" = 5距（取景框是扁的）
            if (screens < 0.5 || Math.Abs(wind) < 0.5) return 0;   // 小高差/小风走平地口径即可
            return -0.2 * wind * screens;
        }

        // ===== 高差风补（《弹经》定角公式篇）=====
        //   高差风补力 = 风 × 屏幕(高差) × 系数
        //   高打低：顺风额外减力、逆风额外加力；低打高：顺风额外加力、逆风额外减力
        // 系数表按「距离」插值
        static readonly double[] HW50D = { 5, 10, 15, 20, 25 };
        static readonly double[] HW50C = { 0.6, 0.35, 0.3, 0.25, 0.2 };       // 50 度 高打低 (书 p37)
        static readonly double[] HW55D = { 5, 10, 15, 20, 25 };
        static readonly double[] HW55C = { 0.7, 0.5, 0.4, 0.3, 0.2 };         // 55 度 高打低 (书 p56)
        static readonly double[] HW65D = { 4, 7, 10, 15, 18, 21 };
        static readonly double[] HW65C = { 1.0, 0.8, 0.6, 0.5, 0.5, 0.4 };    // 65 度 高打低 (书 p28)
        static readonly double[] HW65UpD = { 10, 15, 20 };
        static readonly double[] HW65UpS = { 0.3, 0.4, 0.4 };                 // 65 度 低打高·顺风 (书 p29)
        static readonly double[] HW65UpN = { 0.0, 0.2, 0.2 };                 // 65 度 低打高·逆风
        static readonly double[] HW75D = { 5, 10, 15 };
        static readonly double[] HW75C = { 1.0, 0.9, 0.8 };                   // 75 度 高打低 (书 p52)
        static readonly double[] HW75UpS = { 0.7, 0.8, 0.8 };                 // 75 度 低打高·顺风
        static readonly double[] HW75UpN = { 0.3, 0.7, 0.8 };                 // 75 度 低打高·逆风
        static readonly double[] HW70D = { 5, 10, 15, 20 };
        static readonly double[] HW70C = { 1.0, 0.8, 0.7, 0.5 };              // 70 度 高打低 (书 p54)
        static readonly double[] HW70UpS = { 0.2, 0.8, 0.5, 0.5 };            // 70 度 低打高·顺风
        static readonly double[] HW70UpN = { 0.8, 0.7, 0.4, 0.5 };            // 70 度 低打高·逆风

        static double Interp(double[] xs, double[] ys, double x)
        {
            if (x <= xs[0]) return ys[0];
            for (int i = 1; i < xs.Length; i++)
                if (x <= xs[i])
                {
                    double t = (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
                    return ys[i - 1] + (ys[i] - ys[i - 1]) * t;
                }
            return ys[ys.Length - 1];
        }

        /// <summary>各打法的高差风补系数（没有实测表的返回 0）</summary>
        static double HeightWindCoeff(string style, double dist, bool downwind, bool up)
        {
            switch (style)
            {
                case "50度": return Interp(HW50D, HW50C, dist);
                case "55度": return Interp(HW55D, HW55C, dist);
                case "65度":
                    return up ? Interp(HW65UpD, downwind ? HW65UpS : HW65UpN, dist)
                              : Interp(HW65D, HW65C, dist);
                case "75度":
                    return up ? Interp(HW75D, downwind ? HW75UpS : HW75UpN, dist)
                              : Interp(HW75D, HW75C, dist);
                case "70度":
                    return up ? Interp(HW70D, downwind ? HW70UpS : HW70UpN, dist)
                              : Interp(HW70D, HW70C, dist);
                default: return 0;
            }
        }

        /// <summary>高差风补力度（带符号，直接加到力度上）</summary>
        static double HeightWindPower(string style, double dist, double screens, double wind, bool up)
        {
            if (screens < 0.15 || Math.Abs(wind) < 0.05) return 0;
            double c = HeightWindCoeff(style, dist, wind > 0, up);
            if (c <= 0) return 0;
            double v = wind * screens * c;
            return up ? v : -v;    // 低打高加力、高打低减力（顺风为正，逆风为负）
        }

        /// <summary>抛类打法的"每屏幕高差力度"（《弹经》实测，低打高为正）</summary>
        static double ThrowHeightPerScreen(string style, bool up)
        {
            switch (style)
            {
                case "高抛": return up ? 4.0 : -3.0;    // 书 p74（20距 −3.5 见注释）
                case "半抛": return up ? 6.0 : -4.5;    // 书 p88：低打高+6，高打低−4.5
                case "4倍抛": return up ? 11.0 : -6.0;  // 书 p94：1屏+11，高打低−6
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


        /// <summary>
        /// 20 度平地风力系数（《弹经》p40）：5距0.25 / 10距0.4 / 15距0.45 / 20距0.55 / 25距0.6 / 29距0.7
        /// 力度修正 = 系数 × 风力（顺风减力、逆风加力）
        /// </summary>
        static double Wind20Coeff(double dist)
        {
            double[] d = { 5, 10, 15, 20, 25, 29 };
            double[] c = { 0.25, 0.4, 0.45, 0.55, 0.6, 0.7 };
            if (dist <= d[0]) return c[0];
            for (int i = 1; i < d.Length; i++)
                if (dist <= d[i])
                {
                    double t = (dist - d[i - 1]) / (d[i] - d[i - 1]);
                    return c[i - 1] + (c[i] - c[i - 1]) * t;
                }
            return c[c.Length - 1];
        }

        /// <summary>
        /// 角度类打法的风：整数角度进角度（顺风抬/压角按各打法系数），
        /// 取整剩下的那点风按书里的「小风≈力度」折算，顺风减力、逆风加力。
        /// deg      = 该风对应的角度变化（带符号，顺风为正）
        /// 返回取整后的角度变化；residualPower 为余数风折出的力度（已带符号）
        /// </summary>
        static double WindAngle(double wind, double degPerWind, out double residualPower, double powerPerWind)
        {
            double deg = degPerWind * wind;
            double rounded = Math.Round(deg);
            double rest = wind - (Math.Abs(degPerWind) < 1e-6 ? wind : rounded / degPerWind);
            residualPower = -rest * powerPerWind;    // 顺风减力、逆风加力
            return rounded;
        }

        /// <summary>按打法给出建议角度/力度（风力规则来自《弹经》各章「算风」）</summary>
        public static ShotAdvice Suggest(string style, double dist, double wind, double height, double pxPerUnit = DdtTrajectory.DefaultPxPerUnit)
        {
            var a = new ShotAdvice();
            if (dist < 0) dist = 0;
            a.EffectiveDistance = dist;
            // 垂直方向「1 屏幕」按各打法的高差制换算：多数是一屏幕 5 高差（=5距），
            // 50 度章 p35 明确写「一屏幕 4 高差」，单独按 4 距算
            double screenUnit = style == "50度" ? 4.0 : 5.0;
            double screens = Math.Abs(height) / screenUnit;

            switch (style)
            {
                case "10度":
                    a.Angle = 10;
                    a.Power = Table(T10, dist) + DdtTrajectory.PowerDelta(dist, height, 10, pxPerUnit);
                    a.Note = "10 度：定角，力度查表；高差按弹道修正";
                    break;

                case "40度":
                {
                    // 书 p57：角度不变，顺风 1.5×风×力度/100、逆风 1.8×… 折成力度（顺风减力）
                    a.Angle = 40;
                    double pw = (Math.Abs(height) > 0.2)
                        ? DdtTrajectory.RequiredPower(dist, height, 40, pxPerUnit, wind)
                        : Table(T40, dist) - (wind > 0 ? 1.5 : 1.8) * wind * Table(T40, dist) / 100.0;
                    a.Power = pw;
                    a.Note = "40 度：角度不变，顺风 1.5、逆风 1.8 ×风/100 折力度；高差按弹道修正";
                    break;
                }

                case "55度":
                {
                    // 书 p55：顺风 2.8°/风、逆风 3.2°/风，力度不变（余数风折力度）
                    double rp;
                    a.Angle = 55 + WindAngle(wind, wind > 0 ? 2.8 : 3.2, out rp, 1.0);
                    a.Power = (Math.Abs(height) > 0.2)
                        ? DdtTrajectory.RequiredPower(dist, height, a.Angle, pxPerUnit, wind)
                        : Table55(dist) + rp;
                    a.Note = "55 度：顺风 2.8°/风、逆风 3.2°/风；力度 = 50度表×1.04；高差走弹道模型";
                    break;
                }

                case "60度":
                {
                    // 书 p31：0.4风=1角（2.5°/风）；小风 0.1风≈0.25力 → 2.5力/风
                    double rp;
                    a.Angle = 60 + WindAngle(wind, 2.5, out rp, 2.5);
                    double need60 = DdtTrajectory.RequiredPower(dist, height, a.Angle, pxPerUnit, wind);
                    a.Power = (Math.Abs(height) > 0.2 && !double.IsNaN(need60))
                            ? need60
                            : Table(T60, dist) + rp;
                    a.Note = "60 度：角度 = 60 + 2.5×风；高差查《弹经》高差力表";
                    break;
                }

                case "75度":
                {
                    // 书 p50：0.49风=1角（2.04°/风）；小风 0.1风≈0.6力 → 6力/风
                    double rp;
                    a.Angle = 75 + WindAngle(wind, 2.04, out rp, 6.0);
                    double need75 = DdtTrajectory.RequiredPower(dist, height, a.Angle, pxPerUnit, wind);
                    a.Power = (Math.Abs(height) > 0.2 && !double.IsNaN(need75))
                            ? need75
                            : Table(T75, dist) + rp
                              + HeightWindPower("75度", dist, screens, wind, height >= 0);
                    a.Note = "75 度：角度 = 75 + 2.04×风；高差查高差力表 + 高差风补表";
                    break;
                }

                case "70度":
                {
                    // 书 p52：0.47风=1角（2.13°/风），2倍真实风力变角
                    double rp;
                    a.Angle = 70 + WindAngle(wind, 2.13, out rp, 1.0);
                    a.Power = (Math.Abs(height) > 0.2)
                        ? DdtTrajectory.RequiredPower(dist, height, a.Angle, pxPerUnit, wind)
                        : Table(T70, dist) + rp;
                    a.Note = "70 度：角度 = 70 + 2.13×风；高差走弹道模型（含风）";
                    break;
                }

                case "20度":
                {
                    // 书 p40：角度不变，力度 −系数×风
                    a.Angle = 20;
                    a.Power = (Math.Abs(height) > 0.2)
                        ? DdtTrajectory.RequiredPower(dist, height, 20, pxPerUnit, wind)
                        : Table(T20, dist) - Wind20Coeff(dist) * wind;
                    a.Note = "20 度：角度不变，力度 −" + Wind20Coeff(dist).ToString("0.00") + "×风；高差走弹道模型";
                    break;
                }

                case "30度":
                {
                    // 书 p38：顺风每 1 风压 1 角；逆风每 0.5 风抬 1 角（余数风按 风×力度/100 折力）
                    double rp;
                    double degPerWind = wind > 0 ? -1.0 : -2.0;
                    a.Angle = 30 + WindAngle(wind, degPerWind, out rp, 1.0);
                    a.Power = (Math.Abs(height) > 0.2)
                        ? DdtTrajectory.RequiredPower(dist, height, a.Angle, pxPerUnit, wind)
                        : Table(T30, dist) + rp;
                    a.Note = "30 度：顺风压 1°/风、逆风抬 2°/风；高差走弹道模型（含风）";
                    break;
                }

                case "50度":
                {
                    // 书 p37：0.5屏高差用 1.5 倍风变角；1屏高差的简化法 = 2 倍变角 + 多少风±多少力
                    double f = screens >= 0.4 && screens < 0.9 ? 1.5 : 2.0;
                    double rp;
                    a.Angle = 50 + WindAngle(wind, f, out rp, 1.0);
                    a.Power = (Math.Abs(height) > 0.2)
                        ? DdtTrajectory.RequiredPower(dist, height, a.Angle, pxPerUnit, wind)
                        : Table(T50, dist) + rp;
                    a.Note = "50 度：角度 = 50 + " + f.ToString("0.#") + "×风；1屏高差按「多少风±多少力」";
                    break;
                }

                case "65度":
                {
                    // 书 p30：0.44风=1角（真实风力×1.15），中远距 0.3小风=1力
                    double rp;
                    a.Angle = 65 + WindAngle(wind, 2.27, out rp, 3.33);
                    {
                        // 《弹经》65 度高差距离法：高差 n 屏幕 → 距离 ±2n，另补 (12−距离)×屏幕² 力
                        double dEff = dist + (height >= 0 ? 2.0 : -1.5) * screens;
                        // 书 p26：11距以内 补力=(12−距)×屏幕²；12-15距 补力=1×屏幕²；16-19距 无补力
                        double extra = 0;
                        if (height >= 0)
                        {
                            if (dist <= 11) extra = (12 - dist) * screens * screens;
                            else if (dist <= 15) extra = 1.0 * screens * screens;
                        }
                        double need65 = DdtTrajectory.RequiredPower(dist, height, a.Angle, pxPerUnit, wind);
                        a.Power = (Math.Abs(height) > 0.2 && !double.IsNaN(need65))
                                ? need65
                                : Table(T65, dEff) + rp;
                        a.EffectiveDistance = dEff;
                    }
                    a.Note = "65 度：角度 = 65 + 2.27×风；高差走弹道模型（含风）";
                    break;
                }

                case "高抛":
                {
                    // 书 p72-73：小数风化距离（0.1风=0.2距），整数风变角（顺风抬 2 角/风），
                    // 力度走「高抛平地风补表」；大高差改用抛类总纲（每屏高差 n 风影响 0.2n 距）
                    double wInt = Math.Truncate(wind);
                    double wFrac = wind - wInt;
                    double dEff, ang, pw;
                    if (screens >= 0.5)
                    {
                        dEff = dist - 0.2 * wind * screens;
                        ang = Math.Round(90 - dEff + 0.2 * wind);
                        pw = HighThrowBasePower(dEff);
                    }
                    else
                    {
                        dEff = dist - 2.0 * wFrac;
                        ang = Math.Round(90 - dEff + 2.0 * wInt);
                        pw = HighThrowBasePower(dEff) + FlatWindAdjust(dist, wInt);
                    }
                    a.Angle = ang;
                    // 高差交给标定后的弹道模型（源码结构）求解，避免书里 ±4/3 力/屏的近似误差；
                    // 平地和风补仍走书里的表
                    if (Math.Abs(height) > 0.2)
                        a.Power = DdtTrajectory.RequiredPower(dist, height, ang, pxPerUnit, wind);
                    else
                        a.Power = pw;
                    a.EffectiveDistance = dEff;
                    a.Note = "高抛：角度 = 90 − 屏距 + 2×风（顺抬逆压）；力度 95~98.5 + 平地风补"
                           + (screens >= 0.5 && Math.Abs(wind) > 0.05 ? "；高差风补距 " + (-0.2 * wind * screens).ToString("+0.00;-0.00") + " 距" : "");
                    break;
                }

                case "半抛":
                    a = ThrowAdvice("半抛", dist, wind, height, 2.0, T2X, 0.5, 0, pxPerUnit);
                    break;

                case "4倍抛":
                    a = ThrowAdvice("4倍抛", dist, wind, height, 4.0, T4X, 0.25, 0, pxPerUnit);
                    break;

                case "小抛":
                    // 小抛角度吃满风即可（41 力的短抛，再叠平地风补会过大）
                    a = ThrowAdvice("小抛", dist, wind, height, 1.0, null, 0.0, 41, pxPerUnit);
                    break;

                case "反高抛":
                {
                    // 背对目标：角度 = 90 + 屏距，风的影响方向相反
                    double wInt = Math.Truncate(wind);
                    double wFrac = wind - wInt;
                    double dEff = dist + 2.0 * wFrac;
                    a.Angle = Math.Round(90 + dEff - 2.0 * wInt);
                    a.Power = 92 + DdtTrajectory.PowerDelta(dist, height, 90, pxPerUnit);
                    a.Note = "反高抛（背对目标）：角度 = 90 + 屏距 − 2×风（顺风压角），力度 92";
                    break;
                }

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

            // 抛类：力度超过 100 时微调角度找可达解（放在 clamp 之后，Note 也在这之后拼接）
            if (style == "高抛" || style == "半抛" || style == "小抛" || style == "4倍抛")
                EnsureReachable(a, dist, height, pxPerUnit, wind);
            return a;
        }

        /// <summary>
        /// 抛类高差兜底：按书算出来需要 >100 力时，角度微调几度找可达解（高抛本来就是靠角度换落点）。
        /// 找到就改成「可达角度 + 该角度的力度」，并在 Note 里说明；找不到保持原样（会略短）。
        /// </summary>
        static void EnsureReachable(ShotAdvice a, double dist, double height, double pxPerUnit, double wind)
        {
            if (Math.Abs(height) <= 0.2) return;
            double baseA = a.Angle;
            if (baseA < 5) baseA = 5;
            if (baseA > 89) baseA = 89;
            double need;
            try { need = DdtTrajectory.RequiredPower(dist, height, baseA, pxPerUnit, wind); }
            catch { return; }
            // 基准角度能打中：把角度/力度对齐成模型解（避免上层拿到 NaN 或旧值）
            if (!double.IsNaN(need) && need <= 100.0)
            {
                a.Angle = baseA;
                a.Power = Math.Min(100, Math.Round(need * 2) / 2.0);
                return;
            }

            double na = DdtTrajectory.FindReachableAngle(dist, height, baseA, 99.5, pxPerUnit, wind);
            if (double.IsNaN(na))
            {
                a.Unreachable = true;
                a.Note = "高差 " + height.ToString("+0.0;-0.0") + " 距：即使调角度也要 " + Math.Round(need)
                       + " 力（>100），打不到；" + a.Note;
                return;
            }
            double np = DdtTrajectory.RequiredPower(dist, height, na, pxPerUnit, wind);
            a.Angle = na;
            a.Power = Math.Min(100, Math.Round(np * 2) / 2.0);
            a.Note = "高差 " + height.ToString("+0.0;-0.0") + " 距：原角度 " + Math.Round(baseA) + "° 要 "
                   + Math.Round(need) + " 力（>100），已微调为 " + Math.Round(na) + "° / "
                   + a.Power.ToString("0.#") + " 力；" + a.Note;
        }

        /// <summary>
        /// 抛类打法统一风力处理（《弹经》三卷）：
        ///   小数风 → 折算距离（2/倍率 距 每风，顺风减距离）
        ///   整数风 → 变角（顺风抬 2°/风）
        ///   力度 = 力度表(修正距离) + 平地风补×(1/倍率) + 每屏高差力
        ///   大高差再加 抛类总纲：风补距 = 0.2×风×屏幕数
        /// </summary>
        static ShotAdvice ThrowAdvice(string style, double dist, double wind, double height,
                                      double mult, double[] table, double flatFactor, double fixedPower,
                                      double pxPerUnit)
        {
            var a = new ShotAdvice();
            double screens = Math.Abs(height) / 5.0;
            double wInt = Math.Truncate(wind);
            double wFrac = wind - wInt;
            double wd = ThrowWindDist(wind, height);
            double dEff = dist + wd - (2.0 / mult) * wFrac;

            a.Angle = Math.Round(90 - mult * dEff + 2.0 * wInt);
            double baseP = fixedPower > 0 ? fixedPower : TableHalf(table, dEff);
            double flat = FlatWindAdjust(dist, wInt) * flatFactor;
            double hps = ThrowHeightPerScreen(style, height >= 0);
            // 书里没实测高差系数的打法（小抛）退回弹道模型，避免 NaN
            double dh = double.IsNaN(hps)
                ? DdtTrajectory.PowerDelta(dist, height, a.Angle, DdtTrajectory.DefaultPxPerUnit)
                : hps * screens;
            if (Math.Abs(height) > 0.2)
            {
                // 高差用标定后的弹道模型解（比"每屏 ±N 力"的近似准）
                double need = DdtTrajectory.RequiredPower(dist, height, a.Angle, pxPerUnit, wind);
                a.Power = double.IsNaN(need) ? baseP + flat + dh : need;
            }
            else
            {
                a.Power = baseP + flat + dh;
            }
            a.EffectiveDistance = dEff;

            string sign = mult == 2 ? "半抛(2倍抛)" : mult == 4 ? "4倍抛" : "小抛";
            double hu = ThrowHeightPerScreen(style, true), hd = ThrowHeightPerScreen(style, false);
            a.Note = sign + "：角度 = 90 − " + (mult == 1 ? "" : mult.ToString("0.#") + "×") + "屏距 + 2×风（顺抬逆压），力度"
                   + (fixedPower > 0 ? fixedPower.ToString("0") : "查表") + "；"
                   + (double.IsNaN(hu) ? "高差按弹道修正"
                                       : "高差每屏 " + hu.ToString("0.#") + "/" + hd.ToString("0.#") + " 力");
            if (Math.Abs(wd) > 0.05)
                a.Note += "；高差风补距 " + wd.ToString("+0.0;-0.0") + " 距";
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
        public static bool CanReach(string style, double dist, double height, double pxPerUnit = DdtTrajectory.DefaultPxPerUnit, double wind = 0)
        {
            if (dist <= 0) return true;

            // 先按打法的「射程/表长」卡：超出后 Table() 只会贴着最后一个值不变，结果一定偏短
            // （注意用 break 落到后面的高度判断，不要直接 return true）
            switch (style)
            {
                case "半抛": return dist <= 10.2;   // 书：10距之外不建议用 2倍抛
                case "小抛": return dist <= 6.0;    // 小抛固定 41 力，只适合近距离
                case "4倍抛": return dist <= 5.2;   // 书：5距之外不建议用 4倍抛
                case "75度": if (dist > 15.0) return false; break;
                case "70度": if (dist > 20.0) return false; break;
                case "60度": if (dist > 28.0) return false; break;
                case "65度": if (dist > 25.0) return false; break;
                case "20度": if (dist > 20.0) return false; break;
            }

            if (height <= 0) return true;      // 打低处不受弹道高度限制

            // 抛类（高抛/小抛/反高抛）是高差兜底打法：
            // 角度不可能再高了，力度顶到 100 也只是略短，绝不能标成「打不到」
            if (style == "高抛" || style == "小抛" || style == "反高抛") return true;

            // 定角打法：需要 >100 力就是真的够不到
            switch (style)
            {
                case "10度": return DdtTrajectory.RequiredPower(dist, height, 10, pxPerUnit, wind) <= 100;
                case "20度": return DdtTrajectory.RequiredPower(dist, height, 20, pxPerUnit, wind) <= 100;
                case "40度": return DdtTrajectory.RequiredPower(dist, height, 40, pxPerUnit, wind) <= 100;
                case "55度": return DdtTrajectory.RequiredPower(dist, height, 55, pxPerUnit, wind) <= 100;
                case "60度": return DdtTrajectory.RequiredPower(dist, height, 60, pxPerUnit, wind) <= 100;
                case "70度": return DdtTrajectory.RequiredPower(dist, height, 70, pxPerUnit, wind) <= 100;
                case "75度": return DdtTrajectory.RequiredPower(dist, height, 75, pxPerUnit, wind) <= 100;
                case "30度": return DdtTrajectory.RequiredPower(dist, height, 30, pxPerUnit, wind) <= 100;
                case "50度": return DdtTrajectory.RequiredPower(dist, height, 50, pxPerUnit, wind) <= 100;
                case "65度": return DdtTrajectory.RequiredPower(dist, height, 65, pxPerUnit, wind) <= 100;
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
