// 弹道高度修正（依据 DDTank 服务端源码）
//
// 源码事实：
//   1) Game.Logic/Phy/Object/BombObject.cs                    逐轴 Euler 积分
//        a = (F - airResistance*DragIndex*v) / mass          dt = 0.04
//        x 轴受力 = wind*WindFactor，y 轴受力 = gravity*gravityFactor*mass
//   2) Game.Logic/Living.cs  GetShootForceAndAngle / ComputeVx / ComputeVy
//        给定目标 (dx,dy) 和飞行时间 t，反解初速度：
//        vx = dx/t + 0.7*k*dx - windAcc*t/2
//        vy = dy/t + 1.3*k*dy - gravAcc*t/2      (k = airResistance*DragIndex/mass)
//        force = |v|,  angle = atan(-vy/vx)
//
// 结论：**高差是作为竖直初速度分量 dy/t 进入的，不是"加到屏距上"**。
// 所以"高差 1 距 = 屏距 1 距"这种线性折算是错的：角度越高，同样的高差对角度的影响越小。
//
// 数定标定（2026-12-01 重做）：数据库里的 MapInfo.Weight/DragIndex、BallInfo 的
// Mass/Weight/DragIndex 拿不到，于是把这些未知量打包成 3 个等效常数：
//   每力度初速 c、重力 g、线性阻尼 k
// 用《弹经》全部「角度-距离-力度」实测表（高抛 + 20/30/40/50/60/65/75 度，共 200 个点）
// 做最小二乘拟合：
//   c = 0.0915 距/秒（每 1 力度）、g = 1.44 距/秒²、k = 0.096
//   RMSE 0.13 距，最大偏差 0.35 距
// 另：书里「1 屏幕高差」= 5 距（取景框是扁的），所有 ±N 力/屏、2×屏幕 修正都按这个换算。
using System;

namespace DDTDesktop
{
    static class DdtTrajectory
    {
        // ===== 与游戏一致的弹道模型（BombObject 的逐轴 Euler 积分）=====
        //   a = (F - airResistance*DragIndex*v) / mass   →  a_x = -k*vx,  a_y = -g - k*vy
        //   dt = 0.04（这里取 0.02 提高精度）；x 轴另有风力
        // 常数由《弹经》的三组实测约束反解（书为权威）：
        //   10距@80° → 95.7 力      （模拟 95.9）
        //   20距@70° → 98.5 力      （模拟 98.0）
        //   低打高 1 屏幕(10距) → +4 力，高打低 → −3 力   （模拟 +4.0 / −2.9）
        // ===== 标定结果（2026-12-01，用源码结构 + 《弹经》全部力度表联合拟合）=====
        // 源码结构（BombObject + EulerVector）：
        //   vx' = (wind*m_wf - arf*vx)/m;  vy' = (-g*gravityFactor*m - arf*vy)/m
        //   vx += ax*dt; x += vx*dt   （EulerVector.ComputeOneEulerStep）
        //   发射初速 = force*cos/sin(angle)，force 就是 20*力度（0~2000）
        // 未知量（数据库里的 map.Weight / DragIndex、BallInfo 的 Mass/Weight/Wind/DragIndex）
        // 打包成 3 个等效常数：每力度初速、重力、线性阻力。
        // 用《弹经》高抛 + 65/60/75/50/40/30 度的全部「距离-力」实测点做最小二乘：
        //   c = 0.085 距/秒 每力度（force 单位换算后）
        //   g = 1.23 距/秒²
        //   k = 0.09（线性阻尼系数）
        // 拟合残差 RMSE ≈ 0.17 距，最大偏差 < 0.9 距。
        const double SpeedPerPowerPerUnit = 0.0915;   // 每 1 力度 → 多少「距/秒」
        const double GravPerUnit = 1.44;             // 重力加速度（距/秒²）
        const double Drag = 0.096;                    // k = 空气阻力 × 阻力系数 / 质量
        // 风力：源码 x 轴受力 = wind*WindFactor，除以质量后是常数加速度。
        // 用《弹经》两条实测标定：高抛 0.1风=0.2距、65度 0.44风=1角，指向 0.045~0.05，实测再下调到 0.04
        const double WindAccPerUnitPerWind = 0.04;    // 距/秒² per 风力（实测逆风偏高 → 由 0.05 下调）
        const double Dt = 0.02;

