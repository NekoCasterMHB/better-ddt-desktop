// 变速引擎 v2：**按标签页独立倍速**（1.0~5.0）
// 每个 Flash 插件进程（--type=ppapi）单独注入 speedhook32.dll，
// 并按进程创建共享内存 "Local\DDTSpeed_<pid>" 写它自己的倍速；
// DLL 里优先读这份按进程的映射，读不到再退回旧的全局 "Local\DDTSpeed"。
//
// 标签 ↔ 插件进程的对应：客户端在该标签开始加载游戏页时登记（TabStarted），
// 之后新出现的 ppapi 进程就归属到它（依次对应）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace DDTDesktop
{
    public static class SpeedEngine
    {
        const string MapPrefix = "Local\\DDTSpeed_";
        const int MapSize = 8;
        const double MaxSpeed = 5.0;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFileMappingW(IntPtr hFile, IntPtr attrs, uint protect, uint maxHigh, uint maxLow, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr MapViewOfFile(IntPtr map, uint access, uint offHigh, uint offLow, UIntPtr bytes);
        [DllImport("kernel32.dll")]
        static extern bool UnmapViewOfFile(IntPtr p);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAllocEx(IntPtr proc, IntPtr addr, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteProcessMemory(IntPtr proc, IntPtr addr, byte[] buf, UIntPtr size, out UIntPtr written);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr CreateRemoteThread(IntPtr proc, IntPtr attrs, UIntPtr stack, IntPtr start, IntPtr param, uint flags, out uint tid);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeThread(IntPtr h, out UIntPtr code);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr GetModuleHandleA(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr mod, string name);
        [DllImport("kernel32.dll")]
        static extern bool VirtualFreeEx(IntPtr proc, IntPtr addr, UIntPtr size, uint type);

        const uint PROCESS_ACCESS = 0x0002 | 0x0400 | 0x0008 | 0x0020 | 0x0010;
        const uint MEM_COMMIT_RESERVE = 0x3000;
        const uint PAGE_READWRITE = 0x04;

        static readonly object _lock = new object();
        static readonly HashSet<int> _injected = new HashSet<int>();
        static readonly HashSet<int> _known = new HashSet<int>();
        static readonly Dictionary<int, double> _ratioByPid = new Dictionary<int, double>();
        static readonly Dictionary<int, GamePanel> _panelByPid = new Dictionary<int, GamePanel>();
        static readonly Queue<GamePanel> _pendingTabs = new Queue<GamePanel>();
        static string _dllPath;

        /// <summary>未单独设置的标签按 1.0x（不注入）</summary>
        public static double Default { get { return 1.0; } }

        /// <summary>标签开始加载游戏页：登记它，接下来的新插件进程归它</summary>
        public static void TabStarted(GamePanel panel)
        {
            if (panel == null) return;
            lock (_lock) _pendingTabs.Enqueue(panel);
        }

        /// <summary>设置某个标签的倍速（立即写该进程的共享内存，必要时注入）</summary>
        public static void SetSpeed(GamePanel panel, double v)
        {
            if (panel == null) return;
            if (v < 1.0) v = 1.0;
            if (v > MaxSpeed) v = MaxSpeed;
            panel.Speed = v;
            lock (_lock)
            {
                int pid = 0;
                foreach (var kv in _panelByPid) if (ReferenceEquals(kv.Value, panel)) { pid = kv.Key; break; }
                if (pid != 0) WriteRatio(pid, v);
            }
            MaintainAsync();
        }

        /// <summary>把该进程的倍速写进 "Local\DDTSpeed_<pid>"</summary>
        static void WriteRatio(int pid, double v)
        {
            _ratioByPid[pid] = v;
            try
            {
                IntPtr map = CreateFileMappingW(new IntPtr(-1), IntPtr.Zero, PAGE_READWRITE, 0, MapSize, MapPrefix + pid);
                if (map == IntPtr.Zero) return;
                IntPtr view = MapViewOfFile(map, 0x0002 | 0x0004, 0, 0, (UIntPtr)MapSize);
                if (view != IntPtr.Zero)
                {
                    Marshal.WriteInt32(view, (int)Math.Round(v * 1000));
                    UnmapViewOfFile(view);
                }
                CloseHandle(map);
            }
            catch { }
        }

        static int _busy;

        /// <summary>保持注入（不阻塞调用方：内部丢到线程池，避免注入时卡 UI）</summary>
        public static void MaintainAsync()
        {
            if (System.Threading.Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { Maintain(); }
                catch { }
                finally { System.Threading.Interlocked.Exchange(ref _busy, 0); }
            });
        }

        /// <summary>保持注入：发现新的 ppapi 进程就按它的倍速写入并注入（同步，可能耗时）</summary>
        public static void Maintain()
        {
            try
            {
                var pids = FindPpapiPids();
                lock (_lock)
                {
                    var alive = new HashSet<int>(pids);
                    foreach (var dead in new List<int>(_known))
                        if (!alive.Contains(dead)) { _known.Remove(dead); _ratioByPid.Remove(dead); _panelByPid.Remove(dead); _injected.Remove(dead); }

                    foreach (int pid in pids)
                    {
                        if (_known.Contains(pid)) continue;
                        GamePanel owner = null;
                        while (_pendingTabs.Count > 0)
                        {
                            var cand = _pendingTabs.Dequeue();
                            bool already = false;
                            foreach (var kv in _panelByPid) if (ReferenceEquals(kv.Value, cand)) { already = true; break; }
                            if (!already) { owner = cand; break; }
                        }
                        if (owner != null) _panelByPid[pid] = owner;
                        _known.Add(pid);
                        WriteRatio(pid, owner != null ? owner.Speed : Default);
                    }

                    string dll = null;
                    foreach (int pid in pids)
                    {
                        double r;
                        if (!_ratioByPid.TryGetValue(pid, out r) || r <= 1.001) continue;
                        if (_injected.Contains(pid)) continue;
                        if (dll == null) { dll = ExtractDll(); if (dll == null) return; }
                        bool ok = Inject(pid, dll);
                        if (ok) _injected.Add(pid);
                        try
                        {
                            File.AppendAllText(Paths.Data("speed.log"),
                                DateTime.Now.ToString("HH:mm:ss.fff") + " inject pid=" + pid + " ratio=" + r.ToString("0.0") +
                                " ok=" + ok + Environment.NewLine);
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// 该标签当前映射到的所有 Flash 插件进程。一个标签可能对应多个 ppapi 进程
        /// （页面重建/插件进程切换），连接看门狗按"任一进程有游戏连接"判定在线。
        /// </summary>
        public static List<int> PidsOf(GamePanel panel)
        {
            var list = new List<int>();
            if (panel == null) return list;
            lock (_lock)
            {
                foreach (var kv in _panelByPid)
                    if (ReferenceEquals(kv.Value, panel)) list.Add(kv.Key);
            }
            return list;
        }

        static List<int> FindPpapiPids()
        {
            var list = new List<int>();
            try
            {
                using (var searcher = new System.Management.ManagementObjectSearcher(
                    "SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name='CefSharp.BrowserSubprocess.exe'"))
                {
                    foreach (System.Management.ManagementObject o in searcher.Get())
                    {
                        string cmd = o["CommandLine"] as string;
                        if (cmd == null || cmd.IndexOf("--type=ppapi", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        list.Add(Convert.ToInt32(o["ProcessId"]));
                    }
                }
            }
            catch { }
            return list;
        }

        static string ExtractDll()
        {
            if (!string.IsNullOrEmpty(_dllPath) && File.Exists(_dllPath)) return _dllPath;
            try
            {
                var asm = typeof(SpeedEngine).Assembly;
                using (var s = asm.GetManifestResourceStream("speedhook32.dll"))
                {
                    if (s == null) return null;
                    string dir = Path.Combine(Path.GetTempPath(), "DDTDesktop");
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, "speedhook32.dll");
                    byte[] buf = new byte[s.Length];
                    int off = 0;
                    while (off < buf.Length) { int n = s.Read(buf, off, buf.Length - off); if (n <= 0) break; off += n; }
                    bool needWrite = true;
                    if (File.Exists(path))
                    {
                        var old = File.ReadAllBytes(path);
                        needWrite = old.Length != buf.Length;
                        if (!needWrite)
                            for (int i = 0; i < buf.Length; i++) if (old[i] != buf[i]) { needWrite = true; break; }
                    }
                    if (needWrite)
                    {
                        try { File.WriteAllBytes(path, buf); }
                        catch { path = Path.Combine(dir, "speedhook32_" + Environment.TickCount + ".dll"); File.WriteAllBytes(path, buf); }
                    }
                    _dllPath = path;
                    return path;
                }
            }
            catch { return null; }
        }

        static bool Inject(int pid, string dllPath)
        {
            IntPtr proc = IntPtr.Zero, remote = IntPtr.Zero, thread = IntPtr.Zero;
            try
            {
                proc = OpenProcess(PROCESS_ACCESS, false, pid);
                if (proc == IntPtr.Zero) return false;
                // 必须用 Unicode：%TEMP% 路径可能包含中文用户名（如 C:\Users\张三\...），
                // ASCII 会把中文全部替换成 '?'，导致 LoadLibraryA 找不到 DLL。
                byte[] pathBytes = System.Text.Encoding.Unicode.GetBytes(dllPath + "\0");
                remote = VirtualAllocEx(proc, IntPtr.Zero, (UIntPtr)pathBytes.Length, MEM_COMMIT_RESERVE, PAGE_READWRITE);
                if (remote == IntPtr.Zero) return false;
                UIntPtr written;
                if (!WriteProcessMemory(proc, remote, pathBytes, (UIntPtr)pathBytes.Length, out written)) return false;
                IntPtr loadLib = GetProcAddress(GetModuleHandleA("kernel32.dll"), "LoadLibraryW");
                if (loadLib == IntPtr.Zero) return false;
                uint tid;
                thread = CreateRemoteThread(proc, IntPtr.Zero, UIntPtr.Zero, loadLib, remote, 0, out tid);
                if (thread == IntPtr.Zero) return false;
                WaitForSingleObject(thread, 5000);
                UIntPtr code;
                GetExitCodeThread(thread, out code);
                return code != UIntPtr.Zero;
            }
            catch { return false; }
            finally
            {
                if (thread != IntPtr.Zero) CloseHandle(thread);
                if (remote != IntPtr.Zero && proc != IntPtr.Zero) VirtualFreeEx(proc, remote, UIntPtr.Zero, 0x8000);
                if (proc != IntPtr.Zero) CloseHandle(proc);
            }
        }
    }
}
