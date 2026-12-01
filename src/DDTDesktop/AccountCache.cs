// 账号缓存目录：每个账号固定一个目录 acc_<hash>（platform|user 的 MD5 前 8 位），
// 同一账号并发多开时加 _2、_3 后缀；「清空缓存」按前缀删除该账号的全部目录。
// 注：旧版本用 tabN 递增命名，无法对应到账号，切换后旧目录仍留在 cefcache 下不再使用。
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DDTDesktop
{
    static class AccountCache
    {
        /// <summary>账号目录前缀：acc_ + platform|user 的 8 位 MD5</summary>
        public static string Prefix(string platform, string user)
        {
            string key = (platform ?? "") + "|" + (user ?? "");
            byte[] h;
            using (var md5 = MD5.Create()) h = md5.ComputeHash(Encoding.UTF8.GetBytes(key));
            var sb = new StringBuilder("acc_");
            for (int i = 0; i < 4; i++) sb.Append(h[i].ToString("x2"));
            return sb.ToString();
        }

        /// <summary>分配目录名：优先用主目录；被占用时取最小的空闲后缀 _2/_3…（复用已存在的空闲目录）</summary>
        public static string NextName(string platform, string user, Func<string, bool> inUse)
        {
            string prefix = Prefix(platform, user);
            if (!inUse(prefix)) return prefix;
            for (int n = 2; n < 100; n++)
            {
                string name = prefix + "_" + n;
                if (!inUse(name)) return name;
            }
            return prefix + "_" + DateTime.Now.Ticks;
        }

        /// <summary>该账号在磁盘上的所有缓存目录</summary>
        public static List<string> Dirs(string platform, string user)
        {
            var list = new List<string>();
            string prefix = Prefix(platform, user);
            try
            {
                foreach (string d in Directory.GetDirectories(Paths.CacheDir))
                {
                    string n = Path.GetFileName(d);
                    if (n == prefix || n.StartsWith(prefix + "_", StringComparison.OrdinalIgnoreCase))
                        list.Add(d);
                }
            }
            catch { }
            return list;
        }

        public static long Size(IEnumerable<string> dirs)
        {
            long s = 0;
            foreach (string d in dirs) s += DirSize(d);
            return s;
        }

        public static long DirSize(string dir)
        {
            long s = 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { s += new FileInfo(f).Length; } catch { }
                }
            }
            catch { }
            return s;
        }

        /// <summary>删除目录（先统计大小再删），返回释放的字节数</summary>
        public static long Delete(IEnumerable<string> dirs)
        {
            long freed = 0;
            foreach (string d in dirs)
            {
                freed += DirSize(d);
                try { Directory.Delete(d, true); } catch { }
            }
            return freed;
        }
    }
}
