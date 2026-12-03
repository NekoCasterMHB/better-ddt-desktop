// VC++ 2015-2022 (x86) 运行库检测
//
// CefSharp 的原生包装（CefSharp.Core.Runtime.dll / BrowserSubprocess.Core.dll）依赖
// msvcp140.dll + vcruntime140.dll；干净系统上缺这两个会直接启动失败。
//
// 发行包已经把运行库以「应用本地部署」的方式放在 exe 旁边（便携版）或运行库目录
// （单文件版），正常不会触发这里。检测只是兜底：万一文件被删/被拦截，还能给出
// 明确提示，或调用随包的 vc_redist.x86.exe 静默修复（需 UAC）。
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace DDTDesktop
{
    internal static class VcRuntime
    {
        const string RedistUrl = "https://aka.ms/vs/17/release/vc_redist.x86.exe";

        /// <summary>启动前调用；返回 false 表示运行库不可用，不应继续初始化 CEF</summary>
        public static bool Ensure()
        {
            if (IsSatisfied()) return true;

            // 1) 随包带了 vc_redist.x86.exe 就先问一句，然后静默安装
            string installer = FindInstaller();
            if (installer != null)
            {
                var r = MessageBox.Show(
                    "检测到系统缺少 Microsoft Visual C++ 2015-2022 运行库（x86），游戏内核无法加载。\n\n" +
                    "是否立即安装随包附带的官方运行库？安装过程会弹出一次系统权限确认。",
                    "缺少 VC++ 运行库", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r == DialogResult.Yes && RunInstaller(installer) && IsSatisfied())
                    return true;
            }

            // 2) 没有安装器或安装失败：引导到微软官方下载页
            var r2 = MessageBox.Show(
                "缺少 Microsoft Visual C++ 2015-2022 运行库（x86），客户端无法启动。\n\n" +
                "点击“是”打开微软官方下载页，下载 vc_redist.x86.exe 安装后重新打开客户端。",
                "缺少 VC++ 运行库", MessageBoxButtons.YesNo, MessageBoxIcon.Error);
            if (r2 == DialogResult.Yes) OpenUrl(RedistUrl);
            return false;
        }

        static bool IsSatisfied()
        {
            // 随包的应用本地运行库优先（便携版在 exe 旁，单文件版在运行库目录）
            if (HasLocalCopy()) return true;

            // 系统已装 VC++ 2015-2022 x86（32 位进程读注册表会自动落到 WOW6432Node）
            if (HasRegistryEntry()) return true;

            // 最后按文件兜底（32 位进程的 System32 会被重定向到 SysWOW64）
            return HasSystemFiles();
        }

        static bool HasLocalCopy()
        {
            string[] dirs = { Paths.RuntimeDir, Paths.ExeDir };
            foreach (string d in dirs)
            {
                if (string.IsNullOrEmpty(d)) continue;
                if (File.Exists(Path.Combine(d, "msvcp140.dll")) &&
                    File.Exists(Path.Combine(d, "vcruntime140.dll")))
                    return true;
            }
            return false;
        }

        static bool HasRegistryEntry()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x86"))
                {
                    if (k == null) return false;

                    object installed = k.GetValue("Installed");
                    if (!(installed is int) || (int)installed != 1) return false;

                    string v = k.GetValue("Version") as string;
                    if (!string.IsNullOrEmpty(v) && v.StartsWith("v")) v = v.Substring(1);
                    Version ver;
                    if (Version.TryParse(v, out ver)) return ver.Major >= 14;
                    return true;   // 有 Installed=1 但版本串读不懂，按已安装处理
                }
            }
            catch { return false; }
        }

        static bool HasSystemFiles()
        {
            try
            {
                string sys = Environment.SystemDirectory;
                return File.Exists(Path.Combine(sys, "msvcp140.dll")) &&
                       File.Exists(Path.Combine(sys, "vcruntime140.dll"));
            }
            catch { return false; }
        }

        static string FindInstaller()
        {
            string[] dirs = { Paths.RuntimeDir, Paths.ExeDir };
            foreach (string d in dirs)
            {
                if (string.IsNullOrEmpty(d)) continue;
                string p = Path.Combine(d, "vc_redist.x86.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        static bool RunInstaller(string path)
        {
            try
            {
                var psi = new ProcessStartInfo(path, "/install /quiet /norestart")
                {
                    UseShellExecute = true,
                    Verb = "runas",          // 需要管理员权限（用户取消会抛异常）
                    WindowStyle = ProcessWindowStyle.Hidden,
                };
                using (var p = Process.Start(psi))
                {
                    if (p == null) return false;
                    p.WaitForExit(180000);   // 最多等 3 分钟，超时后靠 IsSatisfied 判断
                }
                // 0 = 成功，3010 = 成功需重启，1638 = 已安装更高版本；统一以检测结果为准
                return IsSatisfied();
            }
            catch { return false; }
        }

        static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }
    }
}
