// 打法模拟测试：用「源码结构 + 标定常数」的弹道模拟，检验各打法给出的角度/力度在目标 x 处的高度误差
using System;

class SimTest
{
    static int _bad;

    static void Check(string style, double dist, double height)
    {
        bool reach = DDTDesktop.DdtFormula.CanReach(style, dist, height, 100);
        var r = DDTDesktop.DdtFormula.Suggest(style, dist, 0, height, 100);
        // 打低处/平地：用落点距离比较；打高处：看弹道经过目标 x 时的高度（上升段过点）
        double err;
        if (height <= 0.01)
        {
            double land = DDTDesktop.DdtTrajectory.RangeAt(r.Power, r.Angle, height, 100);
            err = double.IsNaN(land) ? double.NaN : land - dist;
        }
        else
        {
            double yy = DDTDesktop.DdtTrajectory.HeightAt(r.Power, r.Angle, dist * 100.0, 100);
            err = double.IsNaN(yy) ? double.NaN : yy / 100.0 - height;
        }
        string line;
        if (!reach)
        {
            line = string.Format("{0,-4} 距{1,5:0.0} 高差{2,5:+0.0;-0.0;0.0} => 打不到（{3}°/ {4:0.0}力）", style, dist, height, r.Angle, r.Power);
        }
        else
        {
            bool bad = double.IsNaN(err) || Math.Abs(err) > 0.4;
            if (bad) _bad++;
            line = string.Format("{0,-4} 距{1,5:0.0} 高差{2,5:+0.0;-0.0;0.0} => {3,3}°/{4,5:0.0}力  偏差{5,6:+0.00;-0.00} 距{6}",
                style, dist, height, r.Angle, r.Power, err, bad ? "  <<<" : "");
        }
        Console.WriteLine(line);
    }

    static void Main()
    {
        string[] styles = { "高抛", "半抛", "65度", "60度", "50度", "40度", "30度", "20度", "75度" };
        foreach (var st in styles)
        {
            Console.WriteLine("==== " + st + " 平地 ====");
            for (double d = 2; d <= 20; d += 1) Check(st, d, 0);
        }
        Console.WriteLine("==== 高差 ====");
        foreach (var st in new[] { "高抛", "半抛", "65度", "60度", "50度", "75度" })
            foreach (var h in new[] { 5.0, 10.0, -5.0, -10.0 })
                for (double d = 2; d <= 18; d += 2) Check(st, d, h);
        Console.WriteLine("超差点数 = " + _bad);
    }
}
