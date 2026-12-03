// 诊断日志：统一写到 <Data>\<name>，任何异常都静默（日志不能影响主流程）
using System;
using System.IO;

namespace DDTDesktop
{
    static class Diag
    {
        static readonly object _lock = new object();

        public static void Log(string name, string line)
        {
            try
            {
                lock (_lock)
                {
                    Directory.CreateDirectory(Paths.DataDir);
                    File.AppendAllText(Paths.Data(name),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + line + Environment.NewLine);
                }
            }
            catch { }
        }
    }
}
