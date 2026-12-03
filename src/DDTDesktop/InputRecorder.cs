// 操作录制：全局低级键鼠钩子（只录游戏窗口内的操作）→ 动作词条
//
// 过滤规则：
//   · 鼠标：目标标签必须是当前活跃标签，且光标在它的 Chrome_RenderWidgetHostHWND 窗口矩形内；
//   · 键盘：目标标签活跃、且键盘焦点在游戏页上（点录制面板自己的按钮不算）；
//   · 录制中切换标签 / 切换窗口尺寸（小窗↔大窗）→ 自动停止，避免一条脚本混两种坐标。
// 坐标存"游戏画面客户区绝对像素"；停顿 ≥120ms 会自动插入一条可编辑的「等待」。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace DDTDesktop
{
    public class InputRecorder
    {
        public const int PauseThresholdMs = 120;   // 超过这个间隔就记一条「等待」
        const int MaxActions = 10000;

        public bool Recording { get; private set; }
        public RecScript Script { get; private set; }
        public long ElapsedMs { get { return _sw == null ? 0 : _sw.ElapsedMilliseconds; } }

        public Func<GamePanel> GetActivePanel;
        public Func<bool> IsFullscreen;
        /// <summary>每新增/停止一条动作时（UI 线程）触发，用于刷新列表</summary>
        public event Action Changed;
        /// <summary>自动停止原因（UI 线程）</summary>
        public event Action<string> Stopped;

        GamePanel _target;
        IntPtr _renderHwnd;
        Rectangle _screenRect;
        bool _wasFull;
        Stopwatch _sw;
        long _lastEventMs = -1;

        bool _btnDown;
        string _btn = "left";
        Point _downPt;
        long _downMs;
        Point _lastSample;
        long _lastSampleMs;
        readonly List<Point> _path = new List<Point>();

        // ---------------- Win32 钩子 ----------------
        const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
        const int WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202,
                  WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205,
                  WM_MBUTTONDOWN = 0x0207, WM_MBUTTONUP = 0x0208, WM_MOUSEWHEEL = 0x020A;
        const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
        const uint LLKHF_INJECTED = 0x10;

        [StructLayout(LayoutKind.Sequential)]
        struct MSLLHOOKSTRUCT { public POINT pt; public int mouseData; public int flags; public int time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT { public int vkCode; public int scanCode; public int flags; public int time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("user32.dll")] static extern short GetKeyState(int vk);

        static InputRecorder _active;
        static IntPtr _hMouse, _hKbd;
        static HookProc _mouseProc, _kbdProc;   // 必须保活，否则钩子回调会跳到野指针

        /// <summary>开始录制。失败返回 false 并给出原因。</summary>
        public bool Start(out string err)
        {
            err = null;
            if (Recording) { err = "正在录制"; return false; }
            var gp = GetActivePanel == null ? null : GetActivePanel();
            if (gp == null) { err = "请先打开游戏标签"; return false; }
            IntPtr hwnd = gp.GetRenderWidgetHandle();
            if (hwnd == IntPtr.Zero) { err = "游戏页面还没加载完"; return false; }
            Rectangle rect;
            if (!gp.GetSurfaceScreenRect(out rect)) { err = "取不到游戏画面位置"; return false; }
            Size sz = gp.GetSurfaceSize();
            if (sz.Width < 100 || sz.Height < 100) { err = "游戏画面尺寸异常"; return false; }

            _target = gp;
            _renderHwnd = hwnd;
            _screenRect = rect;
            _wasFull = IsFullscreen != null && IsFullscreen();
            Script = new RecScript
            {
                Name = "录制 " + DateTime.Now.ToString("MM-dd HH:mm"),
                Mode = _wasFull ? "full" : "min",
                SurfaceW = sz.Width,
                SurfaceH = sz.Height,
                Created = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            };
            _lastEventMs = -1;
            _btnDown = false;
            _path.Clear();
            _sw = Stopwatch.StartNew();

            if (!InstallHooks())
            {
                err = "安装全局键鼠钩子失败";
                _sw = null;
                return false;
            }
            _active = this;
            Recording = true;
            return true;
        }

        /// <summary>停止录制（可重复调用）</summary>
        public void Stop(string reason)
        {
            if (!Recording) return;
            Recording = false;
            _active = null;
            _btnDown = false;
            try { if (_hMouse != IntPtr.Zero) UnhookWindowsHookEx(_hMouse); } catch { }
            try { if (_hKbd != IntPtr.Zero) UnhookWindowsHookEx(_hKbd); } catch { }
            _hMouse = _hKbd = IntPtr.Zero;
            if (_sw != null) _sw.Stop();
            if (Stopped != null) Stopped(reason ?? "已停止录制");
        }

        bool InstallHooks()
        {
            IntPtr mod = GetModuleHandle(null);
            _mouseProc = MouseProc;
            _kbdProc = KeyboardProc;
            _hMouse = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, mod, 0);
            _hKbd = SetWindowsHookEx(WH_KEYBOARD_LL, _kbdProc, mod, 0);
            if (_hMouse == IntPtr.Zero || _hKbd == IntPtr.Zero)
            {
                try { if (_hMouse != IntPtr.Zero) UnhookWindowsHookEx(_hMouse); } catch { }
                try { if (_hKbd != IntPtr.Zero) UnhookWindowsHookEx(_hKbd); } catch { }
                _hMouse = _hKbd = IntPtr.Zero;
                return false;
            }
            return true;
        }

        static IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            var r = _active;
            if (nCode >= 0 && r != null)
            {
                try { r.OnMouse((int)wParam, (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT))); }
                catch { }
            }
            return CallNextHookEx(_hMouse, nCode, wParam, lParam);
        }

        static IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            var r = _active;
            if (nCode >= 0 && r != null)
            {
                try { r.OnKey((int)wParam, (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT))); }
                catch { }
            }
            return CallNextHookEx(_hKbd, nCode, wParam, lParam);
        }

        // ---------------- 事件处理（UI 线程） ----------------

        bool CheckStillValid()
        {
            if (IsFullscreen != null && IsFullscreen() != _wasFull)
            {
                Stop("窗口尺寸已切换，录制已停止（请重新录制）");
                return false;
            }
            if (GetActivePanel != null && GetActivePanel() != _target)
            {
                Stop("已切换游戏标签，录制已停止");
                return false;
            }
            return true;
        }

        Point ToSurface(MSLLHOOKSTRUCT m)
        {
            Point p;
            _target.ScreenToSurface(new Point(m.pt.X, m.pt.Y), out p);
            return p;
        }

        Point ClampToSurface(Point p)
        {
            Size s = _target.GetSurfaceSize();
            int x = Math.Max(0, Math.Min(s.Width - 1, p.X));
            int y = Math.Max(0, Math.Min(s.Height - 1, p.Y));
            return new Point(x, y);
        }

        void OnMouse(int msg, MSLLHOOKSTRUCT m)
        {
            if (!Recording) return;
            if (!CheckStillValid()) return;

            var screenPt = new Point(m.pt.X, m.pt.Y);
            bool inside = _screenRect.Contains(screenPt);
            long now = _sw.ElapsedMilliseconds;

            switch (msg)
            {
                case WM_MOUSEMOVE:
                    if (_btnDown && now - _lastSampleMs >= 35)
                    {
                        Point p = ClampToSurface(ToSurface(m));
                        if (Math.Abs(p.X - _lastSample.X) + Math.Abs(p.Y - _lastSample.Y) >= 3)
                        {
                            _path.Add(p);
                            _lastSample = p;
                            _lastSampleMs = now;
                        }
                    }
                    return;

                case WM_LBUTTONDOWN:
                case WM_RBUTTONDOWN:
                case WM_MBUTTONDOWN:
                    if (!inside) return;
                    if (GetActivePanel != null && GetActivePanel() != _target) { Stop("已切换游戏标签，录制已停止"); return; }
                    _btnDown = true;
                    _btn = msg == WM_RBUTTONDOWN ? "right" : msg == WM_MBUTTONDOWN ? "middle" : "left";
                    _downPt = ClampToSurface(ToSurface(m));
                    _downMs = now;
                    _path.Clear();
                    _path.Add(_downPt);
                    _lastSample = _downPt;
                    _lastSampleMs = now;
                    return;

                case WM_LBUTTONUP:
                case WM_RBUTTONUP:
                case WM_MBUTTONUP:
                {
                    if (!_btnDown) return;
                    _btnDown = false;
                    Point up = ClampToSurface(ToSurface(m));
                    int dist = Math.Abs(up.X - _downPt.X) + Math.Abs(up.Y - _downPt.Y);
                    long dur = now - _downMs;

                    if (dist <= 6 && dur < 1200)
                    {
                        Add(new RecAction { Type = RecType.Click, X = _downPt.X, Y = _downPt.Y, Button = _btn }, _downMs);
                    }
                    else
                    {
                        var a = new RecAction
                        {
                            Type = RecType.Drag,
                            X = _downPt.X, Y = _downPt.Y,
                            X2 = up.X, Y2 = up.Y,
                            Ms = (int)Math.Max(0, dur),
                            Button = _btn,
                        };
                        // 采样点里去掉与起终点重复的
                        foreach (var p in _path)
                            if ((p.X != a.X || p.Y != a.Y) && (p.X != a.X2 || p.Y != a.Y2))
                                a.Path.Add(p);
                        Add(a, _downMs);
                    }
                    return;
                }

                case WM_MOUSEWHEEL:
                    if (!inside) return;
                    {
                        int delta = (short)((m.mouseData >> 16) & 0xFFFF);
                        Point p = ClampToSurface(ToSurface(m));
                        Add(new RecAction { Type = RecType.Wheel, X = p.X, Y = p.Y, Delta = delta }, now);
                    }
                    return;
            }
        }

        void OnKey(int msg, KBDLLHOOKSTRUCT k)
        {
            if (!Recording) return;
            if ((k.flags & LLKHF_INJECTED) != 0) return;    // 忽略程序注入的按键
            if (msg != WM_KEYDOWN && msg != WM_KEYUP && msg != WM_SYSKEYDOWN && msg != WM_SYSKEYUP) return;
            if (!_target.HasInputFocus()) return;           // 焦点不在游戏页（比如在点录制面板）
            if (!CheckStillValid()) return;

            int vk = k.vkCode & 0xFF;
            if (vk == 0) return;
            int mods = 0;
            if ((GetKeyState(0x11) & 0x8000) != 0) mods |= 1;   // Ctrl
            if ((GetKeyState(0x10) & 0x8000) != 0) mods |= 2;   // Shift
            if ((GetKeyState(0x12) & 0x8000) != 0) mods |= 4;   // Alt

            bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
            Add(new RecAction
            {
                Type = down ? RecType.KeyDown : RecType.KeyUp,
                Vk = vk,
                Mods = mods,
            }, _sw.ElapsedMilliseconds);
        }

        void Add(RecAction a, long atMs)
        {
            if (!Recording) return;
            if (Script.Actions.Count >= MaxActions)
            {
                Stop("动作超过 " + MaxActions + " 条，已自动停止");
                return;
            }
            if (_lastEventMs >= 0)
            {
                long gap = atMs - _lastEventMs;
                if (gap >= PauseThresholdMs)
                {
                    int ms = (int)(Math.Min(gap, 600000L) / 10 * 10);
                    if (ms > 0) Script.Actions.Add(new RecAction { Type = RecType.Wait, Ms = ms });
                }
            }
            _lastEventMs = atMs;
            Script.Actions.Add(a);
            if (Changed != null) Changed();
        }
    }
}
