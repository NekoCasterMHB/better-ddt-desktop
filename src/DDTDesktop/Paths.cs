// 统一路径：单文件模式把运行库放 LOCALAPPDATA、数据放 APPDATA；文件夹模式仍就近存放
using System;
using System.IO;

namespace DDTDesktop
{
    public static class Paths
    {
        /// <summary>exe 所在目录</summary>
        public static string ExeDir { get; private set; }

        /// <summary>libcef.dll / CefSharp*.dll / flash 所在目录（单文件模式 = 释放出来的运行库目录）</summary>
        public static string RuntimeDir { get; private set; }

        /// <summary>账号、设置、备忘录、日志</summary>
        public static string DataDir { get; private set; }

        /// <summary>CEF 缓存（体积大，单文件模式放 LOCALAPPDATA）</summary>
        public static string CacheDir { get; private set; }

        public static bool SingleFile { get; private set; }

        public static string FlashPath { get { return Path.Combine(RuntimeDir, "flash", "pepflashplayer.dll"); } }

        public static void Init(string runtimeDir, bool singleFile)
        {
            ExeDir = AppDomain.CurrentDomain.SetupInformation.ApplicationBase;
            RuntimeDir = runtimeDir;
            SingleFile = singleFile;

            if (singleFile)
            {
                DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                       "BetterDDTDesktop", "Data");
                CacheDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                        "BetterDDTDesktop", "cefcache");
            }
            else
            {
                DataDir = Path.Combine(ExeDir, "Data");
                CacheDir = Path.Combine(ExeDir, "cefcache");
            }
            try { Directory.CreateDirectory(DataDir); } catch { }
            try { Directory.CreateDirectory(CacheDir); } catch { }
        }

        /// <summary>Data 目录下的文件</summary>
        public static string Data(string name)
        {
            return Path.Combine(DataDir, name);
        }
    }
}
