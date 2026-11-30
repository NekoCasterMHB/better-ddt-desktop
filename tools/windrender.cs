// 干净模板实验：按源码 WindMgr.CreateVane 的规格渲染数字，和真机截图抽出的字形比对
//   规格：18x32 画布、Arial Italic 17f、填充色(调色板) + 黑描边、随机 ±1° 旋转
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.IO;

static class WindRenderTest
{
    const int GH = 30;

    // ---------- 与 WindOcr 一致的判据 ----------
    static int Lum(Color c) { return (c.R * 299 + c.G * 587 + c.B * 114) / 1000; }
    static int Sat(Color c) { return Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)); }
    static bool OutlineStrict(Color c) { return Lum(c) < 70 && Sat(c) <= 18; }
    static bool Fill(Color c) { if (Sat(c) < 100) return false; return !(c.B > c.R + 6 && c.B > c.G + 6); }
    static bool Body(Color c) { return OutlineStrict(c) || Fill(c); }

    /// <summary>按源码规格渲染一位数字，返回 18x32 的位图</summary>
    static Bitmap Render(char ch, Color fill, float angle, float em, float penW)
    {
        var bmp = new Bitmap(18, 32, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.FromArgb(0, 0, 0));   // 背景黑（游戏里字是叠在箭头上的，这里只看形状）
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            using (var family = new FontFamily("Arial"))
            using (var path = new GraphicsPath())
            {
                var fmt = StringFormat.GenericTypographic;
                fmt.Alignment = StringAlignment.Center;
                fmt.LineAlignment = StringAlignment.Center;
                path.AddString(ch.ToString(), family, (int)FontStyle.Italic, em, new PointF(0, 0), fmt);
                var b = path.GetBounds();
                using (var m = new Matrix())
                {
                    m.Translate(9f - b.X - b.Width / 2f, 16f - b.Y - b.Height / 2f);
                    path.Transform(m);
                }
                if (Math.Abs(angle) > 0.01)
                    using (var m2 = new Matrix()) { m2.RotateAt(angle, new PointF(9, 16)); path.Transform(m2); }

                using (var br = new SolidBrush(fill)) g.FillPath(br, path);
                using (var pen = new Pen(Color.Black, penW)) { pen.LineJoin = LineJoin.Round; g.DrawPath(pen, path); }
            }
        }
        return bmp;
    }

    /// <summary>取"字身"掩膜（描边∪填充），按 bbox 归一化到 GH 高</summary>
    static bool[] Mask(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var m = new bool[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) m[y * w + x] = Body(bmp.GetPixel(x, y));
        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (m[y * w + x]) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        if (x1 < 0) return null;
        var src = new Bitmap(x1 - x0 + 1, y1 - y0 + 1, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(src))
        {
            g.Clear(Color.White);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++) if (m[y * w + x]) src.SetPixel(x - x0, y - y0, Color.Black);
        }
        int gw = Math.Max(1, (int)Math.Round((double)src.Width * GH / src.Height));
        using (var dst = new Bitmap(gw, GH, PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(dst)) { g.Clear(Color.White); g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(src, 0, 0, gw, GH); }
            var r = new bool[gw * GH];
            for (int y = 0; y < GH; y++)
                for (int x = 0; x < gw; x++) r[y * gw + x] = Lum(dst.GetPixel(x, y)) < 128;
            return r;
        }
    }

    static bool[] Shift(bool[] m, int gw, int gh, int sx, int sy)
    {
        var r = new bool[gw * gh];
        for (int y = 0; y < gh; y++)
            for (int x = 0; x < gw; x++)
                if (m[y * gw + x])
                {
                    int nx = x + sx, ny = y + sy;
                    if (nx >= 0 && ny >= 0 && nx < gw && ny < gh) r[ny * gw + nx] = true;
                }
        return r;
    }

    static float[] DistMap(bool[] m, int gw, int gh, float cap)
    {
        var dt = new float[gw * gh];
        var ink = new List<int>();
        for (int i = 0; i < m.Length; i++) if (m[i]) ink.Add(i);
        for (int y = 0; y < gh; y++)
            for (int x = 0; x < gw; x++)
            {
                float best = cap;
                foreach (var i2 in ink)
                {
                    int ix = i2 % gw, iy = i2 / gw;
                    int dx = ix - x, dy = iy - y;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d < best) { best = d; if (d == 0) break; }
                }
                dt[y * gw + x] = best;
            }
        return dt;
    }

    static double Chamfer(bool[] a, bool[] b, int bGw, float[] bDT, float cap)
    {
        int aw = a.Length / GH, bw = bGw;
        double d1 = 0, d2 = 0; int n1 = 0, n2 = 0;
        for (int y = 0; y < GH; y++)
            for (int x = 0; x < aw; x++)
                if (a[y * aw + x]) { d1 += bDT[y * bw + Math.Min(x, bw - 1)]; n1++; }
        var aDT = DistMap(a, aw, GH, cap);
        for (int y = 0; y < GH; y++)
            for (int x = 0; x < bw; x++)
                if (b[y * bw + x]) { d2 += aDT[y * aw + Math.Min(x, aw - 1)]; n2++; }
        if (n1 == 0 || n2 == 0) return 99;
        return d1 / n1 + d2 / n2;
    }

    static void Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var palette = new[] { Color.Magenta, Color.Orange, Color.Cyan, Color.LimeGreen };
        var ems = new[] { 17f, 20f };
        var pens = new[] { 1.5f, 2.5f };

        // 1) 生成干净模板并出图
        var tpls = new List<Tuple<char, bool[], int, float[]>>();
        var sheet = new Bitmap(18 * 10 * 3, 32 * ems.Length);
        using (var sg = Graphics.FromImage(sheet)) sg.Clear(Color.DimGray);
        int row = 0;
        for (int pi = 0; pi < palette.Length; pi++)
            foreach (var em in ems)
                foreach (var pen in pens)
                {
                    foreach (var ch in "0123456789")
                    {
                        foreach (var ang in new[] { -1f, 0f, 1f })
                        {
                            var bmp = Render(ch, palette[pi], ang, em, pen);
                            if (ang == 0f && pen == pens[1])
                            {
                                using (var sg = Graphics.FromImage(sheet)) sg.DrawImage(bmp, Array.IndexOf("0123456789".ToCharArray(), ch) * 18, (row % 8) * 32, 18, 32);
                            }
                            var m = Mask(bmp);
                            if (m != null) tpls.Add(Tuple.Create(ch, m, m.Length / GH, DistMap(m, m.Length / GH, GH, 8f)));
                            bmp.Dispose();
                        }
                    }
                    row++;
                }
        sheet.Save(@"D:\workspace\DDTDesktop\dist\build\clean_tpls.png", ImageFormat.Png);
        Console.WriteLine("干净模板 " + tpls.Count + " 个，样式表已存 clean_tpls.png");

        // 2) 抽真机字形（带标注），看干净模板能不能直接认对
        int ok = 0, total = 0;
        foreach (var a in args)
        {
            int eq = a.LastIndexOf('=');
            if (eq < 0) continue;
            string path = a.Substring(0, eq), val = a.Substring(eq + 1);
            using (var bmp = new Bitmap(path))
            {
                var g = DDTDesktop.WindOcr.Extract(bmp);
                if (g.Left == null) { Console.WriteLine(Path.GetFileName(path) + " 抽取失败"); continue; }
                for (int side = 0; side < 2; side++)
                {
                    var glyph = side == 0 ? g.Left : g.Right;
                    char truth = val[side == 0 ? 0 : 2];
                    int aw = glyph.Length / GH;
                    var best = new Dictionary<char, double>();
                    for (int sy = -2; sy <= 2; sy++)
                        for (int sx = -2; sx <= 2; sx++)
                        {
                            var aa = Shift(glyph, aw, GH, sx, sy);
                            foreach (var t in tpls)
                            {
                                double sc = Chamfer(aa, t.Item2, t.Item3, t.Item4, 8f);
                                double prev;
                                if (!best.TryGetValue(t.Item1, out prev) || sc < prev) best[t.Item1] = sc;
                            }
                        }
                    var asc = best.OrderBy(kv => kv.Value).ToList();
                    bool hit = asc[0].Key == truth;
                    total++; if (hit) ok++;
                    Console.WriteLine("{0} [{1}] 真值 {2} → {3} {4}  ({5:0.00} / 次优 {6}={7:0.00})",
                        Path.GetFileName(path), side == 0 ? "左" : "右", truth, asc[0].Key, hit ? "OK" : "×",
                        asc[0].Value, asc[1].Key, asc[1].Value);
                }
            }
        }
        Console.WriteLine("干净模板准确率 {0}/{1}", ok, total);
    }
}
