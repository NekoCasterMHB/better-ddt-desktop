// DDT Boss 开放接口 v1 客户端
//   网关：https://boss.ddt7road.cn/{zone}/api/open/v1/...
//   {zone} ∈ {123, 4, 5}；除 auth/send-code、auth/login 外均需 Authorization: Bearer <token>
//   所有请求统一带 X-Launcher-App: better_ddt_desktop
//   Token（ddt_lk_ 开头，30 天滑动）只存本机 Data\boss_token.txt
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace DDTDesktop
{
    public class BossApiException : Exception
    {
        public int Status;
        public string Code;
        public BossApiException(int status, string message, string code)
            : base(message)
        {
            Status = status;
            Code = code;
        }
    }

    public class BossClient
    {
        public const string BaseUrl = "https://boss.ddt7road.cn";
        public const string LauncherApp = "better_ddt_desktop";   // 会显示在玩家收到的授权邮件里

        public static readonly string[] Zones = { "123", "4", "5" };

        public string Token { get; private set; }
        public string QQ { get; private set; }
        public string Zone { get; private set; }
        /// <summary>登录时附带的邀请码，来自 Dataoss_referral.txt（不写死在代码/仓库里）</summary>
        public string ReferralCode { get; private set; }

        static BossClient _cur;
        public static BossClient Current { get { if (_cur == null) _cur = new BossClient(); return _cur; } }

        readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        static BossClient()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            try { ServicePointManager.Expect100Continue = false; } catch { }
        }

        string TokenPath { get { return Paths.Data("boss_token.txt"); } }
        string ZonePath { get { return Paths.Data("boss_zone.txt"); } }
        string ReferralPath { get { return Paths.Data("boss_referral.txt"); } }

        BossClient()
        {
            Zone = "123";
            ReferralCode = "";
            Load();
        }

        void Load()
        {
            try
            {
                if (File.Exists(TokenPath))
                {
                    var lines = File.ReadAllLines(TokenPath);
                    if (lines.Length > 0) Token = lines[0].Trim();
                    if (lines.Length > 1) QQ = lines[1].Trim();
                }
                if (File.Exists(ZonePath))
                {
                    string z = File.ReadAllText(ZonePath).Trim();
                    if (z == "123" || z == "4" || z == "5") Zone = z;
                }
                // 优先本机 Dataoss_referral.txt（可覆盖），否则用 exe 内嵌的默认邀请码
                if (File.Exists(ReferralPath))
                {
                    string r = File.ReadAllText(ReferralPath).Trim();
                    if (r.Length > 0 && r.Length <= 32) ReferralCode = r;
                }
                if (string.IsNullOrEmpty(ReferralCode))
                {
                    try
                    {
                        using (var st = typeof(BossClient).Assembly.GetManifestResourceStream("boss_referral.txt"))
                        {
                            if (st != null)
                                using (var sr = new StreamReader(st, Encoding.UTF8))
                                {
                                    string r = sr.ReadToEnd().Trim();
                                    if (r.Length > 0 && r.Length <= 32) ReferralCode = r;
                                }
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        public static string ZoneLabel(string zone)
        {
            if (zone == "123") return "1-3 合区";
            if (zone == "4") return "4 区";
            if (zone == "5") return "5 区";
            return zone;
        }

        public static int ZoneIndex(string zone)
        {
            for (int i = 0; i < Zones.Length; i++) if (Zones[i] == zone) return i;
            return 0;
        }

        public void SelectZone(string zone)
        {
            if (zone != "123" && zone != "4" && zone != "5") return;
            Zone = zone;
            try { File.WriteAllText(ZonePath, zone); } catch { }
        }

        void SaveToken(string token, string qq)
        {
            Token = token;
            QQ = qq;
            try { File.WriteAllText(TokenPath, token + Environment.NewLine + qq, Encoding.UTF8); } catch { }
        }

        public void Logout()
        {
            Token = null;
            QQ = null;
            try { if (File.Exists(TokenPath)) File.Delete(TokenPath); } catch { }
        }

        public bool LoggedIn { get { return !string.IsNullOrEmpty(Token); } }

        // ---------------- HTTP ----------------

        string Request(string method, string endpoint, object body, bool auth)
        {
            return RequestRaw(method, BaseUrl + "/" + Zone + "/api/open/v1/" + endpoint, body, auth, true);
        }

        /// <summary>区服官网的公开余量（无需登录，不带 X-Launcher-App）</summary>
        public Dictionary<string, object> GetPublicAvailability()
        {
            string host = Zone == "123" ? "boss123" : Zone == "4" ? "boss4" : "boss5";
            string url = "https://" + host + ".ddt7road.cn/api/v1/public/boss-availability";
            return ParseObj(RequestRaw("GET", url, null, false, false));
        }

        string RequestRaw(string method, string url, object body, bool auth, bool appHeader)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 20000;
            req.ContentType = "application/json; charset=utf-8";
            req.Accept = "application/json";
            req.UserAgent = "BetterDDTDesktop/" + AppInfo.Version;
            if (appHeader) req.Headers["X-Launcher-App"] = LauncherApp;
            if (auth && !string.IsNullOrEmpty(Token)) req.Headers["Authorization"] = "Bearer " + Token;

            string payload = body == null ? null : _json.Serialize(body);
            if (payload != null)
            {
                var data = Encoding.UTF8.GetBytes(payload);
                req.ContentLength = data.Length;
                using (var s = req.GetRequestStream()) s.Write(data, 0, data.Length);
            }

            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var rs = resp.GetResponseStream())
                using (var sr = new StreamReader(rs, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException ex)
            {
                var resp = ex.Response as HttpWebResponse;
                string text = "";
                if (resp != null)
                {
                    try
                    {
                        using (var rs = resp.GetResponseStream())
                        using (var sr = new StreamReader(rs, Encoding.UTF8)) text = sr.ReadToEnd();
                    }
                    catch { }
                }
                int status = resp == null ? 0 : (int)resp.StatusCode;
                string msg = "", code = null;
                try
                {
                    var d = _json.DeserializeObject(text) as Dictionary<string, object>;
                    if (d != null)
                    {
                        msg = Str(d, "message") ?? Str(d, "error");
                        code = Str(d, "error_code");
                    }
                }
                catch { }
                if (string.IsNullOrEmpty(msg)) msg = status == 0 ? ex.Message : "HTTP " + status;
                throw new BossApiException(status, msg, code);
            }
        }

        string RequestAuth(string method, string endpoint, object body)
        {
            return Request(method, endpoint, body, true);
        }

        // ---------------- 接口 ----------------

        public void SendCode(string qq)
        {
            Request("POST", "auth/send-code", new { qq_id = qq }, false);
        }

        /// <summary>验证码登录；referral_code 仅在注册/首次登录时有意义</summary>
        public void Login(string qq, string code, string referralCode)
        {
            var body = new Dictionary<string, object>
            {
                { "qq_id", qq },
                { "verification_code", code },
            };
            if (!string.IsNullOrEmpty(referralCode)) body["referral_code"] = referralCode;

            string text = Request("POST", "auth/login", body, false);
            var d = ParseObj(text);
            string token = Str(d, "token");
            if (string.IsNullOrEmpty(token)) throw new BossApiException(0, "登录响应里没有 token", "NO_TOKEN");
            SaveToken(token, qq);
        }

        public Dictionary<string, object> Me()
        {
            return ParseObj(RequestAuth("GET", "me", null));
        }

        public Dictionary<string, object> CreateOrder(int channel, int roomNo, string password, string requestId)
        {
            return ParseObj(RequestAuth("POST", "orders", new
            {
                channel = channel,
                room_no = roomNo,
                room_password = password ?? "",
                request_id = requestId,
            }));
        }

        public Dictionary<string, object> GetOrder(long orderId)
        {
            return ParseObj(RequestAuth("GET", "orders/" + orderId, null));
        }

        public Dictionary<string, object> CancelOrder(long orderId)
        {
            return ParseObj(RequestAuth("POST", "orders/" + orderId + "/cancel", null));
        }

        public Dictionary<string, object> ListOrders(int limit, int offset)
        {
            return ParseObj(RequestAuth("GET", "orders?limit=" + limit + "&offset=" + offset, null));
        }

        // ---------------- JSON 工具 ----------------

        Dictionary<string, object> ParseObj(string text)
        {
            object raw;
            try { raw = _json.DeserializeObject(text); }
            catch { return new Dictionary<string, object>(); }
            var d = raw as Dictionary<string, object>;
            if (d == null) return new Dictionary<string, object>();
            var data = Get(d, "data") as Dictionary<string, object>;
            return data ?? d;
        }

        public static object Get(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v;
            return d.TryGetValue(key, out v) ? v : null;
        }

        public static string Str(Dictionary<string, object> d, string key)
        {
            var v = Get(d, key);
            return v == null ? null : Convert.ToString(v);
        }

        public static double Num(Dictionary<string, object> d, string key, double def)
        {
            var v = Get(d, key);
            if (v == null) return def;
            try { return Convert.ToDouble(v); } catch { return def; }
        }

        public static bool Bool(Dictionary<string, object> d, string key)
        {
            var v = Get(d, key);
            if (v == null) return false;
            try { return Convert.ToBoolean(v); } catch { return false; }
        }

        public static Dictionary<string, object> Obj(Dictionary<string, object> d, string key)
        {
            return Get(d, key) as Dictionary<string, object>;
        }

        public static object[] Arr(Dictionary<string, object> d, string key)
        {
            return Get(d, key) as object[];
        }

        // 兼容旧调用名
        public static string StrOf(Dictionary<string, object> d, string key) { return Str(d, key); }
        public static double NumOf(Dictionary<string, object> d, string key, double def) { return Num(d, key, def); }
        public static Dictionary<string, object> ObjOf(Dictionary<string, object> d, string key) { return Obj(d, key); }
        public static object RawOf(Dictionary<string, object> d, string key) { return Get(d, key); }
    }
}
