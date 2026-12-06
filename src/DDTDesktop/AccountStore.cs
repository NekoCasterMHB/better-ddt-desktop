// 账号存储：自有 accounts.xml + 兼容导入原版 UserList.xml
//   · 密码 / 2 级密码使用 Windows DPAPI（当前用户作用域）加密后再存，
//     accounts.xml 被拷到别的电脑/别的 Windows 用户下无法解密；
//   · 旧版本的 base64 密码字段仍可读取，下次保存时自动迁移成加密格式。
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace DDTDesktop
{
    /// <summary>本机秘密（密码）加解密：DPAPI CurrentUser + 固定熵</summary>
    public static class SecretStore
    {
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("BetterDDTDesktop.Account.v1");

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return "";
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(plain);
                byte[] enc = ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(enc);
            }
            catch { return ""; }
        }

        public static string Unprotect(string encoded)
        {
            if (string.IsNullOrEmpty(encoded)) return "";
            try
            {
                byte[] enc = Convert.FromBase64String(encoded);
                byte[] data = ProtectedData.Unprotect(enc, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(data);
            }
            catch { return ""; }
        }
    }

    public class Account
    {
        public string Platform = "7road";   // 7road / 7road经典（均走 7Road 协议）
        public string User = "";
        public string PassEnc = "";          // DPAPI 加密后的密码（新格式）
        public string PassB64 = "";          // 旧格式 base64（只读兼容，保存时迁移）
        public string SecondPassEnc = "";    // DPAPI 加密后的 2 级密码；空 = 未保存
        public string ServerId = "100001";
        public string LastUsed = "";
        public string Note = "";             // 备注

        public bool HasSecondPass { get { return !string.IsNullOrEmpty(SecondPassEnc); } }

        public string Pass
        {
            get
            {
                if (!string.IsNullOrEmpty(PassEnc)) return SecretStore.Unprotect(PassEnc);
                return Protocol.Base64Decode(PassB64);   // 旧数据
            }
            set
            {
                PassEnc = SecretStore.Protect(value);
                PassB64 = "";
            }
        }

        public string SecondPass
        {
            get { return SecretStore.Unprotect(SecondPassEnc); }
            set { SecondPassEnc = SecretStore.Protect(value); }
        }
    }

    public static class AccountStore
    {
        static string Dir
        {
            get { return Paths.DataDir; }
        }
        static string StorePath
        {
            get { return Path.Combine(Dir, "accounts.xml"); }
        }

        public static List<Account> Load()
        {
            var list = new List<Account>();
            bool legacy = false;
            try
            {
                if (File.Exists(StorePath))
                {
                    var doc = XElement.Load(StorePath);
                    foreach (var el in doc.Elements("Account"))
                    {
                        var a = new Account
                        {
                            Platform = (string)el.Attribute("Platform") ?? "7road",
                            User = (string)el.Attribute("User") ?? "",
                            PassEnc = (string)el.Attribute("PassEnc") ?? "",
                            PassB64 = (string)el.Attribute("Pass") ?? "",
                            SecondPassEnc = (string)el.Attribute("SecondPass") ?? "",
                            ServerId = (string)el.Attribute("ServerId") ?? "100001",
                            LastUsed = (string)el.Attribute("LastUsed") ?? "",
                            Note = (string)el.Attribute("Note") ?? "",
                        };
                        if (a.User != "")
                        {
                            if (string.IsNullOrEmpty(a.PassEnc) && !string.IsNullOrEmpty(a.PassB64)) legacy = true;
                            list.Add(a);
                        }
                    }
                }
                else if (File.Exists(@"D:\DDT\Data\UserList.xml"))
                {
                    // 首次运行：从原版导入
                    var doc = XElement.Load(@"D:\DDT\Data\UserList.xml");
                    foreach (var el in doc.Elements("UserInfo"))
                    {
                        string agent = (string)el.Attribute("UserAgent") ?? "";
                        if (agent != "7Road") continue; // 只导入 7Road 平台
                        string user = (string)el.Attribute("AgentUserName") ?? "";
                        if (user == "") continue;
                        var a = new Account
                        {
                            Platform = ((string)el.Attribute("IsClassic") == "true") ? "7road经典" : "7road",
                            User = user,
                            PassB64 = (string)el.Attribute("AgentUserPsw") ?? "",
                            ServerId = "100001",
                        };
                        list.Add(a);
                    }
                    if (list.Count > 0) Save(list);
                }
            }
            catch { }
            // 旧格式（明文 base64）在下次读取时立刻迁移，磁盘上不再保留可解码的密码
            if (legacy && list.Count > 0) Save(list);
            return list;
        }

        public static void Save(List<Account> list)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var root = new XElement("Accounts");
                foreach (var a in list)
                {
                    string passEnc = a.PassEnc;
                    if (string.IsNullOrEmpty(passEnc) && !string.IsNullOrEmpty(a.PassB64))
                        passEnc = SecretStore.Protect(Protocol.Base64Decode(a.PassB64));

                    var el = new XElement("Account",
                        new XAttribute("Platform", a.Platform),
                        new XAttribute("User", a.User),
                        new XAttribute("PassEnc", passEnc),
                        new XAttribute("SecondPass", a.SecondPassEnc ?? ""),
                        new XAttribute("ServerId", a.ServerId),
                        new XAttribute("LastUsed", a.LastUsed),
                        new XAttribute("Note", a.Note));
                    // DPAPI 失败时（极少数）保留旧字段，避免密码直接丢失
                    if (string.IsNullOrEmpty(passEnc) && !string.IsNullOrEmpty(a.PassB64))
                        el.Add(new XAttribute("Pass", a.PassB64));
                    root.Add(el);
                }
                root.Save(StorePath);
            }
            catch { }
        }
    }
}
