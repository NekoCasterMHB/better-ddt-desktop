// 游戏页的输入法开关（按窗口）：
//   自动切屏把窗口拉到前台后，系统输入法可能还是中文；游戏页没有输入框，
//   但 Flash 插件拿到的按键会先经过输入法 → 打字母直接弹候选框。
//
//   这里**不摘 IME 上下文**（那会把游戏内输入框的输入法能力一起拿掉，
//   导致聊天框里打字漏给游戏快捷键），而是把该窗口的输入法切到「英文/字母数字」模式：
//   上下文还在，Flash 输入框仍能正常工作，只是不组词。
//   游戏里按 Enter（进聊天）或鼠标点进游戏时恢复原来的输入法模式。
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DDTDesktop
{
    internal static class ImeSwitch
    {
        [DllImport("imm32.dll")]
        static extern IntPtr ImmGetContext(IntPtr hWnd);
        [DllImport("imm32.dll")]
        static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr hIMC);
        [DllImport("imm32.dll")]
        static extern bool ImmGetConversionStatus(IntPtr hIMC, out uint conversion, out uint sentence);
        [DllImport("imm32.dll")]
        static extern bool ImmSetConversionStatus(IntPtr hIMC, uint conversion, uint sentence);

        const uint IME_CMODE_ALPHANUMERIC = 0x0000;
        const uint IME_SMODE_NONE = 0x0000;

        sealed class State { public uint Conv, Sent; }
        static readonly Dictionary<IntPtr, State> _saved = new Dictionary<IntPtr, State>();

        // 每个窗口最近一次「被我们强制切成英文」的时间：切屏刚发生时，Chromium 可能紧跟着
        // 发 WM_IME_SETCONTEXT(1)（窗口重新拿到 IME），这时候不能马上还原回中文，
        // 否则又会被字母组词。等过了这段时间，后续的 SETCONTEXT(1) 才当成"真有输入框"。
        static readonly Dictionary<IntPtr, long> _forceAt = new Dictionary<IntPtr, long>();
        const long ForceIgnoreTicks = 8 * 1000 * 1000;   // 800ms

        /// <summary>WM_IME_SETCONTEXT 消息：1=窗口拿到 IME，0=失去 IME</summary>
        public static void HandleSetContext(IntPtr hwnd, bool on)
        {
            if (hwnd == IntPtr.Zero) return;
            if (!Settings.Current.SwitchImeOnTurnSwitch) return;   // 设置关：完全不碰输入法
            lock (_saved)
            {
                if (on)
                {
                    long t;
                    if (_forceAt.TryGetValue(hwnd, out t) && (DateTime.Now.Ticks - t) < ForceIgnoreTicks)
                        return;                       // 刚切过英文，忽略这次"假输入焦点"
                    Restore(hwnd);                    // 真的进入输入框 → 还原用户的中文输入法
                }
                else
                {
                    Disable(hwnd);                    // 离开输入框 → 切英文，字母不组词
                }
            }
        }

        public static bool IsDisabled(IntPtr hwnd)
        {
            lock (_saved) return hwnd != IntPtr.Zero && _saved.ContainsKey(hwnd);
        }

        /// <summary>把该窗口的输入法切到字母数字（英文）模式，并记住原模式</summary>
        public static bool Disable(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            lock (_saved)
            {
                if (_saved.ContainsKey(hwnd)) return true;
                _forceAt[hwnd] = DateTime.Now.Ticks;
                IntPtr imc = IntPtr.Zero;
                try
                {
                    imc = ImmGetContext(hwnd);
                    if (imc == IntPtr.Zero) return false;      // 没有 IME 上下文 = 本来就不会弹输入法
                    uint conv, sent;
                    if (!ImmGetConversionStatus(imc, out conv, out sent)) return false;
                    _saved[hwnd] = new State { Conv = conv, Sent = sent };
                    ImmSetConversionStatus(imc, IME_CMODE_ALPHANUMERIC, IME_SMODE_NONE);
                    return true;
                }
                catch { return false; }
                finally { if (imc != IntPtr.Zero) { try { ImmReleaseContext(hwnd, imc); } catch { } } }
            }
        }

        /// <summary>恢复该窗口原来的输入法模式</summary>
        public static bool Restore(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            lock (_saved)
            {
                State st;
                if (!_saved.TryGetValue(hwnd, out st)) return false;
                IntPtr imc = IntPtr.Zero;
                try
                {
                    imc = ImmGetContext(hwnd);
                    if (imc != IntPtr.Zero) ImmSetConversionStatus(imc, st.Conv, st.Sent);
                }
                catch { }
                finally { if (imc != IntPtr.Zero) { try { ImmReleaseContext(hwnd, imc); } catch { } } }
                _saved.Remove(hwnd);
                _forceAt.Remove(hwnd);
                return true;
            }
        }
    }
}
