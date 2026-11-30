// 小地图定位（按真机实测坐标与颜色，两个窗口尺寸通用）
//   1) 面板：从上往下扫到第一条足够长的 #666666 横线 = 顶边；
//            横线长度 = 宽度；从顶边右端往下扫 #666666 = 高度
//   2) 取景框：面板内 #999999 的 1px 线框，取其包围盒 = 一屏（10 距）
//   3) 红/蓝点：辅助标记（点选才是主要交互）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace DDTDesktop
{
    public class MiniMapInfo
    {
        public bool Ok;
        public string Error = "";
        public int ImgW, ImgH;
        public Rectangle Panel;           // 小地图面板
        public Rectangle Roi;             // = Panel（界面裁剪用）
        public int BoxWidth;              // 取景框像素宽（一屏）
        public RectangleF BoxRect;        // 取景框（图像坐标）
        public double PxPerUnit;          // 1 距 = 多少 px
        public PointF Red, Blue;
        public bool HasRed, HasBlue;
        public List<PointF> RedDots = new List<PointF>();    // 全部红队圆点（图像坐标，从左到右）
        public List<PointF> BlueDots = new List<PointF>();   // 全部蓝队圆点（图像坐标，从左到右）

        public PointF RedInRoi { get { return new PointF(Red.X - Roi.X, Red.Y - Roi.Y); } }
        public PointF BlueInRoi { get { return new PointF(Blue.X - Roi.X, Blue.Y - Roi.Y); } }
    }

    public static class ScreenDistanceVision
    {
        const int PanelGray = 102;   // #666666 面板边框
        const int BoxGray = 153;     // #999999 取景框

        public static MiniMapInfo AnalyzeMiniMap(Bitmap bmp)
        {
            var r = new MiniMapInfo();
            if (bmp == null) { r.Error = "没有画面"; return r; }

            int w = bmp.Width, h = bmp.Height;
            r.ImgW = w; r.ImgH = h;

            var px = ReadBgra(bmp);
            if (px == null) { r.Error = "读取像素失败"; return r; }

            Rectangle panel;
            if (!FindPanelByOrigin(px, w, h, out panel) && !FindPanel(px, w, h, out panel))
            {
                r.Error = "没找到小地图面板（#666666 边框）";
                return r;
            }
            r.Panel = panel;
            r.Roi = panel;

            Rectangle box;
            if (!FindBox(px, w, h, panel, out box))
            {
                r.Error = "没找到取景框（#999999 边框）";
                return r;
            }
            r.BoxRect = new RectangleF(box.X, box.Y, box.Width, box.Height);
            r.BoxWidth = box.Width;
            r.PxPerUnit = box.Width / 10.0;
            if (r.PxPerUnit < 3)
            {
                r.Error = "取景框宽度异常：" + box.Width + "px";
                return r;
            }

            r.RedDots = FindDots(px, w, panel, true);
            r.BlueDots = FindDots(px, w, panel, false);
            if (r.RedDots.Count > 0) { r.Red = r.RedDots[0]; r.HasRed = true; }
            if (r.BlueDots.Count > 0) { r.Blue = r.BlueDots[0]; r.HasBlue = true; }

            r.Ok = true;
            return r;
        }

        /// <summary>
        /// 面板定位（用户指定的固定原点法）：
        ///   小窗口（1000×600）原点 = (998, 24)，大窗口（1600×900）原点 = (1298, 174)
        /// 从原点向左水平扫、向下垂直扫 #666666 连续像素，直到断开 → 得到宽高。
        /// 先按截图尺寸判断当前窗口大小再选原点；失败退回全图扫描（FindPanel）。
        /// </summary>
        static bool FindPanelByOrigin(byte[] px, int w, int h, out Rectangle panel)
        {
            panel = Rectangle.Empty;
            Point o = w < 1300 ? new Point(998, 24) : new Point(1298, 174);
            if (o.X >= w || o.Y >= h) return false;

            // 从原点向左水平扫：#666666 连续像素（允许 1px 抗锯齿断点）
            int width = 0, gap = 0;
            for (int x = o.X; x >= 0 && gap <= 1; x--)
            {
                if (IsGray(px, w, x, o.Y, PanelGray)) { gap = 0; width = o.X - x + 1; }
                else gap++;
            }

            // 从原点向下垂直扫
            int height = 0; gap = 0;
            for (int y = o.Y; y < h && gap <= 1; y++)
            {
                if (IsGray(px, w, o.X, y, PanelGray)) { gap = 0; height = y - o.Y + 1; }
                else gap++;
            }

            // 合理性：实测面板约 209×95
            if (width < 150 || width > 300 || height < 50 || height > 150) return false;
            panel = new Rectangle(o.X - width + 1, o.Y, width, height);
            return true;
        }

        /// <summary>面板：第一条足够长的 #666666 横线为顶边，长度即宽度，右端向下扫得高度（兜底方案）</summary>
        static bool FindPanel(byte[] px, int w, int h, out Rectangle panel)
        {
            panel = Rectangle.Empty;
            for (int y = 0; y < (int)(h * 0.55); y++)
            {
                int best = 0, bx = 0, run = 0;
                for (int x = 0; x < w; x++)
                {
                    if (IsGray(px, w, x, y, PanelGray)) { run++; if (run > best) { best = run; bx = x - run + 1; } }
                    else run = 0;
                }
                if (best < 120) continue;          // 实测面板宽 209

                int left = bx, right = bx + best - 1;
                // 右边竖线与顶边横线差 1px（拐角重叠），在 right..right+2 之间取最长的竖线
                int bottom = y;
                for (int xx = right; xx <= Math.Min(w - 1, right + 2); xx++)
                {
                    int b2 = y, gap = 0;
                    for (int yy = y + 1; yy < h; yy++)
                    {
                        if (IsGray(px, w, xx, yy, PanelGray)) { b2 = yy; gap = 0; }
                        else if (++gap > 3) break;
                    }
                    if (b2 > bottom) { bottom = b2; right = xx; }
                }
                if (bottom - y < 55) continue;     // 实测高度 95

                panel = Rectangle.FromLTRB(left, y, right + 1, bottom + 1);
                return true;
            }
            return false;
        }

        /// <summary>取景框：面板范围内 #999999 像素的包围盒</summary>
        static bool FindBox(byte[] px, int w, int h, Rectangle panel, out Rectangle box)
        {
            box = Rectangle.Empty;
            int minX = int.MaxValue, maxX = -1, minY = int.MaxValue, maxY = -1;
            int x0 = Math.Max(0, panel.Left - 24), x1 = Math.Min(w - 1, panel.Right);
            int y0 = Math.Max(0, panel.Top), y1 = Math.Min(h - 1, panel.Bottom);

            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    if (!IsGray(px, w, x, y, BoxGray)) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            if (maxX < 0) return false;

            int bw = maxX - minX + 1, bh = maxY - minY + 1;
            if (bw < 50 || bw > 300 || bh < 30 || bh > 250) return false;
            box = Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
            return true;
        }

        static bool IsGray(byte[] px, int w, int x, int y, int target)
        {
            int p = (y * w + x) * 4;
            int b = px[p], g = px[p + 1], r = px[p + 2];
            int mx = Math.Max(r, Math.Max(g, b));
            int mn = Math.Min(r, Math.Min(g, b));
            return Math.Abs(r - target) <= 10 && Math.Abs(g - target) <= 10 &&
                   Math.Abs(b - target) <= 10 && (mx - mn) <= 8;
        }

        public static double Distance(PointF a, PointF b, double pxPerUnit)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy) / Math.Max(0.001, pxPerUnit);
        }

        /// <summary>高差（距）：目标在地图上方（y 更小）为正，表示低打高</summary>
        public static double Height(PointF fire, PointF target, double pxPerUnit)
        {
            return (fire.Y - target.Y) / Math.Max(0.001, pxPerUnit);
        }

        /// <summary>找出 roi 里所有 red/blue 圆点（连通域，按 X 从左到右排序）</summary>
        static List<PointF> FindDots(byte[] px, int w, Rectangle roi, bool red)
        {
            var result = new List<PointF>();
            int rw = roi.Width, rh = roi.Height;
            var mask = new bool[rw * rh];
            for (int y = 0; y < rh; y++)
                for (int x = 0; x < rw; x++)
                {
                    int p = ((roi.Y + y) * w + (roi.X + x)) * 4;
                    int b = px[p], g = px[p + 1], r = px[p + 2];
                    mask[y * rw + x] = red
                        ? (r > 140 && g < 95 && b < 95)
                        : (b > 120 && r < 95 && g < 115);
                }

            var seen = new bool[mask.Length];
            var stack = new Stack<int>();
            for (int i = 0; i < mask.Length; i++)
            {
                if (!mask[i] || seen[i]) continue;
                int count = 0; double sx = 0, sy = 0;
                int minX = int.MaxValue, maxX = 0, minY = int.MaxValue, maxY = 0;
                stack.Clear(); stack.Push(i); seen[i] = true;
                while (stack.Count > 0)
                {
                    int idx = stack.Pop();
                    int cy = idx / rw, cx = idx % rw;
                    count++; sx += cx; sy += cy;
                    if (cx < minX) minX = cx; if (cx > maxX) maxX = cx;
                    if (cy < minY) minY = cy; if (cy > maxY) maxY = cy;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = cx + dx, ny = cy + dy;
                            if (nx < 0 || ny < 0 || nx >= rw || ny >= rh) continue;
                            int ni = ny * rw + nx;
                            if (mask[ni] && !seen[ni]) { seen[ni] = true; stack.Push(ni); }
                        }
                }
                if (count < 20 || count > 900) continue;
                int bw = maxX - minX + 1, bh = maxY - minY + 1;
                double aspect = (double)bw / Math.Max(1, bh);
                double fill = (double)count / Math.Max(1, bw * bh);
                // 只认圆形：圆 fill≈0.78；倒三角 fill≈0.5、空心环 fill≈0.3，都被排除
                if (fill < 0.62 || aspect < 0.70) continue;

                double cyc = sy / count + roi.Y;
                if (aspect <= 1.45)
                {
                    result.Add(new PointF((float)(sx / count + roi.X), (float)cyc));
                }
                else
                {
                    // 横向粘连的多个圆（如两人站在一起）：按宽高比拆成 n 个
                    int n = (int)Math.Round(aspect);
                    if (n < 2) n = 2;
                    float step = (float)bw / n;
                    for (int k = 0; k < n; k++)
                        result.Add(new PointF((float)(minX + step * (k + 0.5f) + roi.X), (float)cyc));
                }
            }
            result.Sort(delegate (PointF a, PointF b) { return a.X.CompareTo(b.X); });   // 从左到右
            return result;
        }

        static byte[] ReadBgra(Bitmap bmp)
        {
            try
            {
                var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var buf = new byte[bmp.Width * bmp.Height * 4];
                    var row = new byte[data.Stride];
                    for (int y = 0; y < bmp.Height; y++)
                    {
                        System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, data.Stride);
                        Array.Copy(row, 0, buf, y * bmp.Width * 4, bmp.Width * 4);
                    }
                    return buf;
                }
                finally { bmp.UnlockBits(data); }
            }
            catch { return null; }
        }
    }
}
