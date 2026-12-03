// 防止 Flash 因失焦变暗：子类化 CEF 内部的浏览器窗口，吞掉"取消激活"消息。
//   Chromium 把窗口状态的变化转成页面事件（window.blur / Stage deactivate），
//   Flash 收到 deactivate 就会停帧并压暗画面。这里在原生窗口层拦掉：
//     WM_ACTIVATE(WA_INACTIVE) / WM_ACTIVATEAPP(FALSE) / WM_NCACTIVATE(FALSE)
//   系统层面真实焦点不受影响（键盘仍按系统规则走），只是不再通知页面。
using System;
using System.Collections.Generic;
using System.IO;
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
        const int WM_KEYDOWN = 0x0100;
        const int WM_LBUTTONDOWN = 0x0201;
        const int WM_LBUTTONDBLCLK = 0x0203;
        const int WM_IME_SETCONTEXT = 0x0281;
        const int WM_IME_STARTCOMPOSITION = 0x010D;
        const int WM_IME_ENDCOMPOSITION = 0x010E;
        const int WM_IME_COMPOSITION = 0x010F;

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

        static void LogIme(IntPtr h, uint msg, IntPtr w)
        {
            try
            {
                File.AppendAllText(Paths.Data("ime_state.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " msg=0x" + msg.ToString("X")
                    + " w=0x" + w.ToInt64().ToString("X")
                    + " ime=" + (ImeSwitch.IsDisabled(h) ? "alnum" : "native")
                    + " cls=" + ClassOf(h) + Environment.NewLine);
            }
            catch { }
        }

        static string ClassOf(IntPtr h)
        {
            try
            {
                var sb = new StringBuilder(256);
                GetClassName(h, sb, sb.Capacity);
                return sb.ToString();
            }
            catch { return "?"; }
        }

        static void HookOne(IntPtr hWnd)
        {
            if (_hooked.Contains(hWnd)) return;

            WndProcDelegate proc = delegate (IntPtr h, uint msg, IntPtr w, IntPtr l)
            {
                switch (msg)
                {
                    case WM_IME_SETCONTEXT:
                        // A 方案：用 IME 上下文开关自动判断"游戏里是否有输入框"
                        bool on = (int)w != 0;
                        try { ImeSwitch.HandleSetContext(h, on); } catch { }
                        LogIme(h, msg, w);
                        break;
                    case WM_IME_STARTCOMPOSITION:
                    case WM_IME_ENDCOMPOSITION:
                        LogIme(h, msg, w);
                        break;
                    case WM_LBUTTONDOWN:
                    case WM_LBUTTONDBLCLK:
                        // 鼠标点进游戏（尤其聊天框）→ 把输入法还回去，否则输入框里打字会漏给游戏快捷键
                        try { ImeSwitch.Restore(h); } catch { }
                        break;
                    case WM_KEYDOWN:
                        // 回车视为"要打字"（游戏内聊天）：在 摘掉/恢复 输入法之间切换
                        if ((int)w == 0x0D)
                        {
                            // 只恢复、不主动摘：手动玩时按 Enter 不应该把输入法关掉
                            try { ImeSwitch.Restore(h); } catch { }
                        }
                        break;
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
