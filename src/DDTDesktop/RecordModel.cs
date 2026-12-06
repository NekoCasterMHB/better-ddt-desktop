// 操作录制的数据模型 + 持久化（Data\scripts.xml）
//
// 坐标是"游戏画面"的绝对像素（Chrome_RenderWidgetHostHWND 的客户区坐标），
// 小窗/大窗的画面内容不同，所以每条脚本带 Mode 标记（min=1000x600 / full=1600x900），
// 回放前由 PlaybackEngine 自动把窗口切到脚本对应的尺寸。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Xml.Linq;

namespace DDTDesktop
{
    public enum RecType { Wait, Click, Wheel, Drag, KeyDown, KeyUp }

    public class RecAction
    {
        public RecType Type;
        public int X, Y;          // Click/Wheel 位置；Drag 起点
        public int X2, Y2;        // Drag 终点
        public int Ms;            // Wait 毫秒 / Drag 时长
        public int Delta;         // 滚轮增量（120 的倍数，向下为负）
        public string Button = "left";   // left / right / middle
        public int Vk;            // 虚拟键码
        public int Mods;          // 1=Ctrl 2=Shift 4=Alt（录制时按下状态）
        public List<Point> Path = new List<Point>();   // 拖拽采样点

        public string KeyName { get { return RecKeys.NameOf(Vk); } }

        /// <summary>列表里显示的一行文字</summary>
        public string Describe()
        {
            switch (Type)
            {
                case RecType.Wait: return "等待 " + Ms + " ms";
                case RecType.Click: return "点击 (" + X + ", " + Y + ") " + RecKeys.ButtonName(Button);
                case RecType.Wheel: return "滚轮 (" + X + ", " + Y + ") " + (Delta > 0 ? "+" : "") + Delta;
                case RecType.Drag: return "拖拽 (" + X + ", " + Y + ") → (" + X2 + ", " + Y2 + ") · " + Ms + "ms";
                case RecType.KeyDown: return "按下 " + RecKeys.ModsName(Mods) + KeyName;
                case RecType.KeyUp: return "抬起 " + RecKeys.ModsName(Mods) + KeyName;
            }
            return Type.ToString();
        }

        public RecAction Clone()
        {
            var a = (RecAction)MemberwiseClone();
            a.Path = new List<Point>(Path);
            return a;
        }
    }

    public class RecScript
    {
        public string Name = "";
        public string Desc = "";        // 脚本描述（给玩家自己看的备注）
        public string Mode = "min";     // min / full
        public int SurfaceW = 1000, SurfaceH = 600;
        public string Created = "";
        public List<RecAction> Actions = new List<RecAction>();

        // ---- 卡片上的播放设置 ----
        public string Hotkey = "";        // 例如 "Ctrl+F8"；空 = 未设置
        public int Times = 1;             // 播放次数（1~999）
        public int IntervalMs = 1000;     // 两次播放之间的间隔（毫秒）
        public double Speed = 1.0;        // 回放倍速（0.5~3.0，等待/拖拽按比例缩放）

        public string HotkeyName { get { return string.IsNullOrEmpty(Hotkey) ? "未设置快捷键" : Hotkey; } }

        /// <summary>运行时状态：快捷键被别的程序占用（不落盘）</summary>
        public bool _hotkeyConflict;

        public bool IsFull { get { return Mode == "full"; } }
        public string ModeName { get { return IsFull ? "大窗" : "小窗"; } }
        /// <summary>列表显示名：[小窗] 名字</summary>
        public string DisplayName { get { return "[" + ModeName + "] " + Name; } }
    }

    public static class ScriptStore
    {
        public static string StorePath { get { return Paths.Data("scripts.xml"); } }

        public static List<RecScript> LoadAll()
        {
            return File.Exists(StorePath) ? LoadFile(StorePath) : new List<RecScript>();
        }

        /// <summary>从任意路径读取脚本（也用于导入）</summary>
        public static List<RecScript> LoadFile(string path)
        {
            var list = new List<RecScript>();
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return list;
                var root = XElement.Load(path);
                foreach (var el in root.Elements("Script"))
                {
                    var s = new RecScript
                    {
                        Name = Str(el, "Name", "未命名"),
                        Desc = Str(el, "Desc", ""),
                        Mode = Str(el, "Mode", "min"),
                        SurfaceW = Int(el, "W", 1000),
                        SurfaceH = Int(el, "H", 600),
                        Created = Str(el, "Created", ""),
                        Hotkey = Str(el, "Key", ""),
                        Times = Math.Max(1, Math.Min(999, Int(el, "Times", 1))),
                        IntervalMs = Math.Max(0, Math.Min(600000, Int(el, "Gap", 1000))),
                        Speed = Math.Max(0.25, Math.Min(4.0, Int(el, "Speed", 100) / 100.0)),
                    };
                    if (s.Mode != "full") s.Mode = "min";
                    foreach (var a in el.Elements("A"))
                    {
                        var act = new RecAction
                        {
                            Type = ParseType(Str(a, "T", "Wait")),
                            X = Int(a, "X", 0),
                            Y = Int(a, "Y", 0),
                            X2 = Int(a, "X2", 0),
                            Y2 = Int(a, "Y2", 0),
                            Ms = Int(a, "Ms", 0),
                            Delta = Int(a, "D", 0),
                            Button = Str(a, "B", "left"),
                            Vk = Int(a, "Vk", 0),
                            Mods = Int(a, "M", 0),
                        };
                        foreach (var p in a.Elements("P"))
                            act.Path.Add(new Point(Int(p, "X", 0), Int(p, "Y", 0)));
                        s.Actions.Add(act);
                    }
                    list.Add(s);
                }
            }
            catch { }
            return list;
        }

