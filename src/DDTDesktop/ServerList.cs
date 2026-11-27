// 真实服务器列表：按渠道从官方来源获取，全部经登录服务实测校验
//   7road / 7road经典 → 向登录接口逐个验证区号（100001 起，登录服返回「该区号不存在」即为无效）
//   4399              → web.4399.com/ddt/select_server.html 静态内嵌全部服（sid="S848"，serverid=848）
//   7k7k              → 无公开列表，兜底 1-10 区（可手填任意 ID）
// 结果缓存 12 小时（Data\servers_<渠道>.xml）
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace DDTDesktop
{
    public class ServerEntry
    {
        public int Num;        // 区号
        public string Name;    // 服名（无官方名时为空）
        public string Id;      // 登录用 serverid
        public string Title;   // 下拉框显示文本

        public override string ToString() { return Title; }
    }

    public static class ServerList
    {
        public static string LastError = "";
        /// <summary>最近一次 Get 是否拿到了真实（非兜底）列表</summary>
        public static bool LastReal;

        const string WanPage = "https://ddt.wan.com/server/index.html";
        const string Page4399 = "http://web.4399.com/ddt/select_server.html";

        static string CachePath(string platform)
        {
            string safe = platform.Replace("经", "j").Replace("典", "d");
            return Paths.Data("servers_" + safe + ".xml");
        }

        public static List<ServerEntry> Get(string platform, bool forceRefresh = false)
        {
            LastError = "";
            LastReal = false;
            string cache = CachePath(platform);
            try
            {
                if (!forceRefresh && File.Exists(cache))
                {
                    if ((DateTime.Now - new FileInfo(cache).LastWriteTime).TotalHours < 12)
                    {
                        var cached = ParseCache(cache);
                        if (cached.Count > 0) { LastReal = true; return cached; }
                    }
                }
            }
            catch { }

            List<ServerEntry> list;
            switch (platform)
            {
                case "4399": list = Fetch4399(); break;
                case "7road":
                case "7road经典": list = Probe7RoadZones(); break;
                default: list = new List<ServerEntry>(); break;   // 7k7k 无公开列表
            }

            LastReal = list.Count > 0;
            if (list.Count > 0)
            {
                try { SaveCache(cache, list); } catch { }
            }
            else
            {
                LastError = LastError.Length == 0 ? "该渠道没有公开服务器列表" : LastError;
                list = Builtin(platform);
            }
            return list;
        }

        // ---------- 7road / 7road经典：向登录服逐个验证区号 ----------
        // 区号 N → serverid "1000NN"（N=1 → 100001）。登录服对无效区号返回「该区号不存在」。
        static List<ServerEntry> Probe7RoadZones()
        {
            var result = new List<ServerEntry>();
            int miss = 0;
            for (int n = 1; n <= 300 && miss < 8; n++)
            {
                string id = "1000" + n.ToString("00");
                if (ZoneExists(id, "7road"))
                {
                    miss = 0;
                    result.Add(new ServerEntry
                    {
                        Num = n,
                        Name = "",
                        Id = id,
                        Title = n + "区（" + id + "）",
                    });
                }
                else miss++;
            }
            if (result.Count == 0) LastError = "7road 区号探测失败";
            return result;
        }

        /// <summary>用假账号走一次登录请求，只看区号是否被服务端认可（不会真正登录任何账号）</summary>
        static bool ZoneExists(string serverId, string platform)
        {
            try
            {
                string path, key;
                Protocol.EndpointOf(platform, out path, out key);
                string time = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
                string sign = Protocol.ComputeSign("probe_zone_check", "probe_zone_check", time, key);
                string qs = "username=probe_zone_check&password=probe_zone_check&time=" + time
                          + "&serverid=" + Uri.EscapeDataString(serverId) + "&sign=" + sign + "&userkey=";
                string body = Protocol.HttpGet("http://175.178.119.218" + path + "?" + qs);
                return body.Length > 0 && !body.Contains("该区号不存在");
            }
            catch { return false; }
        }

        // ---------- 4399：select_server.html 静态内嵌全部服 ----------
        static List<ServerEntry> Fetch4399()
        {
            var result = new List<ServerEntry>();
            string html;
            try
            {
                html = HttpGet(Page4399);
            }
            catch (Exception ex) { LastError = "4399 列表下载失败: " + ex.Message; return result; }

            try
            {
                var items = Regex.Matches(html,
                    "<li[^>]*sid=\"S(\\d+)\"[^>]*>.*?<span class=\"ser_m[^\"]*\">\\s*([^<]+?)\\s*</span>",
                    RegexOptions.Singleline);
                var seen = new HashSet<int>();
                foreach (Match m in items)
                {
                    int num;
                    if (!int.TryParse(m.Groups[1].Value, out num)) continue;
                    if (!seen.Add(num)) continue;
                    string name = m.Groups[2].Value.Replace("&nbsp;", " ");
                    name = Regex.Replace(name, "\\s+", " ").Trim();
                    result.Add(new ServerEntry
                    {
                        Num = num,
                        Name = name,
                        Id = num.ToString(),
                        Title = "S" + num + " " + name,
                    });
                }
                if (result.Count == 0) LastError = "4399 页面里没解析到服务器";
            }
            catch (Exception ex) { LastError = "4399 解析失败: " + ex.Message; }
            return result;
        }

        static string HttpGet(string url)
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) BetterDDTDesktop/" + AppInfo.Version;
            req.Timeout = 10000;
            req.ReadWriteTimeout = 10000;
            using (var resp = req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }

        // ---------- 兜底 ----------
        public static List<ServerEntry> Builtin(string platform)
        {
            var list = new List<ServerEntry>();
            bool numeric = platform == "4399" || platform == "7k7k";
            for (int i = 1; i <= 10; i++)
            {
                list.Add(new ServerEntry
                {
                    Num = i,
                    Id = numeric ? i.ToString() : "1000" + i.ToString("00"),
                    Name = "第" + i + "区",
                    Title = i + "区",
                });
            }
            return list;
        }

        // ---------- 缓存 ----------
        static void SaveCache(string path, List<ServerEntry> list)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<Servers>");
            foreach (var s in list)
                sb.AppendLine(string.Format("  <S Num=\"{0}\" Id=\"{1}\" Title=\"{2}\" Name=\"{3}\" />",
                    s.Num, s.Id, System.Security.SecurityElement.Escape(s.Title),
                    System.Security.SecurityElement.Escape(s.Name)));
            sb.AppendLine("</Servers>");
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        static List<ServerEntry> ParseCache(string path)
        {
            var list = new List<ServerEntry>();
            var doc = System.Xml.Linq.XElement.Load(path);
            foreach (var el in doc.Elements("S"))
            {
                list.Add(new ServerEntry
                {
                    Num = (int)el.Attribute("Num"),
                    Id = (string)el.Attribute("Id"),
                    Name = (string)el.Attribute("Name") ?? "",
                    Title = (string)el.Attribute("Title") ?? "",
                });
            }
            return list;
        }
    }
}
