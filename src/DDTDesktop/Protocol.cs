// 多平台登录协议实现（完整逆向 + 实测验证）
// 平台：7road / 7road经典 / 4399 / 7k7k（共用 ddtgn-login.7road.net，路径与 KEY 不同）
// 文档: docs/protocol.md
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace DDTDesktop
{
    public static class Protocol
    {
        // 各平台签名 KEY（逆向自 DDTLoader.exe 的 UTF-16 字符串表）
        public const string Key = "DDT_CLIENT_7Road_aIYDUhblcYBSxvlupQVoVPFQLRRCGqAY";           // 7road / 7road经典
        public const string Key4399 = "DDT_CLIENT_4399_MfNnDZiGsFmdSyBXJyxkYZOVDQsPrPJc";
        public const string Key7k7k = "DDT_CLIENT_7k7k_qXwgVYThjNoJwwiucEATIuAqZbdyBCtE";
        public const string LoginHost = "ddtgn-login.7road.net";
        public const string LoginIp = "175.178.119.218"; // 直连 IP + Host 头，免受 hosts/DNS 影响

        private static readonly int[,] Swaps = { { 3, 13 }, { 4, 25 }, { 7, 19 }, { 10, 21 }, { 15, 29 } };

        public static string Transform(string hex)
        {
            var l = hex.ToCharArray();
            for (int i = 0; i < Swaps.GetLength(0); i++)
            {
                char t = l[Swaps[i, 0]];
                l[Swaps[i, 0]] = l[Swaps[i, 1]];
                l[Swaps[i, 1]] = t;
            }
            return new string(l);
        }

        /// <summary>平台 → (登录路径, 签名 KEY)</summary>
        public static void EndpointOf(string platform, out string path, out string key)
        {
            switch (platform)
            {
                case "4399":  path = "/Check4399Login.ashx";  key = Key4399; return;
                case "7k7k":  path = "/Check7k7kLogin.ashx";  key = Key7k7k; return;
                default:       path = "/Check7RoadLogin.ashx"; key = Key;     return; // 7road / 7road经典
            }
        }

        public static string ComputeSign(string user, string pass, string time)
        {
            return ComputeSign(user, pass, time, Key);
        }

        public static string ComputeSign(string user, string pass, string time, string key)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                byte[] b = md5.ComputeHash(Encoding.UTF8.GetBytes(user + pass + time + key));
                var sb = new StringBuilder(32);
                foreach (byte x in b) sb.Append(x.ToString("x2"));
                return Transform(sb.ToString());
            }
        }

        public static string Base64Encode(string s)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
        }

        public static string Base64Decode(string s)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
            catch { return ""; }
        }

        public class LoginResult
        {
            public bool Ok;
            public string Message = "";
            public string GameUrl = "";
            public bool ServerEmptyResponse; // 服务器返回空（账号状态异常）
        }

        // serverId: "100001"(1区) 等；platform: 7road / 7road经典 / 4399 / 7k7k
        public static LoginResult Login(string user, string pass, string serverId, string platform = "7road")
        {
            string path, key;
            EndpointOf(platform, out path, out key);
            string time = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            string sign = ComputeSign(user, pass, time, key);
            string qs = "username=" + Uri.EscapeDataString(user)
                      + "&password=" + Uri.EscapeDataString(pass)
                      + "&time=" + time
                      + "&serverid=" + Uri.EscapeDataString(serverId)
                      + "&sign=" + sign
                      + "&userkey=";

            string body = LoginRequest(path + "?" + qs);

            var result = new LoginResult();
            if (string.IsNullOrEmpty(body))
            {
                result.Ok = false;
                result.Message = "服务器无响应（账号可能状态异常，或网络问题）";
                result.ServerEmptyResponse = true;
                return result;
            }
            try
            {
                var doc = XElement.Parse(body);
                result.Ok = (string)doc.Attribute("value") == "true";
                result.Message = (string)doc.Attribute("message") ?? "";
                result.GameUrl = (string)doc.Attribute("url") ?? "";
                // URL 里 &amp; 转义还原
                result.GameUrl = result.GameUrl.Replace("&amp;", "&");
            }
            catch (Exception ex)
            {
                result.Ok = false;
                result.Message = "响应解析失败: " + ex.Message;
            }
            return result;
        }

        /// <summary>供外部模块用的登录服 GET（直连 IP + Host 头）</summary>
        public static string HttpGet(string url)
        {
            return HttpGetWithHostHeader(url, LoginHost);
        }

        /// <summary>
        /// 登录请求：直连 IP 优先（绕过 hosts/DNS），失败或空响应再回退域名。
        /// 官方一旦迁 IP，域名兜底可以让登录不整体失效。
        /// </summary>
        static string LoginRequest(string pathAndQuery)
        {
            try
            {
                string body = HttpGetWithHostHeader("http://" + LoginIp + pathAndQuery, LoginHost);
                if (!string.IsNullOrEmpty(body)) return body;
            }
            catch { }
            try
            {
                return HttpGetWithHostHeader("https://" + LoginHost + pathAndQuery, LoginHost);
            }
            catch { return ""; }
        }

        // 直连 IP + Host 头（绕过 hosts/DNS，也支持未来服务器迁移）
        static string HttpGetWithHostHeader(string url, string hostHeader)
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Host = hostHeader;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            req.UserAgent = "BetterDDTDesktop/" + AppInfo.Version;
            using (var resp = req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }
    }
}
