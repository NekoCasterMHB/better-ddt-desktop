// 全局加速引擎：把 speedhook32.dll 注入到每个 Flash 插件进程（--type=ppapi），
// 通过共享内存 "Local\DDTSpeed" 传递倍速（x1000）。
// DLL 以嵌入资源的形式打包进 exe，运行时释放到本地目录再注入 —— 发布包不需要额外文件。
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace DDTDesktop
{
    public static class SpeedEngine
    {
        const string MapName = "Local\\DDTSpeed";
        const int MapSize = 8;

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
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetExitCodeThread(IntPtr h, out UIntPtr code);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr GetModuleHandleA(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr mod, string name);

        const uint PROCESS_ACCESS = 0x0002 | 0x0400 | 0x0008 | 0x0020 | 0x0010; // CREATE_THREAD|QUERY_INFO|VM_OPERATION|VM_WRITE|VM_READ
        const uint MEM_COMMIT_RESERVE = 0x3000;
        const uint PAGE_READWRITE = 0x04;

        static IntPtr _map, _view;
        static readonly HashSet<int> _injected = new HashSet<int>();
        static double _ratio = 1.0;
        static string _dllPath;

        public static double Ratio { get { return _ratio; } }

        /// <summary>设置倍速（1.0~3.0）。会立即写共享内存并尝试注入已开的标签。</summary>
        public static void SetRatio(double v)
        {
            if (v < 1.0) v = 1.0;
            if (v > 3.0) v = 3.0;
            _ratio = v;
            EnsureMap();
            if (_view != IntPtr.Zero)
                Marshal.WriteInt32(_view, (int)Math.Round(v * 1000));
            if (v > 1.001) Maintain();
        }

        static void EnsureMap()
        {
            if (_view != IntPtr.Zero) return;
            try
            {
                _map = CreateFileMappingW(new IntPtr(-1), IntPtr.Zero, PAGE_READWRITE, 0, MapSize, MapName);
                if (_map == IntPtr.Zero) return;
                _view = MapViewOfFile(_map, 0x0002 | 0x0004, 0, 0, (UIntPtr)MapSize); // FILE_MAP_WRITE|READ
                if (_view != IntPtr.Zero) Marshal.WriteInt32(_view, (int)Math.Round(_ratio * 1000));
            }
            catch { }
        }

        /// <summary>把嵌入的 DLL 释放到本地（版本变化才重写）</summary>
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
                        {
                            // 长度相同也要比内容，否则重编译的 dll 会被旧的缓存文件顶掉
                            for (int i = 0; i < buf.Length; i++) if (old[i] != buf[i]) { needWrite = true; break; }
                        }
                    }
                    if (needWrite)
                    {
                        // 已被其他标签占用时写到带序号的副本
                        try { File.WriteAllBytes(path, buf); }
                        catch { path = Path.Combine(dir, "speedhook32_" + Environment.TickCount + ".dll"); File.WriteAllBytes(path, buf); }
                    }
                    _dllPath = path;
                    return path;
                }
            }
            catch { return null; }
        }

        /// <summary>保持注入：发现新的 ppapi 进程就注入（只注入 Flash 插件进程，不动 renderer）</summary>
        public static void Maintain()
        {
            if (_ratio <= 1.001) return;
            try
            {
                string dll = ExtractDll();
                if (dll == null) return;
                var pids = FindPpapiPids();
                if (pids.Count == 0) return;
                // 清理已退出进程
                var alive = new HashSet<int>(pids);
                _injected.RemoveWhere(p => !alive.Contains(p));
                foreach (int pid in pids)
                {
                    if (_injected.Contains(pid)) continue;
                    bool ok = Inject(pid, dll);
                    if (ok) _injected.Add(pid);
                    try
                    {
                        File.AppendAllText(Paths.Data("speed.log"),
                            DateTime.Now.ToString("HH:mm:ss.fff") + " inject pid=" + pid +
                            " ratio=" + _ratio.ToString("0.0") + " ok=" + ok + " dll=" + dll + Environment.NewLine);
                    }
                    catch { }
                }
            }
            catch { }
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

        static bool Inject(int pid, string dllPath)
        {
            IntPtr proc = IntPtr.Zero;
            IntPtr remote = IntPtr.Zero;
            IntPtr thread = IntPtr.Zero;
            try
            {
                proc = OpenProcess(PROCESS_ACCESS, false, pid);
                if (proc == IntPtr.Zero) return false;

                byte[] pathBytes = System.Text.Encoding.ASCII.GetBytes(dllPath + "\0");
                remote = VirtualAllocEx(proc, IntPtr.Zero, (UIntPtr)pathBytes.Length, MEM_COMMIT_RESERVE, PAGE_READWRITE);
                if (remote == IntPtr.Zero) return false;

                UIntPtr written;
                if (!WriteProcessMemory(proc, remote, pathBytes, (UIntPtr)pathBytes.Length, out written)) return false;

                IntPtr loadLib = GetProcAddress(GetModuleHandleA("kernel32.dll"), "LoadLibraryA");
                if (loadLib == IntPtr.Zero) return false;

                uint tid;
                thread = CreateRemoteThread(proc, IntPtr.Zero, UIntPtr.Zero, loadLib, remote, 0, out tid);
                if (thread == IntPtr.Zero) return false;

                WaitForSingleObject(thread, 5000);
                UIntPtr code;
                GetExitCodeThread(thread, out code);
                return code != UIntPtr.Zero;   // LoadLibrary 返回模块句柄
            }
            catch { return false; }
            finally
            {
                if (thread != IntPtr.Zero) CloseHandle(thread);
                if (remote != IntPtr.Zero && proc != IntPtr.Zero) VirtualFreeEx(proc, remote, UIntPtr.Zero, 0x8000 /*MEM_RELEASE*/);
                if (proc != IntPtr.Zero) CloseHandle(proc);
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool VirtualFreeEx(IntPtr proc, IntPtr addr, UIntPtr size, uint type);
    }
}
