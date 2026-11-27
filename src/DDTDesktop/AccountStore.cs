// 账号存储：自有 accounts.xml + 兼容导入原版 UserList.xml
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;

namespace DDTDesktop
{
    public class Account
    {
        public string Platform = "7road";   // 7road / 7road经典（均走 7Road 协议）
        public string User = "";
        public string PassB64 = "";          // base64 存储（兼容原版格式）
        public string ServerId = "100001";
        public string LastUsed = "";
        public string Note = "";             // 备注

        public string Pass
        {
            get { return Protocol.Base64Decode(PassB64); }
            set { PassB64 = Protocol.Base64Encode(value); }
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
                            PassB64 = (string)el.Attribute("Pass") ?? "",
                            ServerId = (string)el.Attribute("ServerId") ?? "100001",
                            LastUsed = (string)el.Attribute("LastUsed") ?? "",
                            Note = (string)el.Attribute("Note") ?? "",
                        };
                        if (a.User != "") list.Add(a);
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
                    root.Add(new XElement("Account",
                        new XAttribute("Platform", a.Platform),
                        new XAttribute("User", a.User),
                        new XAttribute("Pass", a.PassB64),
                        new XAttribute("ServerId", a.ServerId),
                        new XAttribute("LastUsed", a.LastUsed),
                        new XAttribute("Note", a.Note)));
                }
                root.Save(StorePath);
            }
            catch { }
        }
    }
}
