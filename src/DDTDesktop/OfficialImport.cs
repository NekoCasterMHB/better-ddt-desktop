// 官方登录器账号导入：启动时静默扫描本机是否装了官方登录器，
// 有的话读它的 Data/UserList.xml，把账号并进来（已存在的同名同渠道账号跳过）。
//
// 官方文件格式（示例）：
//   <UserList count="3">
//     <UserInfo UserAgent="7Road" AgentUserName="xxx" AgentUserPsw="<base64 明文密码>"
//               ServerID="1" Desc="" IsClassic="true" IsExist="true"/>
//   </UserList>
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Microsoft.Win32;

namespace DDTDesktop
{
    public static class OfficialImport
    {
        /// <summary>扫描并导入；返回新增条数。全部失败/未安装时返回 0，不抛异常。</summary>
        public static int Import(List<Account> accounts)
        {
            try
            {
                string file = FindUserList();
                if (file == null || accounts == null) return 0;

                var doc = XDocument.Load(file);
                var root = doc.Root;
                if (root == null) return 0;

                int added = 0;
                foreach (var el in root.Elements("UserInfo"))
                {
                    string user = (string)el.Attribute("AgentUserName");
                    string passB64 = (string)el.Attribute("AgentUserPsw");
                    if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(passB64)) continue;

                    string agent = (string)el.Attribute("UserAgent") ?? "7Road";
                    string classic = (string)el.Attribute("IsClassic");
                    string server = (string)el.Attribute("ServerID");
                    string desc = (string)el.Attribute("Desc") ?? "";

                    string platform = agent.Equals("7Road", StringComparison.OrdinalIgnoreCase)
                        ? (string.Equals(classic, "true", StringComparison.OrdinalIgnoreCase) ? "7road经典" : "7road")
                        : agent;
                    string sid = Servers.ParseId(string.IsNullOrEmpty(server) ? "1" : server);

                    // 已经导入过（同渠道 + 同账号）就跳过，不重复加
                    if (accounts.Exists(a => a.Platform == platform && a.User == user)) continue;

                    accounts.Add(new Account
                    {
                        Platform = platform,
                        User = user,
                        PassB64 = passB64,   // 官方存的就是 base64，直接沿用
                        ServerId = sid,
                        Note = desc,
                    });
                    added++;
                }

                if (added > 0) AccountStore.Save(accounts);
                return added;
            }
            catch { return 0; }
        }

        /// <summary>定位官方登录器的 Data/UserList.xml：先查卸载注册表，再试常见安装路径</summary>
        static string FindUserList()
        {
            foreach (string dir in CandidateDirs())
            {
                if (string.IsNullOrEmpty(dir)) continue;
                string p = Path.Combine(dir, "Data", "UserList.xml");
                if (File.Exists(p)) return p;
                p = Path.Combine(dir, "UserList.xml");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        static IEnumerable<string> CandidateDirs()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>();

            Action<string> add = delegate (string d)
            {
                if (!string.IsNullOrEmpty(d) && seen.Add(d)) list.Add(d);
            };

            // 1) 卸载项里的 InstallLocation（HKLM 64/32 + HKCU）
            string[] roots =
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
            };
            foreach (string root in roots)
            {
                foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
                {
                    try
                    {
                        using (var key = hive.OpenSubKey(root))
                        {
                            if (key == null) continue;
                            foreach (string sub in key.GetSubKeyNames())
                            {
                                try
                                {
                                    using (var k = key.OpenSubKey(sub))
                                    {
                                        if (k == null) continue;
                                        string name = (string)k.GetValue("DisplayName");
                                        if (name == null) continue;
                                        if (name.IndexOf("弹弹堂", StringComparison.Ordinal) < 0
                                            && name.IndexOf("DDTank", StringComparison.OrdinalIgnoreCase) < 0
                                            && name.IndexOf("DDT", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                        string loc = (string)k.GetValue("InstallLocation");
                                        if (!string.IsNullOrEmpty(loc)) add(loc.Trim('"'));
                                        string icon = (string)k.GetValue("DisplayIcon");
                                        if (!string.IsNullOrEmpty(icon))
                                        {
                                            int comma = icon.IndexOf(',');
                                            if (comma > 0) icon = icon.Substring(0, comma);
                                            try { add(Path.GetDirectoryName(icon.Trim('"'))); } catch { }
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            }

            // 2) 常见安装路径
            add(@"D:\DDT");
            add(@"C:\DDT");
            try
            {
                add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "DDT"));
                add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DDT"));
                add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DDT"));
            }
            catch { }

            return list;
        }
    }
}
