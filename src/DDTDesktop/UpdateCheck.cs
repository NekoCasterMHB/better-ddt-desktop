// 版本更新检测：源顺序 = 自建 Worker（ddt-update.orange-trees.com，大陆直连）→ Gitee 镜像（兜底）
//   全部失败 → 静默；结果缓存 Data\update.xml，12 小时内不重复请求
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

namespace DDTDesktop
{
    public class UpdateInfo
    {
        public bool Checked;        // 本次真的联网检查过
        public bool HasNew;         // 有比当前更新的版本
        public string Latest = "";  // 最新版本号（如 0.8.1）
        public string Url = "";     // 下载页（Release 页）
        public string Notes = "";
        public string Error = "";   // 检查失败原因（仅日志/关于页显示）
        public DateTime CheckedAt;
    }

    public static class UpdateCheck
    {
        const string WorkerApi = "https://ddt-update.orange-trees.com/version";
        const string GiteeApi = "https://gitee.com/api/v5/repos/rukann/better-ddt-desktop/contents/version.json";

        static string CachePath { get { return Paths.Data("update.xml"); } }

        /// <summary>当前版本号（去掉可能的 v 前缀）</summary>
        public static string Current
        {
            get { return AppInfo.Version.TrimStart('v', 'V'); }
        }

        /// <summary>上次检查结果（无缓存返回 null）</summary>
        public static UpdateInfo LoadCache()
        {
            try
            {
                if (!File.Exists(CachePath)) return null;
                var el = System.Xml.Linq.XElement.Load(CachePath);
                return new UpdateInfo
                {
                    Checked = true,
                    HasNew = (string)el.Attribute("HasNew") == "true",
                    Latest = (string)el.Attribute("Latest") ?? "",
                    Url = (string)el.Attribute("Url") ?? "",
                    Notes = "",
                    CheckedAt = (DateTime)el.Attribute("LastCheck"),
                };
            }
            catch { return null; }
        }

        /// <summary>距上次检查不足 12 小时且有缓存 → 直接用缓存结果（返回 null 表示"不用检查"）</summary>
        public static UpdateInfo RecentCache()
        {
            var c = LoadCache();
            if (c != null && (DateTime.Now - c.CheckedAt).TotalHours < 12) return c;
            return null;
        }

        /// <summary>后台检查（Gitee 唯一源）；回调在 UI 线程外触发，调用方自行 BeginInvoke</summary>
        public static void CheckAsync(Action<UpdateInfo> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                var r = CheckNow();
                try { done(r); } catch { }
            });
        }

        public static UpdateInfo CheckNow()
        {
            var r = new UpdateInfo { CheckedAt = DateTime.Now };

            string version = "", url = "", notes = "";
            string err = "";
            try { ParseWorker(GitGet(WorkerApi), ref version, ref url, ref notes); }
            catch (Exception ex) { err = "Worker: " + ex.Message; }

            if (version.Length == 0)
            {
                try { ParseGitee(GitGet(GiteeApi), ref version, ref url, ref notes); }
                catch (Exception ex) { r.Error = err + " / Gitee: " + ex.Message; }
            }

            r.Checked = true;
            r.Latest = version;
            r.Url = url;
            r.Notes = notes;
            if (version.Length > 0)
            {
                r.HasNew = Compare(version, Current) > 0;
                r.Error = "";
                SaveCache(r);
            }
            return r;
        }

        // ---------- 解析 ----------
        /// <summary>自建 Worker 的 /version：普通 JSON（非 base64）</summary>
        static void ParseWorker(string json, ref string version, ref string url, ref string notes)
        {
            var v = System.Text.RegularExpressions.Regex.Match(json, "\"version\"\\s*:\\s*\"([^\"]+)\"");
            if (!v.Success) throw new Exception("响应里没有 version");
            version = v.Groups[1].Value.TrimStart('v', 'V');
            var u = System.Text.RegularExpressions.Regex.Match(json, "\"url\"\\s*:\\s*\"([^\"]+)\"");
            url = u.Success ? u.Groups[1].Value : "";
        }

        static void ParseGitee(string json, ref string version, ref string url, ref string notes)
        {
            var b64 = System.Text.RegularExpressions.Regex.Match(json, "\"content\"\\s*:\\s*\"([^\"]+)\"");
            if (!b64.Success) throw new Exception("响应里没有 content");
            string txt = Encoding.UTF8.GetString(Convert.FromBase64String(b64.Groups[1].Value));
            var ver = System.Text.RegularExpressions.Regex.Match(txt, "\"version\"\\s*:\\s*\"([^\"]+)\"");
            var u = System.Text.RegularExpressions.Regex.Match(txt, "\"url\"\\s*:\\s*\"([^\"]+)\"");
            if (!ver.Success) throw new Exception("version.json 里没有 version");
            version = ver.Groups[1].Value.TrimStart('v', 'V');
            url = u.Success ? u.Groups[1].Value : "";
        }

        /// <summary>逐段数字比较：0.10.0 > 0.9.9；返回 >0 表示 a 更新</summary>
        public static int Compare(string a, string b)
        {
            var pa = a.Split('.');
            var pb = b.Split('.');
            for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
            {
                int x = i < pa.Length ? ToInt(pa[i]) : 0;
                int y = i < pb.Length ? ToInt(pb[i]) : 0;
                if (x != y) return x.CompareTo(y);
            }
            return 0;
        }

        static int ToInt(string s)
        {
            s = s.TrimStart('v', 'V');
            string d = "";
            foreach (char c in s) { if (c >= '0' && c <= '9') d += c; else break; }
            int v;
            return int.TryParse(d, out v) ? v : 0;
        }

        // ---------- 缓存 ----------
        static void SaveCache(UpdateInfo r)
        {
            try
            {
                new System.Xml.Linq.XElement("Update",
                    new System.Xml.Linq.XAttribute("LastCheck", r.CheckedAt),
                    new System.Xml.Linq.XAttribute("Latest", r.Latest ?? ""),
                    new System.Xml.Linq.XAttribute("HasNew", r.HasNew),
                    new System.Xml.Linq.XAttribute("Url", r.Url ?? "")).Save(CachePath);
            }
            catch { }
        }

        static string GitGet(string url)
        {
            try { ServicePointManagerSetup(); } catch { }
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "BetterDDTDesktop/" + AppInfo.Version;
            req.Timeout = 6000;
            req.ReadWriteTimeout = 6000;
            using (var resp = req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        static void ServicePointManagerSetup()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.Expect100Continue = true;
        }
    }
}
