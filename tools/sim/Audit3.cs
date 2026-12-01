// 高差 + 风：各打法全网格模拟校验（用带风弹道）
using System;

class Audit3
{
    static void Main()
    {
        double[] dists = { 4, 6, 8, 10, 12, 15, 18 };
        double[] heights = { -5, 0, 5, 10 };
        double[] winds = { -4, -2, 0, 2, 4 };

        foreach (var style in DDTDesktop.DdtFormula.Styles)
        {
            if (style == "反高抛") continue;
            double worst = 0; string worstAt = "";
            int n = 0, ok = 0;
            foreach (var d in dists)
                foreach (var h in heights)
                    foreach (var w in winds)
                    {
                        if (!DDTDesktop.DdtFormula.CanReach(style, d, h, 100)) continue;
                        var r0 = DDTDesktop.DdtFormula.Suggest(style, d, w, h, 100);
                        if (r0.Unreachable) { n++; continue; }   // 连调角度都 >100 力：不计入偏差
                        n++;
                        var r = r0;
                        double err;
                        if (h <= 0.01)
                        {
                            double l = DDTDesktop.DdtTrajectory.RangeAt(r.Power, r.Angle, h, 100, w);
                            err = double.IsNaN(l) ? double.NaN : l - d;
                        }
                        else
                        {
                            double y = DDTDesktop.DdtTrajectory.HeightAt(r.Power, r.Angle, d * 100.0, 100, w);
                            err = double.IsNaN(y) ? double.NaN : y / 100.0 - h;
                        }
                        if (double.IsNaN(err)) { worstAt = string.Format("距{0} 高差{1:+0;-0} 风{2:+0;-0} 模拟失败", d, h, w); worst = 999; continue; }
                        if (Math.Abs(err) < 0.5) ok++;
                        if (Math.Abs(err) > Math.Abs(worst))
                        {
                            worst = err;
                            worstAt = string.Format("距{0} 高差{1:+0;-0} 风{2:+0;-0} => {3}°/{4:0.0}力 偏差{5:+0.00;-0.00}",
                                d, h, w, r.Angle, r.Power, err);
                        }
                    }
            Console.WriteLine(string.Format("{0,-4} 用例{1,3}  |偏差|<=0.5: {2,3}  最大偏差 {3,7}  ({4})",
                style, n, ok, Math.Abs(worst) >= 999 ? "模拟失败" : worst.ToString("+0.00;-0.00"), worstAt));
        }
    }
}
