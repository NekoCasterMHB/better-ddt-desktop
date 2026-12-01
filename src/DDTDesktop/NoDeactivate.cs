// 防止 Flash 因失焦变暗：子类化 CEF 内部的浏览器窗口，吞掉"取消激活"消息。
//   Chromium 把窗口状态的变化转成页面事件（window.blur / Stage deactivate），
//   Flash 收到 deactivate 就会停帧并压暗画面。这里在原生窗口层拦掉：
//     WM_ACTIVATE(WA_INACTIVE) / WM_ACTIVATEAPP(FALSE) / WM_NCACTIVATE(FALSE)
//   系统层面真实焦点不受影响（键盘仍按系统规则走），只是不再通知页面。
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace DDTDesktop
{
    internal static class NoDeactivate
    {
        const int GWL_WNDPROC = -4;
        const int WM_ACTIVATE = 0x0006;
        const int WM_ACTIVATEAPP = 0x001C;
        const int WM_NCACTIVATE = 0x0086;
        const int WM_KILLFOCUS = 0x0008;

        delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")]
        static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
        delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CallWindowProcW(IntPtr prev, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        // 必须保持引用，否则委托被 GC 回收后窗口过程会跳到野指针
        static readonly List<IntPtr> _hooked = new List<IntPtr>();
        static readonly List<WndProcDelegate> _keep = new List<WndProcDelegate>();

        public static int HookedCount { get { return _hooked.Count; } }

        /// <summary>把 root 下所有 CEF 内部窗口都挂上"不去激活"处理（可重复调用，已挂的跳过）</summary>
        public static int Hook(IntPtr root)
        {
            if (root == IntPtr.Zero) return _hooked.Count;
            try
            {
                EnumChildWindows(root, delegate (IntPtr h, IntPtr l)
                {
                    try
                    {
                        var sb = new StringBuilder(256);
                        GetClassName(h, sb, sb.Capacity);
                        string cls = sb.ToString();
                        if (cls.StartsWith("Chrome_WidgetWin") || cls.StartsWith("Chrome_RenderWidgetHost"))
                            HookOne(h);
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return _hooked.Count;
        }

        static void HookOne(IntPtr hWnd)
        {
            if (_hooked.Contains(hWnd)) return;

            WndProcDelegate proc = delegate (IntPtr h, uint msg, IntPtr w, IntPtr l)
            {
                switch (msg)
                {
                    case WM_ACTIVATE:
                        if (((int)w & 0xFFFF) == 0) return IntPtr.Zero;               // WA_INACTIVE：不通知页面
                        break;
                    case WM_ACTIVATEAPP:
                        if (w == IntPtr.Zero) return IntPtr.Zero;                    // 进程切后台：不通知
                        break;
                    case WM_NCACTIVATE:
                        if (w == IntPtr.Zero) return (IntPtr)1;                      // 假装仍然激活
                        break;

                    case WM_KILLFOCUS:
                        // 点右侧工具面板/备忘录时，焦点从 CEF 子窗口转到 WinForms 控件。
                        // 这条消息会让 Chromium 通知页面 blur → Flash Stage deactivate（压暗/停帧）。
                        // 吞掉：系统焦点照常转移，面板输入不受影响，页面则一直认为自己有焦点。
                        return IntPtr.Zero;

                }
                return CallPrev(h, msg, w, l);
            };

            IntPtr old = IntPtr.Size == 8
                ? SetWindowLongPtr64(hWnd, GWL_WNDPROC, Marshal.GetFunctionPointerForDelegate(proc))
                : (IntPtr)SetWindowLong32(hWnd, GWL_WNDPROC, Marshal.GetFunctionPointerForDelegate(proc).ToInt32());

            if (old == IntPtr.Zero) return;
            lock (_prev) _prev[hWnd] = old;
            _hooked.Add(hWnd);
            _keep.Add(proc);
        }

        static IntPtr CallPrev(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            IntPtr prev = IntPtr.Zero;
            lock (_prev)
            {
                IntPtr p;
                if (_prev.TryGetValue(h, out p)) prev = p;
            }
            return prev == IntPtr.Zero ? IntPtr.Zero : CallWindowProcW(prev, h, msg, w, l);
        }

        static readonly Dictionary<IntPtr, IntPtr> _prev = new Dictionary<IntPtr, IntPtr>();
    }
}
