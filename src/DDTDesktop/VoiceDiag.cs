// 语音输入诊断日志（Data/voice.log）：只记流程与长度，不记用户语音内容
using System;
using System.IO;

namespace DDTDesktop
{
    public static class VoiceDiag
    {
        public static bool Enabled = true;

        public static void Log(string msg)
        {
            if (!Enabled) return;
            try
            {
                string p = Paths.Data("voice.log");
                var fi = new FileInfo(p);
                if (fi.Exists && fi.Length > 512 * 1024) File.Delete(p);
                File.AppendAllText(p, DateTime.Now.ToString("MM-dd HH:mm:ss.fff") + " " + msg + Environment.NewLine);
            }
            catch { }
        }
    }
}