        public static void SaveAll(List<RecScript> list)
        {
            try { SaveFile(StorePath, list); } catch { }
        }

        /// <summary>写到任意路径（也用于导出）；失败会抛异常，调用方决定是否提示</summary>
        public static void SaveFile(string path, List<RecScript> list)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("路径为空");
            var root = new XElement("Scripts");
            foreach (var s in list)
            {
                var el = new XElement("Script",
                    new XAttribute("Name", s.Name ?? ""),
                    new XAttribute("Desc", s.Desc ?? ""),
                    new XAttribute("Mode", s.Mode),
                    new XAttribute("W", s.SurfaceW),
                    new XAttribute("H", s.SurfaceH),
                    new XAttribute("Created", s.Created ?? ""),
                    new XAttribute("Key", s.Hotkey ?? ""),
                    new XAttribute("Times", s.Times),
                    new XAttribute("Gap", s.IntervalMs),
                    new XAttribute("Speed", (int)Math.Round(Math.Max(0.25, Math.Min(4.0, s.Speed)) * 100)));
                foreach (var a in s.Actions)
                {
                    var ae = new XElement("A",
                        new XAttribute("T", a.Type.ToString()));
                    if (a.Type == RecType.Wait)
                    {
                        ae.Add(new XAttribute("Ms", a.Ms));
                    }
                    else if (a.Type == RecType.Click || a.Type == RecType.Wheel)
                    {
                        ae.Add(new XAttribute("X", a.X), new XAttribute("Y", a.Y));
                        if (a.Type == RecType.Click) ae.Add(new XAttribute("B", a.Button));
                        else ae.Add(new XAttribute("D", a.Delta));
                    }
                    else if (a.Type == RecType.Drag)
                    {
                        ae.Add(new XAttribute("X", a.X), new XAttribute("Y", a.Y),
                               new XAttribute("X2", a.X2), new XAttribute("Y2", a.Y2),
                               new XAttribute("Ms", a.Ms));
                        foreach (var p in a.Path)
                            ae.Add(new XElement("P", new XAttribute("X", p.X), new XAttribute("Y", p.Y)));
                    }
                    else
                    {
                        ae.Add(new XAttribute("Vk", a.Vk), new XAttribute("M", a.Mods));
                    }
                    el.Add(ae);
                }
                root.Add(el);
            }
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            }
            catch { }
            root.Save(path);
        }

        static RecType ParseType(string s)
        {
            try { return (RecType)Enum.Parse(typeof(RecType), s, true); }
            catch { return RecType.Wait; }
        }

        static string Str(XElement el, string name, string def)
        {
            var v = (string)el.Attribute(name);
            return v == null ? def : v;
        }

        static int Int(XElement el, string name, int def)
        {
            var v = (string)el.Attribute(name);
            int n;
            return v != null && int.TryParse(v, out n) ? n : def;
        }
    }

    /// <summary>键名/按钮名与虚拟键码互转</summary>
    public static class RecKeys
    {
        public static string NameOf(int vk)
        {
            try { return ((Keys)vk).ToString(); }
            catch { return "0x" + vk.ToString("X2"); }
        }

        public static bool TryParse(string name, out int vk)
        {
            vk = 0;
            if (string.IsNullOrEmpty(name)) return false;
            try
            {
                Keys k;
                if (Enum.TryParse<Keys>(name.Trim(), true, out k))
                {
                    vk = (int)k & 0xFF;
                    return vk != 0;
                }
            }
            catch { }
            return false;
        }

        public static string ButtonName(string b)
        {
            if (b == "right") return "右键";
            if (b == "middle") return "中键";
            return "左键";
        }

        /// <summary>解析 "Ctrl+Shift+F8" → RegisterHotKey 用的修饰键与虚拟键码。成功返回 true。</summary>
        public static bool ParseHotkey(string text, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Split('+');
            string keyPart = parts[parts.Length - 1].Trim();
            for (int i = 0; i < parts.Length - 1; i++)
            {
                string p = parts[i].Trim().ToLowerInvariant();
                if (p == "ctrl" || p == "control") mods |= 2;       // MOD_CONTROL
                else if (p == "shift") mods |= 4;                   // MOD_SHIFT
                else if (p == "alt") mods |= 1;                     // MOD_ALT
                else if (p == "win") mods |= 8;                     // MOD_WIN
                else return false;
            }
            int code;
            if (!TryParse(keyPart, out code)) return false;
            vk = (uint)code;
            return vk != 0;
        }

        public static string ModsName(int mods)
        {
            string s = "";
            if ((mods & 1) != 0) s += "Ctrl+";
            if ((mods & 2) != 0) s += "Shift+";
            if ((mods & 4) != 0) s += "Alt+";
            return s;
        }
    }
}
