// 游戏内语音输入：按住设置的快捷键录音，松开识别后把文字粘贴进游戏输入框
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class VoiceController
    {
        const int WH_KEYBOARD_LL = 13;
        const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;

        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT { public int vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }
        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr mod, uint tid);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)] static extern IntPtr GetModuleHandle(string name);

        public Func<GamePanel> GetActivePanel;
        /// <summary>是否允许触发（主窗在前台、游戏页有焦点、没有模态框）</summary>
        public Func<bool> CanHandle;
        /// <summary>识别结果回调（后台线程），由上层负责粘贴</summary>
        public Action<string> OnText;
        /// <summary>开始录音（按下快捷键且麦克风打开成功）</summary>
        public Action Started;
        /// <summary>松开快捷键、进入识别</summary>
        public Action Stopped;

        public float Level { get { return _engine.Level; } }

        readonly VoiceEngine _engine = new VoiceEngine();
        static VoiceController _active;
        IntPtr _hook;
        HookProc _proc;
        int _vk;

        public void Start()
        {
            Reload();
            _active = this;
            _proc = Proc;
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        }

        public void Stop()
        {
            _active = null;
            try { if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook); } catch { }
            _hook = IntPtr.Zero;
        }

        /// <summary>设置里改了快捷键后调用</summary>
        public void Reload()
        {
            int vk;
            _vk = RecKeys.TryParse(Settings.Current.VoiceKey, out vk) ? vk : 0x76;   // 默认 F7
        }

        static IntPtr Proc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            var c = _active;
            if (nCode >= 0 && c != null)
            {
                try
                {
                    var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    int vk = k.vkCode & 0xFF;
                    int msg = (int)wParam;
                    if (vk == c._vk && (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN))
                    {
                        bool can = c.CanHandle != null && c.CanHandle();
                        bool ready = VoiceEngine.Ready;
                        VoiceDiag.Log("keydown vk=" + vk + " can=" + can + " ready=" + ready + " rec=" + c._engine.IsRecording);
                        if (can && ready)
                        {
                            if (!c._engine.IsRecording)
                            {
                                string err;
                                bool ok = c._engine.StartRecording(out err);
                                VoiceDiag.Log("start ok=" + ok + (ok ? "" : " err=" + err));
                                if (ok && c.Started != null) c.Started();
                            }
                            return (IntPtr)1;   // 吞掉，避免游戏里输入按键字符
                        }
                    }
                    else if (vk == c._vk && (msg == WM_KEYUP || msg == WM_SYSKEYUP))
                    {
                        if (c._engine.IsRecording)
                        {
                            VoiceDiag.Log("keyup vk=" + vk + " -> recognizing");
                            if (c.Stopped != null) c.Stopped();
                            c._engine.StopAndRecognize(delegate (string text)
                            {
                                VoiceDiag.Log("recognized len=" + (text == null ? 0 : text.Length));
                                if (c.OnText != null) c.OnText(text ?? "");
                            });
                            return (IntPtr)1;
                        }
                    }
                }
                catch { }
            }
            return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }
    }
}
