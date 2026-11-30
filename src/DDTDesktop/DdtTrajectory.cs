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
// 常数标定：数据库里的 MapInfo.Weight / DragIndex、BallInfo.Mass/Weight 拿不到，
// 用源码闭式 + 社区实测表（高抛 90−屏距、力度 95；65 度表）反解出
//   每 1 力 ≈ 10 force、gravAcc ≈ 280、k ≈ 0.005
// 标定误差只影响绝对值，而这里**只用它的"高差增量"**（有高差 vs 无高差之差），
// 平坦部分的绝对值仍然走社区表，两边误差在相减时抵消。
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
        const double ForcePerPower = 10.0;   // 每 1 力对应的初速度（px/s）
        const double GravAcc = 100.0;        // 重力加速度 px/s²
        const double Drag = 0.145;           // k = airResistance*DragIndex/mass
        const double Dt = 0.02;

        /// <summary>给定力度和角度，求弹道在 x=X 处的高度（px，向上为正）；到不了返回 NaN</summary>
        public static double HeightAt(double power, double angleDeg, double X)
        {
            double th = angleDeg * Math.PI / 180.0;
            double x = 0, y = 0;
            double vx = ForcePerPower * power * Math.Cos(th);
            double vy = ForcePerPower * power * Math.Sin(th);
            for (int i = 0; i < 40000; i++)
            {
                vx += (-Drag * vx) * Dt;
                vy += (-GravAcc - Drag * vy) * Dt;
                double px = x, py = y;
                x += vx * Dt; y += vy * Dt;
                if (px <= X && X <= x && x > px)
                    return py + (y - py) * (X - px) / (x - px);
                if (y < -8000) break;      // 允许弹道穿到地平面以下（打低处）
            }
            return double.NaN;
        }

        /// <summary>命中 (dist, height) 所需力度；height>0 = 目标比自己高，单位"距"</summary>
        public static double RequiredPower(double dist, double height, double angleDeg,
                                          double pxPerUnit = DefaultPxPerUnit)
        {
            double X = Math.Max(1, dist * pxPerUnit), Y = height * pxPerUnit;
            double lo = 5, hi = 200;
            for (int i = 0; i < 45; i++)
            {
                double m = (lo + hi) / 2;
                double yy = HeightAt(m, angleDeg, X);
                if (double.IsNaN(yy) || yy < Y) lo = m; else hi = m;
            }
            return (lo + hi) / 2;
        }

        /// <summary>高差力度修正：同一角度下，打(有高差的点) 与 打平地 所需力度之差</summary>
        public static double PowerDelta(double dist, double height, double angleDeg,
                                        double pxPerUnit = DefaultPxPerUnit)
        {
            if (Math.Abs(height) < 0.05) return 0;
            double p1 = RequiredPower(dist, height, angleDeg, pxPerUnit);
            double p0 = RequiredPower(dist, 0, angleDeg, pxPerUnit);
            if (double.IsNaN(p1) || double.IsNaN(p0)) return 0;
            double d = p1 - p0;
            if (Math.Abs(d) > 30) return 0;   // 极端值不可信（角度本身够不到）
            return d;
        }

        // 1 距 = 一屏宽度 / 10 世界像素（小窗 1000px → 100，大窗 1600px → 160）
        public const double DefaultPxPerUnit = 100.0;

    }
}
