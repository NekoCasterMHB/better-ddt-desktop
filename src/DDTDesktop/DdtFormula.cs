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
        public static readonly string[] Styles =
        {
            "20度", "30度", "50度", "65度", "高抛", "半抛", "小抛", "反高抛"
        };

        // 各角度打法的力度表（1~20 距）
        //   T30/T65 采用社区通行表（Mikasa1997/ddtCalculator 等多个来源一致）
        static readonly double[] T20 = { 10, 19, 25, 30, 36, 40, 44, 48, 51, 54, 57, 60, 63, 66, 69, 72, 74, 76, 78, 80 };
        static readonly double[] T30 = { 14, 20, 25, 29, 32, 36, 39, 42, 45, 48, 50, 53, 55, 58, 60, 63, 65, 67, 69, 71 };
        static readonly double[] T50 = { 14.1, 20.1, 24.8, 28.8, 32.5, 35.9, 39.0, 42.0, 44.9, 48.3, 50.5, 53.0, 55.5, 58.0, 60.5, 63.0, 65.5, 68.0, 70.0, 72.5 };
        static readonly double[] T65 = { 13, 21, 27, 32, 37, 41, 45, 49, 53, 56, 59.5, 63, 66, 69, 72, 75, 78, 81, 83.5, 86.5 };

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
        public static ShotAdvice Suggest(string style, double dist, double wind, double height)
        {
            var a = new ShotAdvice();
            if (dist < 0) dist = 0;
            a.EffectiveDistance = dist;

            switch (style)
            {
                case "20度":
                    a.Angle = 20;
                    a.Power = Table(T20, dist);
                    a.Note = "20 度打法几乎不吃风，力度按距离查表";
                    break;

                case "30度":
                    // 社区通行打法：定角变力——角度恒 30，风力直接折算成力度（顺风减、逆风加）
                    a.Angle = 30;
                    a.EffectiveDistance = dist + height;
                    a.Power = Table(T30, a.EffectiveDistance) - wind;
                    a.Note = "30 度：定角变力，力度 = 表值 − 风力（顺风减、逆风加），高差折算成屏距";
                    break;

                case "50度":
                    a.Angle = 50 + wind * 2;
                    a.EffectiveDistance = dist + height;
                    a.Power = Table(T50, a.EffectiveDistance) + WindFractionPower(wind, 2, wind > 0, 5);
                    a.Note = "50 度：角度 = 50 + 风力×2，余数风按 0.2风=1力 修正力度";
                    break;

                case "65度":
                    a.Angle = 65 + wind * 2.3;   // 65度对风更敏感，系数 1.15×2
                    a.EffectiveDistance = dist + height;
                    a.Power = Table(T65, a.EffectiveDistance) + WindFractionPower(wind, 2.3, wind > 0, 5);
                    a.Note = "65 度：角度 = 65 + 风力×2.3，余数风按 0.2风=1力 修正；低打高 +高差";
                    break;

                case "高抛":
                    a.Angle = 90 - dist - height / 2 + wind * 2;
                    a.Power = 95 + WindFractionPower(wind, 2, wind > 0, 10);
                    a.Note = "高抛：90 − 屏距 − 高差/2 + 风力×2，力度 95；余数风按 0.1风=1力 修正";
                    break;

                case "半抛":
                    a.Angle = 90 - dist * 2 - height / 2 + wind * 2;
                    a.Power = 60 + WindFractionPower(wind, 2, wind > 0, 10);
                    a.Note = "半抛：90 − 屏距×2 − 高差/2 + 风力×2，力度 60；余数风按 0.1风=1力 修正";
                    break;

                case "小抛":
                    a.Angle = 90 - dist + wind * 2;
                    a.Power = 41 + WindFractionPower(wind, 2, wind > 0, 10);
                    a.Note = "小抛：90 − 屏距 + 风力×2，力度 41；余数风按 0.1风=1力 修正（适合 5 距内）";
                    break;

                case "反高抛":
                    a.Angle = 90 + dist + wind * 2;
                    a.Power = 92;
                    a.Note = "反高抛（背对目标）：90 + 屏距 + 风力×2，力度 92";
                    break;

                default:
                    a.Angle = 65 + wind * 2;
                    a.EffectiveDistance = dist + height;
                    a.Power = Table(T65, a.EffectiveDistance);
                    a.Note = "默认按 65 度打法";
                    break;
            }

            if (a.Angle > 89) a.Angle = 89;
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
        public static ShotAdvice SuggestCustom(double angle, double dist, double wind, double height)
        {
            var a = new ShotAdvice();
            bool reverse = angle > 90;
            double eff = reverse ? 180 - angle : angle;
            double d = dist + height;               // 低打高 → 折算距离变大
            a.EffectiveDistance = d;
            if (eff < 5) eff = 5;
            if (eff > 89) eff = 89;
            double denom = Math.Max(1, 90 - eff);
            a.Angle = angle;
            a.Power = 60 + 70 * (d / denom - 0.5);
            if (a.Power > 100) a.Power = 100;
            if (a.Power < 5) a.Power = 5;
            a.Note = (reverse ? "反向抛（角度 > 90，按 180−角度 计算）；" : "")
                   + "自定义角度：风力请按 ±风力×2 自行修正角度";
            return a;
        }

        /// <summary>距离超出 1 屏时的提示</summary>
        public static string Warn(double dist)
        {
            if (dist > 10) return "超过 1 屏：高抛类需按屏差修正（每多 1 屏角度约 −1）";
            return "";
        }
    }
}