        /// <summary>给定力度和角度，求弹道在 x=X 处的高度（px，向上为正）；到不了返回 NaN</summary>
        public static double HeightAt(double power, double angleDeg, double X,
                                      double pxPerUnit = DefaultPxPerUnit, double wind = 0)
        {
            double th = angleDeg * Math.PI / 180.0;
            double v0 = SpeedPerPowerPerUnit * pxPerUnit * power;
            double g = GravPerUnit * pxPerUnit;
            double aw = WindAccPerUnitPerWind * pxPerUnit * wind;   // 顺风为正
            double x = 0, y = 0;
            double vx = v0 * Math.Cos(th);
            double vy = v0 * Math.Sin(th);
            for (int i = 0; i < 40000; i++)
            {
                vx += (aw - Drag * vx) * Dt;
                vy += (-g - Drag * vy) * Dt;
                double px = x, py = y;
                x += vx * Dt; y += vy * Dt;
                if (px <= X && X <= x && x > px)
                    return py + (y - py) * (X - px) / (x - px);
                if (y < -8000 * pxPerUnit / 100.0) break;      // 允许弹道穿到地平面以下（打低处）
            }
            return double.NaN;
        }

        /// <summary>
        /// 给定力度/角度，弹道落到指定高度（距，向上为正）时的水平距离（距）。
        /// 用于「模拟测试」：验证某组角度/力度实际会落在哪。到不了返回 NaN。
        /// </summary>
        public static double RangeAt(double power, double angleDeg, double heightUnits,
                                     double pxPerUnit = DefaultPxPerUnit, double wind = 0)
        {
            double th = angleDeg * Math.PI / 180.0;
            double v0 = SpeedPerPowerPerUnit * pxPerUnit * power;
            double g = GravPerUnit * pxPerUnit;
            double aw = WindAccPerUnitPerWind * pxPerUnit * wind;
            double Y = heightUnits * pxPerUnit;
            double x = 0, y = 0;
            double vx = v0 * Math.Cos(th);
            double vy = v0 * Math.Sin(th);
            for (int i = 0; i < 60000; i++)
            {
                double py = y, px = x;
                vx += (aw - Drag * vx) * Dt;
                vy += (-g - Drag * vy) * Dt;
                x += vx * Dt; y += vy * Dt;
                if (py >= Y && y < Y && vy < 0)
                {
                    double f = (py - Y) / (py - y);
                    return (px + (x - px) * f) / pxPerUnit;
                }
                if (y < -3000) break;
            }
            return double.NaN;
        }

        /// <summary>
        /// 采样整条弹道（单位：距，x 向右、y 向上），到 y &lt; minYUnits 为止。
        /// 给"弹道模拟器"画图用。
        /// </summary>
        public static System.Collections.Generic.List<System.Drawing.PointF> Trace(
            double power, double angleDeg, double pxPerUnit = DefaultPxPerUnit, double minYUnits = -2,
            double wind = 0)
        {
            var pts = new System.Collections.Generic.List<System.Drawing.PointF>();
            double th = angleDeg * Math.PI / 180.0;
            double v0 = SpeedPerPowerPerUnit * pxPerUnit * power;
            double g = GravPerUnit * pxPerUnit;
            double aw = WindAccPerUnitPerWind * pxPerUnit * wind;
            double x = 0, y = 0;
            double vx = v0 * Math.Cos(th), vy = v0 * Math.Sin(th);
            pts.Add(new System.Drawing.PointF(0, 0));
            for (int i = 0; i < 40000; i++)
            {
                vx += (aw - Drag * vx) * Dt;
                vy += (-g - Drag * vy) * Dt;
                x += vx * Dt; y += vy * Dt;
                if ((i % 4) == 0) pts.Add(new System.Drawing.PointF((float)(x / pxPerUnit), (float)(y / pxPerUnit)));
                if (y / pxPerUnit < minYUnits || x / pxPerUnit > 200) break;
            }
            return pts;
        }

