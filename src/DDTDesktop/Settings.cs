// 客户端设置：Data/settings.xml 持久化
using System;
using System.IO;
using System.Xml.Linq;

namespace DDTDesktop
{
    public class Settings
    {
        public bool DefaultFullscreen;   // 首次启动的默认窗口模式：true=完整窗口
        public string LastWindowMode = ""; // 上次关闭时的窗口尺寸："full" / "min"（空 = 没记录过）
        public bool SortByLastUsed = true; // 账号排序：true=上次启动时间，false=账号名称
        public bool ConfirmCloseTab = true; // 关闭标签前确认
        public bool DefaultMute;          // 新游戏标签默认静音
        public bool MuteNewTabs;
        public string ShotKey = "F4";      // 截图快捷键
        public string VoiceKey = "F7";      // 语音输入：按住说话的快捷键（默认 F7，字母键会在游戏聊天框里打出字）
        public string ShotPath = "";       // 截图保存目录（空 = 安装目录\Screenshots）          // 工作台的「关闭声音」开关：开启后新开标签一律静音
        public bool ConfirmReload = true; // 刷新游戏前确认
        public bool F11Enabled = true;    // F11 切窗口尺寸
        public bool AutoMuteOnMultiOpen = true; // 多开时自动静音非当前标签
        /// <summary>窗口最小化时全局静音（默认关）</summary>
        public bool MuteOnMinimize;
        /// <summary>自动切屏后把输入法切到英文（默认开）</summary>
        public bool SwitchImeOnTurnSwitch = true;
        /// <summary>多开时每个标签独立渲染进程（Chromium --process-per-tab）：更流畅但内存占用更高，需重启生效</summary>
        public bool TabIsolation = true;   // 默认开启：每个标签独立渲染进程（多开更流畅）
        /// <summary>
        /// 界面放大百分比：0=跟随系统 DPI；100/110/125/150/175/200…（重启生效）。
        /// 同时决定窗口物理尺寸和 CEF 渲染分辨率（1 物理像素 = 1 屏幕像素）。
        /// </summary>
        public int UiScalePercent;
        /// <summary>房间内自动准备/开始（旧全局开关，保留兼容）</summary>
        public bool RoomAuto;
        /// <summary>启动时自动打开「多开助手」面板</summary>
        public bool AssistAutoOpen;
        /// <summary>每个账号的浏览器磁盘缓存与 Flash 组件缓存上限（MB）：默认 1GB，重启生效</summary>
        public int CacheSizeMb = 1024;
        public string BossKey = "F9";           // 老板键：全部静音
        public string PrevTabKey = "F2";        // 上一个游戏标签
        public string NextTabKey = "F3";        // 下一个游戏标签
        public bool AutoSwitchOnTurn = true;    // 回合开始时自动切到对应标签（读页面标题）
        public bool BringToFrontOnTurn = true;  // 回合自动切换时把客户端置顶/取消最小化
        /// <summary>掉线自动重连：崩溃/断网/睡眠恢复后自动重新登录并重载游戏（默认开）</summary>
        public bool AutoReconnect = true;
        public bool CalcEnabled;                // 屏距计算工具（默认隐藏，关于页连点项目名 10 次后可开启）
        public bool CalcTapFire;               // 屏距页：点击风力表某一行直接代打
        public int PowerAssistBiasMs = -160;    // 力度帮打校准（毫秒，1x）：默认 -160

        static Settings _current;

        public static Settings Current
        {
            get
            {
                if (_current == null) _current = Load();
                return _current;
            }
            set { _current = value; }
        }

