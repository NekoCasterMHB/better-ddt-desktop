// 全局 DPI 缩放：manifest 声明 system DPI 感知，游戏视口（1000×600 / 1600×900）保持物理像素不变，
// 只对非游戏区（标题栏、工作台、对话框、右侧工具列）按系统 DPI 缩放。
//
// 为什么不用 WinForms 的 AutoScaleMode.Dpi：本项目的自绘控件（标签栏、账号卡片、对话框标题）
// 全部用固定像素坐标绘制，WinForms 自动缩放只会改子控件矩形，自绘内容不跟着变，
// 反而会把文字和边框错开。这里统一用 Dpi.S() 参与布局与绘制，行为可预期。
using System;
using System.Drawing;
using System.Windows.Forms;

namespace DDTDesktop
{
    public static class Dpi
    {
        /// <summary>系统 DPI / 96；100% = 1.0，125% = 1.25，150% = 1.5，200% = 2.0</summary>
        public static readonly float Factor = Compute();

        static float Compute()
        {
            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    float f = g.DpiX / 96f;
                    if (f < 1f) return 1f;
                    if (f > 4f) return 4f;
                    return f;
                }
            }
            catch { return 1f; }
        }

        /// <summary>按 DPI 缩放宽/高/坐标（四舍五入到整像素）</summary>
        public static int S(int v) { return (int)Math.Round(v * Factor); }

        public static float SF(float v) { return v * Factor; }

        public static Size Sz(Size s) { return new Size(S(s.Width), S(s.Height)); }

        public static Point Pt(Point p) { return new Point(S(p.X), S(p.Y)); }

        public static Padding Pad(Padding p)
        {
            return new Padding(S(p.Left), S(p.Top), S(p.Right), S(p.Bottom));
        }

        /// <summary>
        /// 递归缩放控件树的位置/大小/边距。字体不缩放：字体按 pt 创建，已经随系统 DPI 放大，
        /// 这里只需要让矩形跟上字号。
        /// </summary>
        public static void Layout(Control root, bool includeSelf)
        {
            if (root == null) return;
            foreach (Control c in root.Controls) Layout(c, true);
            if (!includeSelf || Factor <= 1.001f) return;

            if (root is Form)
            {
                // 窗体只缩客户区，位置交给 StartPosition（缩放 Location 会把居中位置算错）
                var f = (Form)root;
                f.ClientSize = Sz(f.ClientSize);
                return;
            }

            // 停靠填充的大小由父容器算，缩放它没有意义，还可能被 Dock 覆盖
            if (root.Dock != DockStyle.Fill)
            {
                root.Location = Pt(root.Location);
                root.Size = Sz(root.Size);
            }
            root.Padding = Pad(root.Padding);
            root.Margin = Pad(root.Margin);
        }
    }
}
