// 捕捉一次全局键盘输入（用于「设置播放快捷键」）
// 点按钮后安装临时 WH_KEYBOARD_LL，按下的第一个非修饰键作为快捷键；Esc 取消。
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DDTDesktop
{
    public static class HotkeyCapture
    {
        const int WH_KEYBOARD_LL = 13;
        const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;

        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT { public int vkCode; public int scanCode; public int flags; public int time; public IntPtr dwExtraInfo; }

        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern short GetKeyState(int vk);

        static IntPtr _hook;
        static HookProc _proc;
        static Action<string> _done;

        /// <summary>捕捉下一个按键；成功回调 "Ctrl+F8" 这样的名字，取消/失败回调 null</summary>
        public static void CaptureOnce(Action<string> done)
        {
            Cancel();
            if (done == null) return;
            _done = done;
            _proc = Proc;
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
            if (_hook == IntPtr.Zero) { var d = _done; _done = null; d(null); }
        }

        public static void Cancel()
        {
            try { if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook); } catch { }
            _hook = IntPtr.Zero;
            _done = null;
        }

        static IntPtr Proc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && ((int)wParam == WM_KEYDOWN || (int)wParam == WM_SYSKEYDOWN))
            {
                try
                {
                    var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    int vk = k.vkCode & 0xFF;
                    if (vk != 0 && !IsModifier(vk))
                    {
                        string name = vk == 0x1B ? null : BuildName(vk);
                        var cb = _done;
                        _done = null;
                        try { if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook); } catch { }
                        _hook = IntPtr.Zero;
                        if (cb != null) cb(name);
                    }
                }
                catch { }
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        static bool IsModifier(int vk)
        {
            return vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0x5B || vk == 0x5C;   // Shift/Ctrl/Alt/LWin/RWin
        }

        static string BuildName(int vk)
        {
            var sb = new StringBuilder();
            if ((GetKeyState(0x11) & 0x8000) != 0) sb.Append("Ctrl+");
            if ((GetKeyState(0x12) & 0x8000) != 0) sb.Append("Alt+");
            if ((GetKeyState(0x10) & 0x8000) != 0) sb.Append("Shift+");
            sb.Append(RecKeys.NameOf(vk));
            return sb.ToString();
        }
    }
}