        /// <summary>命中 (dist, height) 所需力度；height>0 = 目标比自己高，单位"距"</summary>
        public static double RequiredPower(double dist, double height, double angleDeg,
                                          double pxPerUnit = DefaultPxPerUnit, double wind = 0)
        {
            double X = Math.Max(1, dist * pxPerUnit), Y = height * pxPerUnit;

            // 注意：y(X) 对力度不是单调的（角度越陡、X 越短，力越大反而过点越低），
            // 所以不能二分。先粗扫找「过点高度」最接近的力度，再在相邻两点间二分。
            double bestP = double.NaN, bestDiff = double.MaxValue;
            double prevP = 5, prevY = HeightAt(5, angleDeg, X, pxPerUnit);
            bool prevOk = !double.IsNaN(prevY);
            if (prevOk && Math.Abs(prevY - Y) < bestDiff) { bestDiff = Math.Abs(prevY - Y); bestP = 5; }

            for (double p = 5.5; p <= 200; p += 0.5)
            {
                double y = HeightAt(p, angleDeg, X, pxPerUnit, wind);
                if (double.IsNaN(y)) { prevOk = false; continue; }
                double diff = Math.Abs(y - Y);
                if (diff < bestDiff) { bestDiff = diff; bestP = p; }
                if (prevOk && (prevY - Y) * (y - Y) <= 0)
                {
                    double lo = prevP, hi = p;
                    for (int i = 0; i < 35; i++)
                    {
                        double m = (lo + hi) / 2;
                        double yy = HeightAt(m, angleDeg, X, pxPerUnit, wind);
                        if (double.IsNaN(yy)) { lo = m; continue; }
                        if ((prevY - Y) * (yy - Y) <= 0) hi = m; else lo = m;
                    }
                    return (lo + hi) / 2;
                }
                prevP = p; prevY = y; prevOk = true;
            }
            // 没有任何穿越点、且最接近的过点高度也差 >1 距 → 认为这个角度根本打不到
            if (double.IsNaN(bestP) || bestDiff > pxPerUnit) return double.NaN;
            return bestP;
        }

        // 1 距 = 一屏宽度 / 10 世界像素（小窗 1000px → 100，大窗 1600px → 160）
        public const double DefaultPxPerUnit = 100.0;

        /// <summary>高差力度修正：同一角度下，打(有高差的点) 与 打平地 所需力度之差</summary>
        public static double PowerDelta(double dist, double height, double angleDeg,
                                        double pxPerUnit = DefaultPxPerUnit)
        {
            if (Math.Abs(height) < 0.05) return 0;
            // 风力表格一次要算 51 行，同一 (距离/高差/角度) 的修正完全相同 → 记忆化
            string key = Math.Round(dist, 3) + "|" + Math.Round(height, 3) + "|"
                       + Math.Round(angleDeg, 2) + "|" + Math.Round(pxPerUnit, 1);
            double cached;
            lock (_deltaCache)
                if (_deltaCache.TryGetValue(key, out cached)) return cached;

            double p1 = RequiredPower(dist, height, angleDeg, pxPerUnit);
            double p0 = RequiredPower(dist, 0, angleDeg, pxPerUnit);
            double d = (double.IsNaN(p1) || double.IsNaN(p0)) ? 0 : p1 - p0;
            if (Math.Abs(d) > 95) d = 0;   // 极端值不可信（角度本身够不到）

            lock (_deltaCache)
            {
                if (_deltaCache.Count > 512) _deltaCache.Clear();
                _deltaCache[key] = d;
            }
            return d;
        }

        static readonly System.Collections.Generic.Dictionary<string, double> _deltaCache =
            new System.Collections.Generic.Dictionary<string, double>();

        /// <summary>
        /// 在 baseAngle 附近找一个「所需力度不超过 maxPower」的角度（优先往低角度找，
        /// 低角度弹道更平、所需力度更小）。打低处返回原角度，找不到返回 NaN。
        /// </summary>
        public static double FindReachableAngle(double dist, double height, double baseAngle,
                                                double maxPower, double pxPerUnit = DefaultPxPerUnit,
                                                double wind = 0)
        {
            for (int step = 0; step <= 15; step++)
            {
                double a1 = baseAngle - step;
                if (a1 >= 5)
                {
                    double r1 = RequiredPower(dist, height, a1, pxPerUnit, wind);
                    if (!double.IsNaN(r1) && r1 <= maxPower) return a1;
                }
                if (step == 0) continue;
                double a2 = baseAngle + step;
                if (a2 <= 89)
                {
                    double r2 = RequiredPower(dist, height, a2, pxPerUnit, wind);
                    if (!double.IsNaN(r2) && r2 <= maxPower) return a2;
                }
            }
            return double.NaN;
        }

    }
}