        static string FilePath
        {
            get
            {
                return Paths.Data("settings.xml");
            }
        }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (File.Exists(FilePath))
                {
                    var el = XElement.Load(FilePath);
                    s.DefaultFullscreen = Attr(el, "DefaultFullscreen", s.DefaultFullscreen);
                    s.LastWindowMode = Str(el, "LastWindowMode", s.LastWindowMode);
                    s.SortByLastUsed = Attr(el, "SortByLastUsed", s.SortByLastUsed);
                    s.ConfirmCloseTab = Attr(el, "ConfirmCloseTab", s.ConfirmCloseTab);
                    s.DefaultMute = Attr(el, "DefaultMute", s.DefaultMute);
                    s.MuteNewTabs = Attr(el, "MuteNewTabs", s.MuteNewTabs);
                    s.ShotKey = Str(el, "ShotKey", s.ShotKey);
                    s.VoiceKey = Str(el, "VoiceKey", s.VoiceKey);
                    if (string.Equals(s.VoiceKey, "V", StringComparison.OrdinalIgnoreCase)) s.VoiceKey = "F7";   // 旧默认 V 会往聊天框打字，迁移掉
                    s.ShotPath = Str(el, "ShotPath", s.ShotPath);
                    s.ConfirmReload = Attr(el, "ConfirmReload", s.ConfirmReload);
                    s.F11Enabled = Attr(el, "F11Enabled", s.F11Enabled);
                    s.AutoMuteOnMultiOpen = Attr(el, "AutoMuteOnMultiOpen", s.AutoMuteOnMultiOpen);
                    s.MuteOnMinimize = Attr(el, "MuteOnMinimize", s.MuteOnMinimize);
                    s.SwitchImeOnTurnSwitch = Attr(el, "SwitchImeOnTurnSwitch", s.SwitchImeOnTurnSwitch);
                    s.TabIsolation = Attr(el, "TabIsolation", s.TabIsolation);
                    s.UiScalePercent = Int(el, "UiScalePercent", s.UiScalePercent);
                    s.RoomAuto = Attr(el, "RoomAuto", s.RoomAuto);
                    s.AssistAutoOpen = Attr(el, "AssistAutoOpen", s.AssistAutoOpen);
                    s.CacheSizeMb = Int(el, "CacheSizeMb", s.CacheSizeMb);
                    s.BossKey = Str(el, "BossKey", s.BossKey);
                    s.PrevTabKey = Str(el, "PrevTabKey", s.PrevTabKey);
                    s.NextTabKey = Str(el, "NextTabKey", s.NextTabKey);
                    s.AutoSwitchOnTurn = Attr(el, "AutoSwitchOnTurn", s.AutoSwitchOnTurn);
                    s.BringToFrontOnTurn = Attr(el, "BringToFrontOnTurn", s.BringToFrontOnTurn);
                    s.AutoReconnect = Attr(el, "AutoReconnect", s.AutoReconnect);
                    s.CalcEnabled = Attr(el, "CalcEnabled", s.CalcEnabled);
                    s.PowerAssistBiasMs = Int(el, "PowerAssistBiasMs3", s.PowerAssistBiasMs);
                    s.CalcTapFire = Attr(el, "CalcTapFire", s.CalcTapFire);
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                new XElement("Settings",
                    new XAttribute("DefaultFullscreen", DefaultFullscreen),
                    new XAttribute("LastWindowMode", LastWindowMode ?? ""),

                    new XAttribute("SortByLastUsed", SortByLastUsed),
                    new XAttribute("ConfirmCloseTab", ConfirmCloseTab),
                    new XAttribute("DefaultMute", DefaultMute),
                    new XAttribute("MuteNewTabs", MuteNewTabs),
                    new XAttribute("ShotKey", ShotKey ?? "F4"),
                    new XAttribute("VoiceKey", VoiceKey ?? "F7"),
                    new XAttribute("ShotPath", ShotPath ?? ""),
                    new XAttribute("ConfirmReload", ConfirmReload),
                    new XAttribute("F11Enabled", F11Enabled),
                    new XAttribute("AutoMuteOnMultiOpen", AutoMuteOnMultiOpen),
                    new XAttribute("MuteOnMinimize", MuteOnMinimize),
                    new XAttribute("SwitchImeOnTurnSwitch", SwitchImeOnTurnSwitch),
                    new XAttribute("TabIsolation", TabIsolation),
                    new XAttribute("UiScalePercent", UiScalePercent),
                    new XAttribute("RoomAuto", RoomAuto),
                    new XAttribute("AssistAutoOpen", AssistAutoOpen),
                    new XAttribute("CacheSizeMb", CacheSizeMb),
                    new XAttribute("BossKey", BossKey ?? ""),
                    new XAttribute("PrevTabKey", PrevTabKey ?? ""),
                    new XAttribute("NextTabKey", NextTabKey ?? ""),
                    new XAttribute("AutoSwitchOnTurn", AutoSwitchOnTurn),
                    new XAttribute("BringToFrontOnTurn", BringToFrontOnTurn),
                    new XAttribute("AutoReconnect", AutoReconnect),
                    new XAttribute("CalcEnabled", CalcEnabled),
                    new XAttribute("PowerAssistBiasMs3", PowerAssistBiasMs),
                    new XAttribute("CalcTapFire", CalcTapFire)).Save(FilePath);
            }
            catch (Exception ex)
            {
                // 保存失败必须留痕，否则设置修改重启后就"静默丢失"，很难排查
                try
                {
                    Directory.CreateDirectory(Paths.DataDir);
                    File.AppendAllText(Paths.Data("settings_error.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " save failed: " + ex + Environment.NewLine);
                }
                catch { }
            }
        }

        static string Str(XElement el, string name, string def)
        {
            var v = (string)el.Attribute(name);
            return v == null ? def : v;
        }

        static bool Attr(XElement el, string name, bool def)
        {
            var v = (string)el.Attribute(name);
            return v == null ? def : v == "true";
        }

        static int Int(XElement el, string name, int def)
        {
            var v = (string)el.Attribute(name);
            int n;
            return v != null && int.TryParse(v, out n) ? n : def;
        }
    }
}
