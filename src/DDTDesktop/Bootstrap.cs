// 单文件启动引导：
//   · exe 旁边有 libcef.dll → 文件夹模式（老便携包，数据就近）
//   · 否则从内嵌的 runtime.zip 释放 CEF/CefSharp/Flash 到 %LOCALAPPDATA%，数据放 %APPDATA%
// 注意：Main 里不能出现 CefSharp 类型——JIT 会在执行方法体前解析程序集，
//      必须在 Prepare() 注册好 AssemblyResolve 之后，才进入真正用到 CefSharp 的方法。
using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DDTDesktop
{
    internal static class Bootstrap
    {
        const string ResName = "runtime.zip";

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetDllDirectory(string path);

        public static void Prepare()
        {
            string exeDir = AppDomain.CurrentDomain.SetupInformation.ApplicationBase;

            // 1) 文件夹模式：exe 旁就有 CEF
            if (File.Exists(Path.Combine(exeDir, "libcef.dll")))
            {
                Paths.Init(exeDir, false);
                return;
            }

            // 2) 单文件模式：释放内嵌运行库（同版本只解一次）
            var asm = Assembly.GetExecutingAssembly();
            using (var s = asm.GetManifestResourceStream(ResName))
            {
                if (s == null)
                {
                    // 没内嵌运行库（开发期的普通 exe）：按文件夹模式跑，缺少 libcef 会由 CEF 自己报错
                    Paths.Init(exeDir, false);
                    return;
                }

                // 固定目录 + 直接覆盖：不再按版本建独立文件夹（旧版会留下一堆几百 MB 的运行库）
                string baseDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "BetterDDTDesktop", "runtime");
                string rt = Path.Combine(baseDir, "current");
                string stamp = AppInfo.Version + "-" + s.Length.ToString("x");
                string markPath = Path.Combine(rt, "version.txt");

                string installed = "";
                try { if (File.Exists(markPath)) installed = File.ReadAllText(markPath).Trim(); } catch { }
                bool need = !File.Exists(Path.Combine(rt, "libcef.dll")) || installed != stamp;

                if (need)
                {
                    WithSplash(delegate
                    {
                        try { Extract(s, rt, stamp); }
                        catch
                        {
                            // 运行库被另一个实例占用（无法覆盖）：继续用旧目录跑，下次空闲时再覆盖
                            if (!File.Exists(Path.Combine(rt, "libcef.dll"))) throw;
                        }
                    });
                }

                Paths.Init(rt, true);
            }

            // 3) 之前是便携版（Data 在 exe 旁边）：首次单文件启动把数据搬过来
            MigrateData(exeDir);

            // 4) 原生 DLL 走运行库目录；托管 DLL 由 AssemblyResolve 从运行库目录加载
            try { SetDllDirectory(Paths.RuntimeDir); } catch { }
            AppDomain.CurrentDomain.AssemblyResolve += ResolveFromRuntime;
        }

        static void Extract(Stream s, string rt, string stamp)
        {
            string tmp = rt + ".new";
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
            Directory.CreateDirectory(tmp);
            string zip = Path.Combine(tmp, "runtime.zip");
            using (var f = File.Create(zip)) s.CopyTo(f);
            ZipFile.ExtractToDirectory(zip, tmp);
            File.Delete(zip);
            try { File.WriteAllText(Path.Combine(tmp, "version.txt"), stamp); } catch { }

            try { Directory.CreateDirectory(Path.GetDirectoryName(rt)); } catch { }

            // 覆盖：旧目录先挪走再换新的；如果旧目录被占用（另一个实例在跑），
            // 这次就放弃覆盖、退回旧运行库，别把正在用的文件删坏
            string old = rt + ".old";
            try { if (Directory.Exists(old)) Directory.Delete(old, true); } catch { }
            bool moved = false;
            if (Directory.Exists(rt))
            {
                if (!File.Exists(Path.Combine(rt, "libcef.dll")))
                {
                    // 上次解压中断留下的残缺目录：删掉即可，不能要求 moved == true。
                    // 若删除也失败（被占用），说明确实没法覆盖，再抛错。
                    try { Directory.Delete(rt, true); } catch { }
                    if (Directory.Exists(rt))
                        throw new IOException("运行库目录被占用，暂时无法覆盖");
                }
                else
                {
                    try { Directory.Move(rt, old); moved = true; } catch { }
                    if (!moved) throw new IOException("运行库目录被占用，暂时无法覆盖");
                }
            }

            try { Directory.Move(tmp, rt); }
            catch
            {
                if (moved) { try { Directory.Move(old, rt); } catch { } }
                throw;
            }
            try { if (Directory.Exists(old)) Directory.Delete(old, true); } catch { }
        }

        /// <summary>解压/首次启动时给个提示，避免用户以为没反应又点一次</summary>
        static void WithSplash(Action work)
        {
            var f = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.CenterScreen,
                ClientSize = new Size(380, 96),
                BackColor = Color.FromArgb(32, 35, 46),
                ShowInTaskbar = false,
                TopMost = true,
            };
            var l = new Label
            {
                Text = "正在释放运行库，首次启动需要几秒…",
                ForeColor = Color.FromArgb(230, 232, 238),
                Font = new Font("Microsoft YaHei UI", 9.5F),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
            };
            f.Controls.Add(l);
            f.Show();
            Application.DoEvents();
            try { work(); }
            finally { try { f.Close(); f.Dispose(); } catch { } }
        }

        static Assembly ResolveFromRuntime(object sender, ResolveEventArgs e)
        {
            try
            {
                string name = new AssemblyName(e.Name).Name + ".dll";
                string p = Path.Combine(Paths.RuntimeDir, name);
                if (File.Exists(p)) return Assembly.LoadFrom(p);
            }
            catch { }
            return null;
        }

        /// <summary>便携版 Data → %APPDATA%\BetterDDTDesktop\Data（只在目标为空时搬，不覆盖已有数据）</summary>
        static void MigrateData(string exeDir)
        {
            try
            {
                string oldDir = Path.Combine(exeDir, "Data");
                if (!Directory.Exists(oldDir)) return;
                if (Directory.GetFiles(Paths.DataDir).Length > 0) return;

                foreach (var f in Directory.GetFiles(oldDir))
                    File.Copy(f, Path.Combine(Paths.DataDir, Path.GetFileName(f)), true);
            }
            catch { }
        }
    }
}
