// 全局放大：默认跟随显示器 DPI，设置里可手动覆盖（Settings.UiScalePercent，0=跟随系统；
// 设置页显示为「游戏界面放大」）。窗口物理尺寸 = 逻辑 1000×600 / 1600×900 × 该倍率，
// CEF 的 device scale factor 取同一倍率（Flash 按 1 物理像素 = 1 屏幕像素渲染，最清晰），
// 页面 zoom 只补"屏幕放不下被等比压小"的差额。非游戏区（标题栏、工作台、对话框、右侧工具列）按 Dpi.S() 缩放。
//
// 为什么不用 WinForms 的 AutoScaleMode.Dpi：本项目的自绘控件（标签栏、账号卡片、对话框标题）
// 全部用固定像素坐标绘制，WinForms 自动缩放只会改子控件矩形，自绘内容不跟着变，
// 反而会把文字和边框错开。这里统一用 Dpi.S() 参与布局与绘制，行为可预期。
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DDTDesktop
{
    public static class Dpi
    {
        static float _factor = -1f;
        static float _env = -1f;
        static float _sysFactor = -1f;

        /// <summary>调试用强制缩放（DDT_DPI_SCALE=1.5），0 表示未设置</summary>
        public static float DebugScale
        {
            get
            {
                if (_env < 0f)
                {
                    _env = 0f;
                    try
                    {
                        string dbg = Environment.GetEnvironmentVariable("DDT_DPI_SCALE");
                        float f;
                        if (!string.IsNullOrEmpty(dbg) &&
                            float.TryParse(dbg, System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out f))
                        {
                            if (f < 1f) f = 1f;
                            if (f > 4f) f = 4f;
                            _env = f;
                        }
                    }
                    catch { }
                }
                return _env;
            }
        }

        /// <summary>
        /// 显示器实际缩放 / 96；100% = 1.0，125% = 1.25。字体点值由 GDI 按它绘制，
        /// 手动缩放时要用它换算字号（见 FontScale）。
        /// </summary>
        public static float SystemFactor
        {
            get
            {
                if (_sysFactor < 0f) _sysFactor = Compute();
                return _sysFactor;
            }
        }

        /// <summary>设置里的手动缩放百分比；0 = 跟随系统</summary>
        static int ManualPercent
        {
            get
            {
                try { return Settings.Current.UiScalePercent; }
                catch { return 0; }
            }
        }

        /// <summary>
        /// 启动时传给 CEF 的 --force-device-scale-factor（必须在 Cef.Initialize 前定值），
        /// 取「游戏界面放大」倍率（见 Program.Run）。页面按这个比例真实渲染，
        /// CSS 视口 = 物理尺寸 / CefDeviceScale，页面 zoom 只补屏幕放不下时的差额，
        /// 见 GamePanel.SetZoom。调试用 DDT_CEF_DSF=0 可回到全部靠 page zoom 的老行为。
        /// </summary>
        public static float CefDeviceScale = 1f;

        static float Clamp(float f)
        {
            if (f < 0.5f) return 0.5f;
            if (f > 3f) return 3f;
            return f;
        }

        static float Effective()
        {
            // 调试环境变量优先级最高，方便不改设置复现缩放问题
            if (DebugScale > 0f) return DebugScale;
            int pct = ManualPercent;
            return pct >= 50 ? Clamp(pct / 100f) : SystemFactor;
        }

        /// <summary>
        /// 实际生效的放大倍率：设置里的手动百分比优先，0/未设置时跟随系统。
        /// 同时决定非游戏区布局（Dpi.S）、窗口/游戏画面尺寸和 CEF 渲染分辨率。
        /// </summary>
        public static float Factor
        {
            get
            {
                if (_factor < 0f) _factor = Effective();
                return _factor;
            }
        }

        /// <summary>
        /// 字号额外倍数：系统 DPI 已经由 GDI 作用于点字号，手动缩放只补
        /// "实际缩放 / 系统缩放" 这部分，避免字体和控件矩形对不上。
        /// </summary>
        public static float FontScale
        {
            get
            {
                float sys = SystemFactor;
                if (sys <= 0.01f) sys = 1f;
                float f = Factor / sys;
                if (f < 0.25f) f = 0.25f;
                if (f > 4f) f = 4f;
                return f;
            }
        }

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);

        /// <summary>
        /// 启动时用一个临时窗口取真实显示器 DPI。
        /// GetDpiForMonitor / Graphics.DpiX 在 system-DPI-aware 进程里只给 96，
        /// 拿不到 125%/150% 的实际缩放；GetDpiForWindow 才能返回 120/144。
        /// </summary>
        public static uint WindowDpi(IntPtr hwnd)
        {
            try { return GetDpiForWindow(hwnd); } catch { return 0; }
        }

        public static void InitFromWindow(IntPtr hwnd)
        {
            try
            {
                uint dpi = GetDpiForWindow(hwnd);
                if (dpi >= 96) _sysFactor = Clamp(dpi / 96f);
            }
            catch { }
            if (_sysFactor < 0f) _sysFactor = Compute();
            _factor = Effective();   // 系统缩放先确定，再按设置/调试变量算实际缩放
        }

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

        [DllImport("shcore.dll")]
        static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("shcore.dll")]
        static extern int GetScaleFactorForMonitor(IntPtr hmonitor, out int scale);

        static float Compute()
        {
            try
            {
                // 关键：本程序是 system-DPI-aware，Graphics.FromHwnd(0).DpiX 只会返回
                // 系统 DPI（常见为 96），拿不到显示器实际的 125%/150%。这里直接问显示器。
                try
                {
                    var pt = new POINT { X = 0, Y = 0 };
                    IntPtr mon = MonitorFromPoint(pt, 1 /*MONITOR_DEFAULTTOPRIMARY*/);
                    int scale;
                    if (mon != IntPtr.Zero && GetScaleFactorForMonitor(mon, out scale) == 0 && scale >= 100)
                    {
                        float f1 = scale / 100f;
                        if (f1 < 1f) f1 = 1f;
                        if (f1 > 4f) f1 = 4f;
                        return f1;
                    }
                    uint dx, dy;
                    if (mon != IntPtr.Zero && GetDpiForMonitor(mon, 0 /*MDT_EFFECTIVE_DPI*/, out dx, out dy) == 0 && dx > 0)
                    {
                        float f0 = dx / 96f;
                        if (f0 < 1f) return 1f;
                        if (f0 > 4f) return 4f;
                        return f0;
                    }
                }
                catch { }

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
