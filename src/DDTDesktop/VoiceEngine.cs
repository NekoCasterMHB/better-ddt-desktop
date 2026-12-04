// 语音输入引擎：sherpa-onnx + SenseVoiceSmall int8 离线识别（x64 CLI 进程）+ winmm 录音
//   引擎/模型按需下载到 Data\voice；识别完全离线，只有首次下载需要联网
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace DDTDesktop
{
    public class VoiceEngine
    {
        static VoiceEngine()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            try { ServicePointManager.Expect100Continue = false; } catch { }
        }

        // 引擎：sherpa-onnx v2.0.3 Windows x64 发行包（含 sherpa-onnx-offline.exe）
        public const string EngineUrl = "https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.3/sherpa-onnx-v2.0.3-win-x64-shared-MD-Release.tar.bz2";
        // 模型：SenseVoiceSmall int8（中/英/日/韩/粤，带标点）
        public const string ModelUrl = "https://hf-mirror.com/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17/resolve/main/model.int8.onnx";
        public const string ModelUrl2 = "https://huggingface.co/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17/resolve/main/model.int8.onnx";
        public const string TokensUrl = "https://hf-mirror.com/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17/resolve/main/tokens.txt";
        public const string TokensUrl2 = "https://huggingface.co/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17/resolve/main/tokens.txt";

        const long EngineSize = 27162680L;
        const long ModelSize = 239233841L;
        const long TokensSize = 315894L;
        public const long TotalSize = EngineSize + ModelSize + TokensSize;

        public static string Root { get { return Path.Combine(Paths.DataDir, "voice"); } }
        /// <summary>引擎解压根目录（压缩包解开是 sherpa-onnx-vX-win-x64-…\bin）</summary>
        static string EngineBase { get { return Path.Combine(Root, "sherpa"); } }
        /// <summary>模型目录：model.int8.onnx + tokens.txt</summary>
        public static string ModelDir { get { return Path.Combine(Root, "sensevoice"); } }
        static string ModelFile { get { return Path.Combine(ModelDir, "model.int8.onnx"); } }
        static string TokensFile { get { return Path.Combine(ModelDir, "tokens.txt"); } }

        /// <summary>找到 sherpa-onnx-offline.exe 所在目录，找不到返回空串</summary>
        static string EngineDir
        {
            get
            {
                try
                {
                    string p = Path.Combine(EngineBase, "bin", "sherpa-onnx-offline.exe");
                    if (File.Exists(p)) return Path.Combine(EngineBase, "bin");
                    if (!Directory.Exists(EngineBase)) return "";
                    foreach (string d in Directory.GetDirectories(EngineBase))
                    {
                        string q = Path.Combine(d, "bin", "sherpa-onnx-offline.exe");
                        if (File.Exists(q)) return Path.Combine(d, "bin");
                    }
                }
                catch { }
                return "";
            }
        }

        static string EngineExe { get { string d = EngineDir; return d.Length == 0 ? "" : Path.Combine(d, "sherpa-onnx-offline.exe"); } }

        public static bool Ready
        {
            get
            {
                try
                {
                    return EngineExe.Length > 0 && File.Exists(ModelFile) && File.Exists(TokensFile);
                }
                catch { return false; }
            }
        }

        public static long DownloadedBytes
        {
            get
            {
                long n = 0;
                try { if (EngineExe.Length > 0) n += EngineSize; } catch { }
                try { if (File.Exists(ModelFile)) n += ModelSize; } catch { }
                try { if (File.Exists(TokensFile)) n += TokensSize; } catch { }
                return n;
            }
        }

        /// <summary>下载并安装引擎与模型（后台线程调用）</summary>
        public static void Download(Action<double> progress, Action done, Action<string> fail)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Directory.CreateDirectory(Root);
                    Directory.CreateDirectory(ModelDir);

                    if (EngineExe.Length == 0)
                    {
                        string archive = Path.Combine(Root, "sherpa-win-x64.tar.bz2");
                        DownloadOne(EngineUrl, archive, delegate (double p) { Report(progress, 0, EngineSize, p); }, 20 * 1024 * 1024);
                        ExtractTarBz2(archive, EngineBase);
                        TryDelete(archive);
                        if (EngineExe.Length == 0) throw new Exception("引擎解压后未找到 sherpa-onnx-offline.exe");
                    }

                    if (!File.Exists(ModelFile))
                        DownloadWithFallback(ModelUrl, ModelUrl2, ModelFile,
                            delegate (double p) { Report(progress, EngineSize, ModelSize, p); }, 200L * 1024 * 1024);

                    if (!File.Exists(TokensFile))
                        DownloadWithFallback(TokensUrl, TokensUrl2, TokensFile,
                            delegate (double p) { Report(progress, EngineSize + ModelSize, TokensSize, p); }, 100 * 1024);

                    if (done != null) done();
                }
                catch (Exception ex)
                {
                    if (fail != null) fail(ex.Message);
                }
            });
        }

        static void Report(Action<double> p, long baseBytes, long fileSize, double fileFrac)
        {
            if (p == null) return;
            p(Math.Max(0, Math.Min(1, (baseBytes + fileSize * fileFrac) / TotalSize)));
        }

        /// <summary>镜像失败时回退官方源；下载到 .part，校验大小后原子替换</summary>
        static void DownloadWithFallback(string url1, string url2, string target, Action<double> progress, long minBytes)
        {
            Exception last = null;
            string[] urls = url1 == url2 ? new[] { url1 } : new[] { url1, url2 };
            foreach (string url in urls)
            {
                try
                {
                    DownloadOne(url, target, progress, minBytes);
                    return;
                }
                catch (Exception ex)
                {
                    last = ex;
                    try { if (File.Exists(target + ".part")) File.Delete(target + ".part"); } catch { }
                }
            }
            throw last ?? new Exception("下载失败");
        }

        static void DownloadOne(string url, string target, Action<double> progress, long minBytes)
        {
            string part = target + ".part";
            try { if (File.Exists(part)) File.Delete(part); } catch { }

            Uri uri = new Uri(url);
            HttpWebResponse resp = null;
            // WebClient 不认 308（hf-mirror 会返回 308），这里手动跟重定向
            for (int hop = 0; hop < 6; hop++)
            {
                var req = (HttpWebRequest)WebRequest.Create(uri);
                req.UserAgent = "BetterDDTDesktop/" + AppInfo.Version;
                req.AllowAutoRedirect = false;
                req.Timeout = 60000;
                req.ReadWriteTimeout = 120000;
                try
                {
                    resp = (HttpWebResponse)req.GetResponse();
                }
                catch (WebException wex)
                {
                    var er = wex.Response as HttpWebResponse;
                    if (er == null) throw;
                    resp = er;
                }

                int code = (int)resp.StatusCode;
                if (code == 301 || code == 302 || code == 303 || code == 307 || code == 308)
                {
                    string loc = resp.Headers["Location"];
                    resp.Close();
                    if (string.IsNullOrEmpty(loc)) throw new Exception("重定向缺少 Location（" + code + "）");
                    uri = new Uri(uri, loc);
                    continue;
                }
                break;
            }
            if (resp == null) throw new Exception("下载失败：无响应");
            if ((int)resp.StatusCode != 200)
            {
                int code = (int)resp.StatusCode;
                resp.Close();
                throw new Exception("下载失败：HTTP " + code);
            }

            long total = resp.ContentLength;
            long got = 0;
            try
            {
                using (var input = resp.GetResponseStream())
                using (var fs = File.Create(part))
                {
                    var buf = new byte[64 * 1024];
                    int n;
                    while ((n = input.Read(buf, 0, buf.Length)) > 0)
                    {
                        fs.Write(buf, 0, n);
                        got += n;
                        if (total > 0 && progress != null) progress(got / (double)total);
                    }
                }
            }
            finally { try { resp.Close(); } catch { } }

            if (got < minBytes) throw new Exception("下载文件不完整（" + got + " 字节）");
            try { if (File.Exists(target)) File.Delete(target); } catch { }
            File.Move(part, target);
        }

        /// <summary>用系统自带 tar.exe 解压 .tar.bz2（Win10 1803+）</summary>
        static void ExtractTarBz2(string archive, string dest)
        {
            Directory.CreateDirectory(dest);
            var psi = new ProcessStartInfo("tar.exe", "-xjf \"" + archive + "\" -C \"" + dest + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (var p = Process.Start(psi))
            {
                string err = p.StandardError.ReadToEnd();
                p.StandardOutput.ReadToEnd();
                p.WaitForExit(180000);
                if (p.ExitCode != 0)
                    throw new Exception("解压引擎失败：" + (string.IsNullOrEmpty(err) ? "tar 退出码 " + p.ExitCode : err.Trim()));
            }
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        // ---------------- 录音 ----------------

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct WAVEFORMATEX
        {
            public short wFormatTag, nChannels;
            public int nSamplesPerSec, nAvgBytesPerSec;
            public short nBlockAlign, wBitsPerSample, cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WAVEHDR
        {
            public IntPtr lpData;
            public int dwBufferLength, dwBytesRecorded;
            public IntPtr dwUser;
            public int dwFlags, dwLoops;
            public IntPtr lpNext, reserved;
        }

        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, uint id, ref WAVEFORMATEX fmt, IntPtr cb, IntPtr inst, uint flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInStop(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);

        IntPtr _hWave = IntPtr.Zero;
        IntPtr _hdrPtr = IntPtr.Zero;
        IntPtr _bufPtr = IntPtr.Zero;
        int _bufSize;
        bool _recording;

        public bool IsRecording { get { return _recording; } }

        /// <summary>实时输入音量 0~1（取最近 100ms 的 RMS，用于信号格动画）</summary>
        public float Level
        {
            get
            {
                try
                {
                    if (!_recording || _bufPtr == IntPtr.Zero || _hdrPtr == IntPtr.Zero) return 0;
                    var hdr = (WAVEHDR)Marshal.PtrToStructure(_hdrPtr, typeof(WAVEHDR));
                    int bytes = Math.Min(hdr.dwBytesRecorded, _bufSize);
                    if (bytes < 320) return 0;
                    int n = Math.Min(bytes, 3200);          // 100ms @16k/16bit
                    int start = bytes - n;
                    var buf = new byte[n];
                    Marshal.Copy(new IntPtr(_bufPtr.ToInt64() + start), buf, 0, n);
                    double sum = 0;
                    int cnt = n / 2;
                    for (int i = 0; i + 1 < n; i += 2)
                    {
                        short s = (short)(buf[i] | (buf[i + 1] << 8));
                        sum += (double)s * s;
                    }
                    double rms = Math.Sqrt(sum / Math.Max(1, cnt));
                    return (float)Math.Min(1.0, rms / 4000.0);
                }
                catch { return 0; }
            }
        }

        /// <summary>开始录音（16k / 16bit / 单声道）</summary>
        public bool StartRecording(out string err)
        {
            err = null;
            if (_recording) return true;
            try
            {
                var fmt = new WAVEFORMATEX
                {
                    wFormatTag = 1,
                    nChannels = 1,
                    nSamplesPerSec = 16000,
                    nAvgBytesPerSec = 16000 * 2,
                    nBlockAlign = 2,
                    wBitsPerSample = 16,
                    cbSize = 0,
                };
                int r = waveInOpen(out _hWave, 0, ref fmt, IntPtr.Zero, IntPtr.Zero, 0);
                if (r != 0)
                {
                    _hWave = IntPtr.Zero;
                    err = "无法打开麦克风（" + r + "）";
                    return false;
                }

                _bufSize = 16000 * 2 * 120;   // 最多 120 秒
                _bufPtr = Marshal.AllocHGlobal(_bufSize);
                var hdr = new WAVEHDR { lpData = _bufPtr, dwBufferLength = _bufSize };
                _hdrPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WAVEHDR)));
                Marshal.StructureToPtr(hdr, _hdrPtr, false);

                waveInPrepareHeader(_hWave, _hdrPtr, Marshal.SizeOf(typeof(WAVEHDR)));
                waveInAddBuffer(_hWave, _hdrPtr, Marshal.SizeOf(typeof(WAVEHDR)));
                waveInStart(_hWave);
                _recording = true;
                return true;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                try { if (_hWave != IntPtr.Zero) waveInClose(_hWave); } catch { }
                _hWave = IntPtr.Zero;
                return false;
            }
        }

        /// <summary>停止录音并识别；回调在后台线程返回识别文本（可能为空串）</summary>
        public void StopAndRecognize(Action<string> done)
        {
            string wavPath = StopRecording();
            if (string.IsNullOrEmpty(wavPath))
            {
                VoiceDiag.Log("stop: 录音为空（太短或麦克风没数据）");
                if (done != null) done("");
                return;
            }
            VoiceDiag.Log("stop: wav 已生成，开始识别");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string text = "";
                try { text = Recognize(wavPath); } catch { }
                TryDelete(wavPath);
                if (done != null) done(text);
            });
        }

        string StopRecording()
        {
            if (!_recording) return null;
            _recording = false;
            int recorded = 0;
            try
            {
                waveInStop(_hWave);
                waveInReset(_hWave);
                var hdr = (WAVEHDR)Marshal.PtrToStructure(_hdrPtr, typeof(WAVEHDR));
                recorded = hdr.dwBytesRecorded;
                waveInUnprepareHeader(_hWave, _hdrPtr, Marshal.SizeOf(typeof(WAVEHDR)));
            }
            catch { }
            try { if (_hWave != IntPtr.Zero) waveInClose(_hWave); } catch { }
            _hWave = IntPtr.Zero;
            try { if (_hdrPtr != IntPtr.Zero) Marshal.FreeHGlobal(_hdrPtr); } catch { }
            _hdrPtr = IntPtr.Zero;

            string path = Path.Combine(Path.GetTempPath(), "ddt_voice_" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                if (recorded < 1600) recorded = 0;   // 太短直接放弃
                using (var fs = File.Create(path))
                {
                    using (var bw = new BinaryWriter(fs, Encoding.ASCII))
                    {
                        int dataLen = recorded;
                        bw.Write(new[] { 'R', 'I', 'F', 'F' });
                        bw.Write(36 + dataLen);
                        bw.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                        bw.Write(16);
                        bw.Write((short)1);
                        bw.Write((short)1);
                        bw.Write(16000);
                        bw.Write(16000 * 2);
                        bw.Write((short)2);
                        bw.Write((short)16);
                        bw.Write(new[] { 'd', 'a', 't', 'a' });
                        bw.Write(dataLen);
                        if (dataLen > 0)
                        {
                            var data = new byte[dataLen];
                            Marshal.Copy(_bufPtr, data, 0, dataLen);
                            bw.Write(data);
                        }
                    }
                }
            }
            catch { }
            try { if (_bufPtr != IntPtr.Zero) Marshal.FreeHGlobal(_bufPtr); } catch { }
            _bufPtr = IntPtr.Zero;

            if (recorded == 0) { TryDelete(path); return null; }
            return path;
        }

        /// <summary>调用 sherpa-onnx-offline.exe 识别 16k 单声道 WAV</summary>
        public static string Recognize(string wavPath)
        {
            string exe = EngineExe;
            if (exe.Length == 0 || !File.Exists(ModelFile) || !File.Exists(TokensFile))
            {
                VoiceDiag.Log("recognize: 引擎/模型缺失 exe=" + (exe.Length > 0) + " model=" + File.Exists(ModelFile) + " tokens=" + File.Exists(TokensFile));
                return "";
            }
            try
            {
                string args = "--tokens=\"" + TokensFile + "\""
                    + " --sense-voice-model=\"" + ModelFile + "\""
                    + " --sense-voice-language=zh"
                    + " --sense-voice-use-itn=true"
                    + " --num-threads=2"
                    + " \"" + wavPath + "\"";
                var psi = new ProcessStartInfo(exe, args)
                {
                    WorkingDirectory = EngineDir,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                };
                using (var p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit(120000);
                    VoiceDiag.Log("recognize: exit=" + p.ExitCode + " stdout=" + (stdout == null ? 0 : stdout.Length) + " stderr=" + (stderr == null ? 0 : stderr.Length));
                    // CLI 可能混日志，取最后一段 JSON
                    int a = stdout.LastIndexOf('{'), b = stdout.LastIndexOf('}');
                    if (a < 0 || b <= a) return "";
                    string json = stdout.Substring(a, b - a + 1);
                    var d = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                    if (d == null) return "";
                    object t;
                    string text = d.TryGetValue("text", out t) && t != null ? Convert.ToString(t) : "";
                    text = CleanText(text);
                    VoiceDiag.Log("recognize: textLen=" + (text == null ? 0 : text.Length));
                    return text;
                }
            }
            catch { return ""; }
        }

        /// <summary>去掉换行/首尾空白（SenseVoice 自带标点，不需要去分词空格）</summary>
        static string CleanText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            while (s.IndexOf("  ") >= 0) s = s.Replace("  ", " ");
            return s;
        }
    }
}
