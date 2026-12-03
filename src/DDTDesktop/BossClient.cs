// Boss 战下单 API 客户端（依据 docs：boss123.ddt7road.cn /api/v1）
// · 所有响应统一解包 data/result/order
// · 任意业务接口 401 → 先 refresh 再重放一次
// · token 存 Data\boss_token.txt（第一行 token，第二行 QQ）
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
        public const string BaseUrl = "https://boss123.ddt7road.cn/api/v1";
        public const string ReferralCode = "JG8M9VAFMR";

        public string Token { get; private set; }
        public string QQ { get; private set; }

        static BossClient _cur;
        public static BossClient Current { get { if (_cur == null) _cur = new BossClient(); return _cur; } }

        readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        static BossClient()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }   // TLS 1.2
            try { ServicePointManager.Expect100Continue = false; } catch { }
        }

        string TokenPath { get { return Paths.Data("boss_token.txt"); } }

        BossClient() { Load(); }

        void Load()
        {
            try
            {
                if (!File.Exists(TokenPath)) return;
                var lines = File.ReadAllLines(TokenPath);
                if (lines.Length > 0) Token = lines[0].Trim();
                if (lines.Length > 1) QQ = lines[1].Trim();
            }
            catch { }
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

        string Request(string method, string path, object body, bool auth, bool absolute = false, bool visitor = false)
        {
            string url = absolute ? path : BaseUrl + path;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 20000;
            req.ContentType = "application/json; charset=utf-8";
            req.Accept = "application/json";
            req.UserAgent = "BetterDDTDesktop/" + AppInfo.Version;
            if (auth && !string.IsNullOrEmpty(Token)) req.Headers["Authorization"] = "Bearer " + Token;
            if (visitor) req.Headers["Visitorid"] = VisitorId();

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
                string msg = text, code = null;
                try
                {
                    var d = _json.DeserializeObject(text) as Dictionary<string, object>;
                    if (d != null)
                    {
                        msg = Str(d, "error") ?? Str(d, "message") ?? Str(d, "detail") ?? text;
                        code = Str(d, "error_code") ?? Str(d, "code");
                    }
                }
                catch { }
                if (string.IsNullOrEmpty(msg)) msg = ex.Message;
                throw new BossApiException(status, msg, code);
            }
        }

        string RequestAuth(string method, string path, object body)
        {
            try { return Request(method, path, body, true); }
            catch (BossApiException ex)
            {
                if (ex.Status == 401 && !string.IsNullOrEmpty(Token) && Refresh()) return Request(method, path, body, true);
                throw;
            }
        }

        // ---------------- 登录 / 注册 ----------------

        public void SendCode(string qq, string purpose)
        {
            Request("POST", "/auth/code", new { qq_id = qq, purpose = purpose }, false);
        }

        public void Login(string qq, string code)
        {
            string body = Request("POST", "/auth/login", new { qq_id = qq, verification_code = code }, false);
            var d = Unwrap(body);
            string token = Str(d, "token");
            if (string.IsNullOrEmpty(token)) throw new BossApiException(0, "登录响应里没有 token", "NO_TOKEN");
            SaveToken(token, qq);
        }

        public void Register(string qq, string code)
        {
            string body = Request("POST", "/auth/register", new
            {
                qq_id = qq,
                verification_code = code,
                referral_code = ReferralCode,
                request_id = Guid.NewGuid().ToString(),
            }, false);
            var d = Unwrap(body);
            string token = Str(d, "token");
            if (string.IsNullOrEmpty(token)) throw new BossApiException(0, "注册响应里没有 token", "NO_TOKEN");
            SaveToken(token, qq);
        }

        public bool Refresh()
        {
            try
            {
                string body = Request("POST", "/auth/refresh", null, true);
                var d = Unwrap(body);
                string token = Str(d, "token");
                if (string.IsNullOrEmpty(token)) return false;
                SaveToken(token, QQ);
                return true;
            }
            catch { return false; }
        }

        // ---------------- 查询 ----------------

        public Dictionary<string, object> GetPoints()
        {
            string body = RequestAuth("GET", "/points", null);
            return Unwrap(body);
        }

        public double GetPrice()
        {
            string body = RequestAuth("GET", "/point-pricing/active", null);
            var d = Unwrap(body);
            var preview = Obj(Get(d, "promotion_preview"));
            if (preview != null)
            {
                double est = Num(preview, "estimated_price", -1);
                if (est > 0) return est;
            }
            return Num(d, "current_base_price", 0);
        }

        /// <summary>免登录：平台余量</summary>
        public Dictionary<string, object> GetAvailability()
        {
            return Unwrap(Request("GET", "/public/boss-availability", null, false));
        }

        public Dictionary<string, object> CreateOrder(int channel, int room, string password, string requestId)
        {
            string body = RequestAuth("POST", "/orders", new
            {
                channel_no = channel,
                room_no = room,
                room_password = password ?? "",
                balance_notice_enabled = true,
                payment_intent = "personal",
                request_id = requestId,
            });
            return Unwrap(body);
        }

        public Dictionary<string, object> GetOrder(long id)
        {
            return Unwrap(RequestAuth("GET", "/orders/" + id, null));
        }

        public List<Dictionary<string, object>> ListOrders()
        {
            string body = RequestAuth("GET", "/orders?limit=20", null);
            var list = new List<Dictionary<string, object>>();
            object raw = _json.DeserializeObject(body);
            var arr = raw as object[];
            if (arr == null)
            {
                var d = Unwrap(body);
                arr = Get(d, "orders") as object[] ?? Get(d, "items") as object[];
            }
            if (arr != null)
            {
                foreach (var o in arr)
                {
                    var d = o as Dictionary<string, object>;
                    if (d != null) list.Add(d);
                }
            }
            return list;
        }

        public Dictionary<string, object> CancelOrder(long id)
        {
            return Unwrap(RequestAuth("POST", "/orders/" + id + "/cancel", null));
        }

        // ---------------- 充值（支付宝 postpay，对齐站点 /redeem） ----------------

        public const string ShopBase = "https://catfk.com";

        static string _visitor;
        static string VisitorId()
        {
            if (!string.IsNullOrEmpty(_visitor)) return _visitor;
            try
            {
                string f = Paths.Data("boss_visitor.txt");
                if (File.Exists(f))
                {
                    string v = File.ReadAllText(f).Trim();
                    if (v.Length == 32 && IsHex(v)) { _visitor = v; return _visitor; }
                }
                string nv = Guid.NewGuid().ToString("N");
                File.WriteAllText(f, nv);
                _visitor = nv;
            }
            catch { _visitor = Guid.NewGuid().ToString("N"); }
            return _visitor;
        }

        static bool IsHex(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>GET /recharge/products：shop_token / user_contact / postpay_permit / products</summary>
        public Dictionary<string, object> GetRechargeCatalog()
        {
            return Unwrap(RequestAuth("GET", "/recharge/products", null));
        }

        /// <summary>云猫商城接口：{code:1,data:...} 包装，无 Bearer，token 在 body 里，带 Visitorid</summary>
        object Shop(string path, object body)
        {
            string text = Request("POST", ShopBase + path, body, false, true, true);
            object raw;
            try { raw = _json.DeserializeObject(text); }
            catch { throw new BossApiException(0, "云猫返回无法解析", "SHOP_BAD_JSON"); }
            var root = raw as Dictionary<string, object>;
            if (root == null) throw new BossApiException(0, "云猫未返回可确认结果", "SHOP_BAD");
            double code = Num(root, "code", 0);
            if (code != 1)
            {
                string msg = Str(root, "msg") ?? Str(root, "message");
                throw new BossApiException(200, string.IsNullOrEmpty(msg) ? "云猫未返回可确认结果" : msg, "SHOP_FAIL");
            }
            object data = Get(root, "data");
            if (data == null) throw new BossApiException(200, "云猫未返回可确认结果", "SHOP_EMPTY");
            return data;
        }

        public List<Dictionary<string, object>> GetShopChannels(string shopToken)
        {
            var list = new List<Dictionary<string, object>>();
            var arr = Shop("/shopApi/Shop/getUserChannel", new { token = shopToken }) as object[];
            if (arr != null)
                foreach (var o in arr)
                {
                    var d = o as Dictionary<string, object>;
                    if (d != null) list.Add(d);
                }
            return list;
        }

        public Dictionary<string, object> GetShopPrice(string shopToken, string goodsKey, int channelId)
        {
            return Shop("/shopApi/Shop/getGoodsPrice", new
            {
                token = shopToken,
                goods_key = goodsKey,
                quantity = 1,
                channel_id = channelId,
                coupon_code = "",
            }) as Dictionary<string, object>;
        }

        public Dictionary<string, object> CreateShopOrder(string shopToken, string goodsKey, string contact,
                                                          string queryPassword, int channelId)
        {
            return Shop("/shopApi/Pay/order", new
            {
                token = shopToken,
                goods_key = goodsKey,
                quantity = 1,
                channel_id = channelId,
                coupon_code = "",
                contact = contact,
                query_password = queryPassword,
                select_cards_ids = new object[0],
                extend = new Dictionary<string, object>(),
            }) as Dictionary<string, object>;
        }

        /// <summary>云猫付款状态："pending" / "paid"</summary>
        public string GetShopPayState(string tradeNo)
        {
            string text = Request("POST", ShopBase + "/shopApi/Pay/query", new { trade_no = tradeNo }, false, true, true);
            object raw;
            try { raw = _json.DeserializeObject(text); }
            catch { return "unknown"; }
            var root = raw as Dictionary<string, object>;
            if (root == null) return "unknown";
            double code = Num(root, "code", -1);
            string msg = Str(root, "msg");
            if (code == 0 && msg == "not pay") return "pending";
            if (code == 1 && msg == "success") return "paid";
            return "unknown";
        }

        /// <summary>POST /recharge/paid：登记未付款（unpaid=true）或付款后确认</summary>
        public Dictionary<string, object> NotifyRechargePaid(string tradeNo, string productId, int channelId,
                                                             long totalCents, string permit, bool unpaid)
        {
            var body = new Dictionary<string, object>
            {
                { "trade_no", tradeNo },
                { "product_id", productId },
                { "channel_id", channelId },
                { "total_cents", totalCents },
                { "permit", permit },
            };
            if (unpaid) body["unpaid"] = true;
            return Unwrap(RequestAuth("POST", "/recharge/paid", body));
        }

        public Dictionary<string, object> GetRechargeIntent(string id)
        {
            return Unwrap(RequestAuth("GET", "/recharge/intents/" + id, null));
        }

        // ---------------- JSON 工具 ----------------

        Dictionary<string, object> Unwrap(string body)
        {
            object raw;
            try { raw = _json.DeserializeObject(body); }
            catch { return null; }
            var d = raw as Dictionary<string, object>;
            if (d == null) return null;
            var data = Get(d, "data") as Dictionary<string, object>;
            if (data != null) return data;
            var result = Get(d, "result") as Dictionary<string, object>;
            if (result != null) return result;
            var order = Get(d, "order") as Dictionary<string, object>;
            if (order != null) return order;
            return d;
        }

        static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }

        static object Get(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v;
            return d.TryGetValue(key, out v) ? v : null;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            var v = Get(d, key);
            return v == null ? null : Convert.ToString(v);
        }

        static double Num(Dictionary<string, object> d, string key, double def)
        {
            var v = Get(d, key);
            if (v == null) return def;
            try { return Convert.ToDouble(v); } catch { return def; }
        }

        public static string StrOf(Dictionary<string, object> d, string key) { return Str(d, key); }
        public static double NumOf(Dictionary<string, object> d, string key, double def) { return Num(d, key, def); }
        public static Dictionary<string, object> ObjOf(Dictionary<string, object> d, string key) { return Obj(Get(d, key)); }
        public static object RawOf(Dictionary<string, object> d, string key) { return Get(d, key); }
    }
}
