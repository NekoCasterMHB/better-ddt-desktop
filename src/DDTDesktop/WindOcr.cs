// 风力自动识别：定位风力控件 → 取左右两个数字的字形 → 与内嵌原型库匹配。
// 原理：游戏把数字渲染成"粗描边 + 彩色填充"的空心斜体字，颜色随调色板变，
// 但字形是确定性的（同一数字两次渲染归一化后距离≈0），所以用真实截图做原型库匹配。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;

namespace DDTDesktop
{
    static class WindOcr
    {
        const int GH = WindTemplates.GH;
        const float Cap = 8f;
        const double AcceptMax = 0.55;     // 绝对距离上限
        const double AcceptMargin = 0.80;  // 最优/次优必须拉开

        public class Result
        {
            public bool Ok;
            public double Wind;
            public bool ArrowLeft;
            public double Dist = 99;
            public string Debug = "";
            public Rectangle Box;
        }

        // ---------- 颜色判定 ----------
        static int Lum(Color c) { return (c.R * 299 + c.G * 587 + c.B * 114) / 1000; }
        static int Sat(Color c) { return Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)); }
        static bool Dark(Color c) { return Lum(c) < 95; }
        // 数字描边：严格版=近黑中性（AA 边不要），宽松版=中性深灰（第二套皮肤描边偏灰）
        static bool OutlineStrict(Color c) { return Lum(c) < 70 && Sat(c) <= 18; }
        static bool OutlineLoose(Color c) { return Lum(c) < 110 && Sat(c) <= 22; }
        // 字身填充：只认"极强的彩色"（洋红/橙/绿那种）；淡粉、暗紫都会误伤，宁可不要
        static bool Fill(Color c)
        {
            if (Sat(c) < 100) return false;
            return !(c.B > c.R + 6 && c.B > c.G + 6);
        }
        static bool BodyStrict(Color c) { return OutlineStrict(c) || Fill(c); }
        static bool BodyLoose(Color c) { return OutlineLoose(c) || Fill(c); }

        // ---------- 连通域 ----------
        class Comp { public int N, X0, Y0, W, H; public List<int> Idx = new List<int>(); }

        static List<Comp> Components(bool[] m, int w, int h)
        {
            var seen = new bool[w * h];
            var list = new List<Comp>();
            for (int i = 0; i < w * h; i++)
            {
                if (seen[i] || !m[i]) continue;
                var st = new Stack<int>(); st.Push(i); seen[i] = true;
                var c = new Comp();
                int mnX = w, mxX = -1, mnY = h, mxY = -1;
                while (st.Count > 0)
                {
                    int idx = st.Pop(); c.N++; c.Idx.Add(idx);
                    int y = idx / w, x = idx % w;
                    if (x < mnX) mnX = x; if (x > mxX) mxX = x;
                    if (y < mnY) mnY = y; if (y > mxY) mxY = y;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                            int ni = ny * w + nx;
                            if (seen[ni] || !m[ni]) continue;
                            seen[ni] = true; st.Push(ni);
                        }
                }
                c.X0 = mnX; c.Y0 = mnY; c.W = mxX - mnX + 1; c.H = mxY - mnY + 1;
                list.Add(c);
            }
            return list;
        }

        // ---------- 找风力控件 ----------
        static Rectangle FindWidget(Bitmap bmp, out bool arrowLeft)
        {
            arrowLeft = false;
            int topH = bmp.Width < 1300 ? 70 : 220;
            int yStart = bmp.Width < 1300 ? 0 : 140;
            var area = new Rectangle(0, yStart, bmp.Width, Math.Min(bmp.Height - yStart, topH - yStart));
            var m = new bool[area.Width * area.Height];
            for (int y = 0; y < area.Height; y++)
                for (int x = 0; x < area.Width; x++) m[y * area.Width + x] = Dark(bmp.GetPixel(area.X + x, area.Y + y));
            var comps = Components(m, area.Width, area.Height);
            foreach (var c in comps) { c.X0 += area.X; c.Y0 += area.Y; }

            Comp best = null; int bestScore = int.MinValue;
            foreach (var c in comps)
            {
                if (c.W < 55 || c.W > 100 || c.H < 32 || c.H > 58) continue;
                int sc = c.N + (c.W >= 60 && c.W <= 80 ? 200 : 0) - Math.Abs(c.H - 41) * 3;
                if (sc > bestScore) { bestScore = sc; best = c; }
            }
            if (best == null) return Rectangle.Empty;

            // 箭头朝向：左右两端 6 列哪边笔画少，尖就在哪边
            int li = 0, ri = 0;
            for (int y = best.Y0; y < best.Y0 + best.H; y++)
            {
                for (int x = best.X0; x < best.X0 + 6; x++) if (Dark(bmp.GetPixel(x, y))) li++;
                for (int x = best.X0 + best.W - 6; x < best.X0 + best.W; x++) if (Dark(bmp.GetPixel(x, y))) ri++;
            }
            arrowLeft = ri > li;   // 右边笔画少 → 尖在左
            return new Rectangle(best.X0, best.Y0, best.W, best.H);
        }

        // ---------- 取窗口掩膜 ----------
        static bool[] WindowMask(Bitmap bmp, Rectangle box, Func<Color, bool> pred, out int w, out int h, out int ox, out int oy)
        {
            int cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2;
            int x0 = Math.Max(0, cx - 38), x1 = Math.Min(bmp.Width, cx + 38);
            int y0 = Math.Max(0, cy - 13), y1 = Math.Min(bmp.Height, cy + 13);
            w = x1 - x0; h = y1 - y0; ox = x0; oy = y0;
            var m = new bool[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) m[y * w + x] = pred(bmp.GetPixel(x0 + x, y0 + y));

            return m;
        }

        class Win { public bool[] M; public int W, H; }

        static Win BoxWindow(bool[] m, int w, int h, int ox, int oy, Rectangle box, int dx0, int dx1)
        {
            int x0 = Math.Max(0, box.X + dx0 - ox), x1 = Math.Min(w, box.X + dx1 - ox);
            int y0 = Math.Max(0, box.Y + 8 - oy), y1 = Math.Min(h, box.Y + 40 - oy);
            int gw = Math.Max(1, x1 - x0), gh = Math.Max(1, y1 - y0);
            var sub = new bool[gw * gh];
            for (int y = 0; y < gh; y++)
                for (int x = 0; x < gw; x++) sub[y * gw + x] = m[(y0 + y) * w + (x0 + x)];
            return new Win { M = sub, W = gw, H = gh };
        }

        // ---------- 归一化 ----------
        static byte[] Normalize(bool[] m, int w, int h, int x0, int y0, int bw, int bh)
        {
            var src = new Bitmap(bw, bh, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(src))
            {
                g.Clear(Color.White);
                for (int y = 0; y < bh; y++)
                    for (int x = 0; x < bw; x++)
                        if (m[(y0 + y) * w + (x0 + x)]) src.SetPixel(x, y, Color.Black);
            }
            int gw = Math.Max(1, (int)Math.Round((double)bw * GH / bh));
            using (var dst = new Bitmap(gw, GH, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(dst))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(src, 0, 0, gw, GH);
                }
                var res = new byte[gw * GH];
                for (int y = 0; y < GH; y++)
                    for (int x = 0; x < gw; x++) res[y * gw + x] = (byte)(Lum(dst.GetPixel(x, y)) < 128 ? 1 : 0);
                return res;
            }
        }

        /// <summary>在窗内按字形特征找一对数字（不依赖控件框精确高度）</summary>
        static bool FindGlyphPair(bool[] m, int w, int h, bool[] fill, int fw, int fh, out bool[] left, out bool[] right)
        {
            left = null; right = null;
            var cand = Components(m, w, h).Where(c => c.N >= 20 && c.H >= 10 && c.H <= 26 && c.W >= 3 && c.W <= 16).ToList();
            if (cand.Count < 2) return false;
            cand.Sort((a, b) => a.X0.CompareTo(b.X0));
            Comp bi = null, bj = null; int best = -1;
            for (int i = 0; i < cand.Count; i++)
                for (int j = i + 1; j < cand.Count; j++)
                {
                    int dx = (cand[j].X0 + cand[j].W / 2) - (cand[i].X0 + cand[i].W / 2);
                    int dy = Math.Abs((cand[j].Y0 + cand[j].H / 2) - (cand[i].Y0 + cand[i].H / 2));
                    if (dx < 14 || dx > 28 || dy > 3) continue;
                    int sc = cand[i].N + cand[j].N;
                    if (sc > best) { best = sc; bi = cand[i]; bj = cand[j]; }
                }
            if (bi == null) return false;
            Func<Comp, bool[]> grab = c =>
            {
                var win = new Win { W = Math.Max(1, c.W + 4), H = Math.Max(1, c.H + 4), M = null };
                int x0 = Math.Max(0, c.X0 - 2), y0 = Math.Max(0, c.Y0 - 2);
                int x1 = Math.Min(w, c.X0 + c.W + 2), y1 = Math.Min(h, c.Y0 + c.H + 2);
                var sub = new bool[(x1 - x0) * (y1 - y0)];
                for (int y = y0; y < y1; y++)
                    for (int x = x0; x < x1; x++) sub[(y - y0) * (x1 - x0) + (x - x0)] = m[y * w + x];
                return NormGlyph(new Win { M = sub, W = x1 - x0, H = y1 - y0 });
            };
            left = grab(bi);
            right = grab(bj);
            return left != null && right != null;
        }

        static bool[] NormGlyph(Win win)
        {
            var all = Components(win.M, win.W, win.H).Where(c => c.N >= 8).ToList();
            if (all.Count == 0) all = Components(win.M, win.W, win.H).Where(c => c.N >= 3).ToList();
            // 字窗内以最大块为字身，只保留与它横向重叠的块（排除箭头斜线等零碎）
            var anchor = all.OrderByDescending(c => c.N).First();
            var comps = all.Where(c => c.X0 < anchor.X0 + anchor.W + 2 && c.X0 + c.W > anchor.X0 - 2).ToList();
            // 丢掉被更大块完全包住的块（数字内孔透出的背景暗色带）
            comps = comps.Where(c => !comps.Any(d => !ReferenceEquals(d, c) && d.N > c.N * 2
                                                     && c.X0 >= d.X0 && c.Y0 >= d.Y0
                                                     && c.X0 + c.W <= d.X0 + d.W && c.Y0 + c.H <= d.Y0 + d.H)).ToList();
            if (comps.Count == 0) return null;
            int x0 = comps.Min(c => c.X0), y0 = comps.Min(c => c.Y0);
            int x1 = comps.Max(c => c.X0 + c.W), y1 = comps.Max(c => c.Y0 + c.H);
            var sub = new bool[win.W * win.H];
            foreach (var c in comps) foreach (var i in c.Idx) sub[i] = true;
            var nb = Normalize(sub, win.W, win.H, x0, y0, x1 - x0, y1 - y0);
            var r = new bool[nb.Length];
            for (int i = 0; i < nb.Length; i++) r[i] = nb[i] == 1;
            return r;
        }

        // ---------- 匹配 ----------
        class Proto { public char D; public bool[] M; public int Gw; public float[] DT; }

        static List<Proto> _bank;
        static readonly object _lock = new object();

        static List<Proto> Bank()
        {
            lock (_lock)
            {
                if (_bank != null) return _bank;
                _bank = new List<Proto>();
                foreach (var s in WindTemplates.Data)
                {
                    var parts = s.Split(':');
                    char d = parts[0][0];
                    int gw = int.Parse(parts[1]);
                    var bits = Convert.FromBase64String(parts[2]);
                    var m = new bool[gw * GH];
                    for (int i = 0; i < m.Length; i++) m[i] = (bits[i >> 3] & (1 << (i & 7))) != 0;
                    // 预生成几种倾角，兼容被整体斜着画的情况
                    // 笔画粗细变体：细描边原型也能匹配粗描边的皮肤
                    foreach (var stroke in new[] { m, Dilate1(m, gw, GH), Erode1(m, gw, GH) })
                    {
                        if (stroke == null) continue;
                        foreach (var deg in new[] { -14.0, -7.0, 0.0, 7.0, 14.0 })
                        {
                            var mm = deg == 0 ? stroke : RotateMask(stroke, gw, GH, deg);
                            _bank.Add(new Proto { D = d, M = mm, Gw = gw, DT = DistMap(mm, gw, GH, Cap) });
                        }
                    }
                }
                return _bank;
            }
        }

        static bool[] Dilate1(bool[] m, int gw, int gh)
        {
            var r = new bool[gw * gh];
            for (int y = 0; y < gh; y++)
                for (int x = 0; x < gw; x++)
                    if (m[y * gw + x])
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = x + dx, ny = y + dy;
                                if (nx >= 0 && ny >= 0 && nx < gw && ny < gh) r[ny * gw + nx] = true;
                            }
            return r;
        }

        static bool[] Erode1(bool[] m, int gw, int gh)
        {
            var r = new bool[gw * gh];
            for (int y = 0; y < gh; y++)
                for (int x = 0; x < gw; x++)
                    if (m[y * gw + x])
                    {
                        bool ok = true;
                        for (int dy = -1; dy <= 1 && ok; dy++)
                            for (int dx = -1; dx <= 1 && ok; dx++)
                            {
                                int nx = x + dx, ny = y + dy;
                                if (nx < 0 || ny < 0 || nx >= gw || ny >= gh || !m[ny * gw + nx]) ok = false;
                            }
                        r[y * gw + x] = ok;
                    }
            int n = 0; foreach (var v in r) if (v) n++;
            return n >= 12 ? r : null;   // 太细就不要了
        }

        static bool[] RotateMask(bool[] m, int gw, int gh, double deg)
        {
            var r = new bool[gw * gh];
            double rad = deg * Math.PI / 180.0;
            double cos = Math.Cos(rad), sin = Math.Sin(rad);
            double cx = (gw - 1) / 2.0, cy = (gh - 1) / 2.0;
            for (int y = 0; y < gh; y++)
                for (int x = 0; x < gw; x++)
                {
                    double dx = x - cx, dy = y - cy;
                    int sx = (int)Math.Round(cx + dx * cos + dy * sin);
                    int sy = (int)Math.Round(cy - dx * sin + dy * cos);
                    if (sx >= 0 && sy >= 0 && sx < gw && sy < gh) r[y * gw + x] = m[sy * gw + sx];
                }
            return r;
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
                        float dd = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (dd < best) { best = dd; if (dd == 0) break; }
                    }
                    dt[y * gw + x] = best;
                }
            return dt;
        }

        static double Chamfer(bool[] a, int aw, bool[] b, int bw, float[] bDT, float[] aDT, int gh, float cap)
        {
            int n1 = 0, n2 = 0;
            double d1 = 0, d2 = 0;
            for (int y = 0; y < gh; y++)
                for (int x = 0; x < aw; x++)
                    if (a[y * aw + x]) { d1 += bDT[y * bw + Math.Min(x, bw - 1)]; n1++; }
            for (int y = 0; y < gh; y++)
                for (int x = 0; x < bw; x++)
                    if (b[y * bw + x]) { d2 += aDT[y * aw + Math.Min(x, aw - 1)]; n2++; }
            if (n1 == 0 || n2 == 0) return 99;
            return d1 / n1 + d2 / n2;
        }

        /// <summary>返回按距离升序的 (数字, 距离)</summary>
        static List<KeyValuePair<char, double>> Match(bool[] glyph, List<Proto> bank)
        {
            int aw = glyph.Length / GH;
            var best = new Dictionary<char, double>();
            for (int sy = -2; sy <= 2; sy++)
                for (int sx = -2; sx <= 2; sx++)
                {
                    var a = Shift(glyph, aw, GH, sx, sy);
                    var aDT = DistMap(a, aw, GH, Cap);
                    foreach (var p in bank)
                    {
                        double sc = Chamfer(a, aw, p.M, p.Gw, p.DT, aDT, GH, Cap);
                        double prev;
                        if (!best.TryGetValue(p.D, out prev) || sc < prev) best[p.D] = sc;
                    }
                }
            return best.OrderBy(kv => kv.Value).ToList();
        }

        /// <summary>抽字形的结果（原型库生成器也用这个，保证与识别完全一致）</summary>
        public class Glyphs
        {
            public bool[] Left, Right;
            public Rectangle Box;
            public bool ArrowLeft;
            public string Debug = "";
        }

        /// <summary>只做"定位控件 + 抽两个数字字形"，不查原型库</summary>
        public static Glyphs Extract(Bitmap bmp)
        {
            var g = new Glyphs();
            bool arrowLeft;
            var box = FindWidget(bmp, out arrowLeft);
            g.Box = box; g.ArrowLeft = arrowLeft;
            if (box.IsEmpty) { g.Debug = "未找到风力控件"; return g; }

            // 严格描边优先；墨量不足时换宽松描边（第二套皮肤描边偏灰）
            foreach (var pred in new Func<Color, bool>[] { BodyStrict, BodyLoose })
            {
                int w, h, ox, oy, wf, hf, ofx, ofy;
                var body = WindowMask(bmp, box, pred, out w, out h, out ox, out oy);
                var fill = WindowMask(bmp, box, Fill, out wf, out hf, out ofx, out ofy);
                bool[] l2 = null, r2 = null;
                if (FindGlyphPair(body, w, h, fill, wf, hf, out l2, out r2))
                {
                    int ink = 0;
                    foreach (var v in l2) if (v) ink++;
                    foreach (var v in r2) if (v) ink++;
                    if (ink >= 40) { g.Left = l2; g.Right = r2; g.Debug = "配对"; return g; }
                }
                // 老布局兜底：固定偏移
                var b3 = BoxWindow(body, w, h, ox, oy, box, 8, 28);
                var r3 = BoxWindow(body, w, h, ox, oy, box, 35, 56);
                var gl = NormGlyph(b3); var gr = NormGlyph(r3);
                if (gl != null && gr != null) { g.Left = gl; g.Right = gr; g.Debug = "固定偏移"; }
            }
            if (g.Left == null || g.Right == null) g.Debug = "字窗为空";
            return g;
        }

        /// <summary>识别一帧风力。失败时 Ok=false，调用方保留原值。</summary>
        public static Result Read(Bitmap bmp)
        {
            var res = new Result();
            var g = Extract(bmp);
            res.Box = g.Box;
            res.ArrowLeft = g.ArrowLeft;
            if (g.Box.IsEmpty) { res.Debug = g.Debug; return res; }
            if (g.Left == null || g.Right == null) { res.Debug = g.Debug; return res; }

            var bank = Bank();
            var lr = Match(g.Left, bank);
            var rr = Match(g.Right, bank);

            bool lOk = lr.Count > 1 && lr[0].Value < AcceptMax && lr[0].Value < lr[1].Value * AcceptMargin;
            bool rOk = rr.Count > 1 && rr[0].Value < AcceptMax && rr[0].Value < rr[1].Value * AcceptMargin;
            res.Debug = string.Format("左 {0}={1:0.00} 右 {2}={3:0.00} 箭头{4}",
                lr[0].Key, lr[0].Value, rr[0].Key, rr[0].Value, g.ArrowLeft ? "左" : "右");
            res.Dist = Math.Max(lr[0].Value, rr[0].Value);

            if (!lOk || !rOk) return res;
            res.Ok = true;
            res.Wind = (lr[0].Key - '0') + (rr[0].Key - '0') / 10.0;
            return res;
        }
    }
}
