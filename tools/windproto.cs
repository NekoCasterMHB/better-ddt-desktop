// 风力原型库生成器：直接调用 WindOcr.Extract，保证原型与线上抽取完全一致。
// 用法: windproto --gen <png=标注> [png=标注...]   (标注形如 0.7)
using System;
using System.Drawing;
using System.IO;
using System.Text;

static class WindProtoGen
{
    static string Base64Pack(bool[] m)
    {
        var bits = new byte[(m.Length + 7) / 8];
        for (int i = 0; i < m.Length; i++) if (m[i]) bits[i >> 3] |= (byte)(1 << (i & 7));
        return Convert.ToBase64String(bits);
    }

    static void Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length < 2 || args[0] != "--gen")
        {
            Console.WriteLine("用法: windproto --gen <png=标注> [png=标注...]");
            return;
        }
        var sb = new StringBuilder();
        sb.AppendLine("// 自动生成：风力数字原型库（来自真实截图，勿手改；用 tools/windproto.cs 重建）");
        sb.AppendLine("namespace DDTDesktop");
        sb.AppendLine("{");
        sb.AppendLine("    static class WindTemplates");
        sb.AppendLine("    {");
        sb.AppendLine("        public const int GH = 30;");
        sb.AppendLine("        // 每项：\"数字:宽:base64(位图)\"");
        sb.AppendLine("        public static readonly string[] Data = new string[]");
        sb.AppendLine("        {");
        int n = 0;
        for (int a = 1; a < args.Length; a++)
        {
            int eq = args[a].LastIndexOf('=');
            if (eq < 0) continue;
            string path = args[a].Substring(0, eq), val = args[a].Substring(eq + 1);
            using (var bmp = new Bitmap(path))
            {
                var g = DDTDesktop.WindOcr.Extract(bmp);
                if (g.Left == null || g.Right == null) { Console.WriteLine("跳过 " + Path.GetFileName(path) + "（" + g.Debug + "）"); continue; }
                int gwL = g.Left.Length / DDTDesktop.WindTemplates.GH;
                int gwR = g.Right.Length / DDTDesktop.WindTemplates.GH;
                sb.AppendLine("            \"" + val[0] + ":" + gwL + ":" + Base64Pack(g.Left) + "\",");
                sb.AppendLine("            \"" + val[2] + ":" + gwR + ":" + Base64Pack(g.Right) + "\",");
                n += 2;
                Console.WriteLine("{0} = {1}  ({2})", Path.GetFileName(path), val, g.Debug);
            }
        }
        sb.AppendLine("        };");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        File.WriteAllText(@"D:\workspace\DDTDesktop\src\DDTDesktop\WindTemplates.cs", sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine("已生成 " + n + " 个原型");
    }
}
