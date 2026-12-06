// 游戏标签页：独立 RequestContext（cookie 隔离，支持多号同时在线）
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using CefSharp;
using CefSharp.WinForms;

namespace DDTDesktop
{
    // 游戏页有 onbeforeunload 确认（"Is it OK to leave/reload this page?"），刷新/关闭标签会卡住——自动确认
    public class AutoConfirmJsDialogHandler : IJsDialogHandler
    {
        public bool OnJSDialog(IWebBrowser browserControl, IBrowser browser, string originUrl,
            CefJsDialogType dialogType, string messageText, string defaultPromptText,
            IJsDialogCallback callback, ref bool suppressMessage)
        {
            return false;
        }

        public bool OnBeforeUnloadDialog(IWebBrowser browserControl, IBrowser browser, string messageText,
            bool isReload, IJsDialogCallback callback)
        {
            try { callback.Continue(true); } catch { }
            return true;
        }

        public void OnResetDialogState(IWebBrowser browserControl, IBrowser browser) { }
        public void OnDialogClosed(IWebBrowser browserControl, IBrowser browser) { }
    }

    /// <summary>掉线上报：Kind = render-exit / plugin-crash / load-error / watchdog</summary>
    public class GameDisconnectedArgs : EventArgs
    {
        public readonly string Kind;
        public readonly string Detail;
        public GameDisconnectedArgs(string kind, string detail) { Kind = kind; Detail = detail; }
    }

    // 主框架导航失败（DNS/连接被重置/服务器拒绝等）也要当成掉线上报；
    // 只处理 7road / Default.aspx 的主框架，避免子框架和资源失败误报。
    public class GameLoadHandler : ILoadHandler
    {
        readonly Action<string, string> _onError;
        public GameLoadHandler(Action<string, string> onError) { _onError = onError; }

        public void OnLoadingStateChange(IWebBrowser chromiumWebBrowser, LoadingStateChangedEventArgs loadingStateChangedArgs) { }
        public void OnFrameLoadStart(IWebBrowser chromiumWebBrowser, FrameLoadStartEventArgs frameLoadStartArgs) { }
        public void OnFrameLoadEnd(IWebBrowser chromiumWebBrowser, FrameLoadEndEventArgs frameLoadEndArgs) { }

        public void OnLoadError(IWebBrowser chromiumWebBrowser, LoadErrorEventArgs e)
        {
            try
            {
                if (e == null || e.Frame == null || !e.Frame.IsMain) return;
                if ((int)e.ErrorCode == -3) return;   // CefErrorCode.Aborted：页面跳转/取消，不是断线
                string url = e.FailedUrl ?? "";
                if (url.IndexOf("7road.net", StringComparison.OrdinalIgnoreCase) < 0
                    && url.IndexOf("Default.aspx", StringComparison.OrdinalIgnoreCase) < 0) return;
                if (_onError != null) _onError("load-error", (int)e.ErrorCode + " " + e.ErrorText + " " + url);
            }
            catch { }
        }
    }

    // 抓包探针：记录游戏域所有请求（为识别「战斗回合开始」信号采集数据）
    // CefSharp 87：资源级钩子在 IResourceRequestHandler（RequestHandler.OnBeforeResourceLoad 已移除）
    public class ProbeRequestHandler : CefSharp.Handler.RequestHandler
    {
        readonly string _tag;
        readonly Action<string, string> _onDisconnect;
        readonly Action<string, bool> _onNavigateAway;
        static readonly object _lock = new object();

        public ProbeRequestHandler(string tag, Action<string, string> onDisconnect, Action<string, bool> onNavigateAway)
        {
            _tag = tag;
            _onDisconnect = onDisconnect;
            _onNavigateAway = onNavigateAway;
        }

        // 主框架导航：游戏 socket 断开后 SWF 会自己跳回 LOGIN_PATH（config.xml），
        // 这是"掉线但页面没报错"的最可靠信号。
        protected override bool OnBeforeBrowse(IWebBrowser browserControl, IBrowser browser, IFrame frame,
            IRequest request, bool userGesture, bool isRedirect)
        {
            try
            {
                if (request != null && frame != null && frame.IsMain && _onNavigateAway != null)
                    _onNavigateAway(request.Url ?? "", userGesture);
            }
            catch { }
            return false;
        }

        // 渲染进程崩溃 / Flash 插件崩溃：以前这两种情况完全静默，表现就是"标签还在、画面死了"
        protected override void OnRenderProcessTerminated(IWebBrowser browserControl, IBrowser browser, CefTerminationStatus status)
        {
            try { if (_onDisconnect != null) _onDisconnect("render-exit", status.ToString()); } catch { }
        }

        protected override void OnPluginCrashed(IWebBrowser browserControl, IBrowser browser, string pluginPath)
        {
            try { if (_onDisconnect != null) _onDisconnect("plugin-crash", pluginPath ?? ""); } catch { }
        }

        protected override IResourceRequestHandler GetResourceRequestHandler(IWebBrowser browserControl, IBrowser browser,
            IFrame frame, IRequest request, bool isNavigation, bool isDownload, string requestInitiator, ref bool disableCache)
        {
            try
            {
                string url = request.Url ?? "";
                // 记录所有非静态资源请求（含任意域名/IP），排除图片/脚本/样式/字体/媒体资源
                bool interesting = request.ResourceType != ResourceType.Image
                    && request.ResourceType != ResourceType.Script
                    && request.ResourceType != ResourceType.Stylesheet
                    && request.ResourceType != ResourceType.FontResource;
                // 音效请求单独关注（回合开始音效假设验证）
                string low = url.ToLowerInvariant();
                if (low.Contains("/sound/") || low.Contains(".mp3") || low.Contains(".flv"))
                    interesting = true;
                if (interesting && request.ResourceType == ResourceType.PluginResource)
                {
                    string u = url.ToLowerInvariant();
                    int q = u.IndexOf('?');
                    string pathPart = q >= 0 ? u.Substring(0, q) : u;
                    // 游戏 SWF 模块单独记一份：里面含 UI 位图字体（风力数字等），可用于抠模板
                    if (pathPart.EndsWith(".swf"))
                    {
                        lock (_lock)
                        {
                            try
                            {
                                string p2 = Paths.Data("swf_urls.log");
                                string line2 = url + Environment.NewLine;
                                string old = File.Exists(p2) ? File.ReadAllText(p2) : "";
                                if (old.IndexOf(url, StringComparison.Ordinal) < 0)
                                    File.AppendAllText(p2, line2);
                            }
                            catch { }
                        }
                    }
                    if (pathPart.EndsWith(".png") || pathPart.EndsWith(".jpg")
                        || pathPart.EndsWith(".jpeg") || pathPart.EndsWith(".flv") || pathPart.EndsWith(".mp3")
                        || pathPart.EndsWith(".xml") || pathPart.EndsWith(".txt") || pathPart.EndsWith(".gif"))
                        interesting = false;
                }
                if (interesting)
                {
                    string line = DateTime.Now.ToString("HH:mm:ss.fff")
                        + " [" + _tag + "] " + request.ResourceType + " " + request.Method + " "
                        + (url.Length > 300 ? url.Substring(0, 300) : url) + Environment.NewLine;
                    string path = Paths.Data("battle_probe.log");
                    lock (_lock)
                    {
                        File.AppendAllText(path, line);
                    }
                }
            }
            catch { }
            return null; // 不接管资源加载，只记录
        }
    }

    public class StringVisitor : CefSharp.IStringVisitor
    {
        private readonly Action<string> _cb;
        public StringVisitor(Action<string> cb) { _cb = cb; }
        public void Visit(string str) { _cb(str); }
        public void Dispose() { }
    }

    // 禁止弹窗：游戏内的引导链接/活动页会 window.open，CEF 默认弹窗路径容易崩，直接取消并记录
    /// <summary>
    /// 游戏内弹窗（活动/引导页）不再屏蔽，也不在启动器里开新窗口，统一交给系统默认浏览器打开。
    /// </summary>
    public class ExternalPopupHandler : ILifeSpanHandler
    {
        public bool OnBeforePopup(IWebBrowser browserControl, IBrowser browser, IFrame frame, string targetUrl,
            string targetFrameName, WindowOpenDisposition targetDisposition, bool userGesture,
            IPopupFeatures popupFeatures, IWindowInfo windowInfo, IBrowserSettings browserSettings,
            ref bool noJavascriptAccess, out IWebBrowser newBrowser)
        {
            newBrowser = null;
            if (string.IsNullOrWhiteSpace(targetUrl)) return true;   // about:blank 之类，无处可开
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(targetUrl)
                {
                    UseShellExecute = true,   // 交给 Windows 用默认浏览器打开
                });
                try
                {
                    File.AppendAllText(Paths.Data("popup_blocked.log"),
                        DateTime.Now.ToString("HH:mm:ss") + " 默认浏览器打开 " + targetUrl + Environment.NewLine);
                }
                catch { }
            }
            catch { }
            return true;   // 不在启动器内开新窗口
        }

        public void OnAfterCreated(IWebBrowser browserControl, IBrowser browser) { }
        public bool DoClose(IWebBrowser browserControl, IBrowser browser) { return false; }
        public void OnBeforeClose(IWebBrowser browserControl, IBrowser browser) { }
    }

    public class PluginAllowContextHandler : CefSharp.Handler.RequestContextHandler
    {
        protected override bool OnBeforePluginLoad(string mimeType, string url, bool isMainContent, string topOriginUrl, WebPluginInfo pluginInfo, ref PluginPolicy pluginPolicy)
        {
            pluginPolicy = PluginPolicy.Allow;
            return true;
        }
    }

    public class GamePanel : Panel
    {
        public event EventHandler TabClosed;
        /// <summary>识图检测到「轮到你出手啦!!」（在后台线程触发）</summary>
        public event EventHandler TurnDetected;
        /// <summary>每次出现「轮到你出手了」都发（不管自动切标签/自动过回合是否开启），力度帮打用来等回合</summary>
        public event EventHandler TurnSignaled;

        /// <summary>最近一次出手回合信号是否还算“当前回合”（仅作参考；判定以实时标题为准）</summary>
        public bool IsMyTurnRecently
        {
            get { return LastTurnSignalAt != DateTime.MinValue && (DateTime.Now - LastTurnSignalAt).TotalSeconds < 25; }
        }

        /// <summary>页面标题是否是“轮到你出手了”的滚动动画（滚动中的每一帧都只截取这句话的一段）</summary>
        public static bool IsTurnTitle(string title)
        {
            string t = (title ?? "").Trim();
            if (t.Length == 0) return false;
            if (t.IndexOf("轮到你", StringComparison.Ordinal) >= 0) return true;
            if (t.IndexOf("出手了", StringComparison.Ordinal) >= 0) return true;
            // 滚动末尾只剩「手了」「了」，用“短标题且以『了』结尾”兜住，避免误伤正常标题
            return t.Length <= 6 && t.EndsWith("了", StringComparison.Ordinal);
        }

        volatile bool _titleChecking;

        /// <summary>实时读当前页面标题判断是不是自己的出手回合（异步回调，任意线程）</summary>
        public void CheckMyTurnNow(Action<bool> cb)
        {
            if (cb == null) return;
            if (_titleChecking) { cb(IsTurnTitle(_lastTitle)); return; }
            var br = _browser;
            if (br == null || !br.IsBrowserInitialized) { cb(false); return; }
            _titleChecking = true;
            try
            {
                br.EvaluateScriptAsync("document.title").ContinueWith(delegate (System.Threading.Tasks.Task<JavascriptResponse> t)
                {
                    _titleChecking = false;
                    string title = _lastTitle;
                    try
                    {
                        var r = t.Result;
                        if (r != null && r.Success && r.Result != null) title = r.Result.ToString();
                    }
                    catch { }
                    try { cb(IsTurnTitle(title)); } catch { }
                });
            }
            catch { _titleChecking = false; cb(IsTurnTitle(_lastTitle)); }
        }
        public bool IsFullscreen { get { return _fullscreen; } }

        ChromiumWebBrowser _browser;
        IRequestContext _requestContext;
        string _tag = "tab";
        bool _active = true;
        int _session;                 // 每次重建浏览器 +1；旧浏览器迟到的回调按会话号丢弃
        bool _gameLoaded;             // Default.aspx 主框架已加载（连接看门狗只在这种状态下判定）
        bool _disconnectReported;     // 本轮掉线只上报一次，游戏重新加载后才重新武装
        bool _atLoginPage;            // 主框架已跳到 LOGIN_PATH（ddts.wan.com/index/guide）

        /// <summary>检测到掉线（崩溃/加载失败/看门狗）。回调可能来自任意线程，主窗体负责转到 UI 线程。</summary>
        public event EventHandler<GameDisconnectedArgs> Disconnected;

        /// <summary>游戏页（Default.aspx）已加载完成</summary>
        public bool IsGameLoaded { get { return _gameLoaded; } }

        /// <summary>标签当前停在游戏登录页（ddts.wan.com/index/guide）：关标签不必二次确认，刷新=关掉重开</summary>
        public bool IsAtLoginPage { get { return _atLoginPage; } }
        Panel _splash;                    // 盖住浏览器启动瞬间的白屏（裸 URL 文本页）
        bool _splashHidden;
        bool _turnLatched;      // 本轮"轮到你出手"动画已触发过；标题复位（出现非回合内容）后重新武装
        string _lastTitle = "";
        /// <summary>最近一次标题命中信号的时间（供上层算"信号→切标签"的耗时）</summary>
        public DateTime LastTurnSignalAt = DateTime.MinValue;
        DateTime _lastVisionHit = DateTime.MinValue;
        readonly Form _form;
        bool _fullscreen;
        bool _muted;

        // 每个标签独立 RequestContext（独立 cookie/cache），支持多号同时在线
        public GamePanel(Form form, string cacheDir)
        {
            _form = form;
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;

            _tag = Path.GetFileName(cacheDir);
            // Flash 组件/本地存储缓存上限：必须在插件首次加载前写好 mms.cfg
            FlashCache.Prepare(cacheDir, Settings.Current.CacheSizeMb);
            var rcSettings = new RequestContextSettings { CachePath = cacheDir };
            _requestContext = new RequestContext(rcSettings, new PluginAllowContextHandler());
        }

        /// <summary>刷新游戏页（标签内 ⟳ 按钮）</summary>
        public void Reload()
        {
            try { if (_browser != null) _browser.Reload(); }
            catch { }
        }

        /// <summary>用户手动静音状态（标签内音量按钮控制）</summary>
        public bool ManualMuted;

        /// <summary>回合开始时的行为（托管面板每账号选择）；FollowGlobal 仅保留用于旧配置兼容，UI 已移除</summary>
        public enum TurnBehavior { FollowGlobal = 0, SwitchTab = 1, AutoPass = 2, AutoBury = 3, None = 9 }

        public TurnBehavior Turn = TurnBehavior.SwitchTab;

        /// <summary>自动P（由 Turn 派生）</summary>
        public bool AutoPass { get { return Turn == TurnBehavior.AutoPass; } }

        /// <summary>房间自动准备/开始（该账号）</summary>
        public bool RoomReadyAuto;

        /// <summary>1+2 自埋（由 Turn 派生）</summary>
        public bool AutoBury { get { return Turn == TurnBehavior.AutoBury; } }

        /// <summary>本标签的独立倍速（1.0~5.0）</summary>
        double _speed = 1.0;
        public double Speed { get { return _speed; } set { _speed = value; } }

        /// <summary>任一账号开了房间托管时为 true：后台标签保持可见并继续渲染，才能截图</summary>
        public static bool KeepRendering;


        /// <summary>标签标识（账号名，用于日志）</summary>
        public string AccountTag { get { return _tag; } }

        /// <summary>该标签使用的缓存目录名（acc_xxx / acc_xxx_2），供「清空缓存」判断是否在用</summary>
        public string CacheDirName { get { return _tag; } }

        /// <summary>浏览器是否已经初始化完成（未初始化时截图会失败）</summary>
        public bool IsLoaded
        {
            get { try { return _browser != null && _browser.IsBrowserInitialized; } catch { return false; } }
        }

        // ---- 自动过回合：给指定标签发 P 键 ----
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")]
        static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
        delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        const uint WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_CHAR = 0x0102;

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT
        {
            public ushort wVk, wScan;
            public uint dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT
        {
            public int dx, dy;
            public uint mouseData, dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        struct INPUT
        {
            [FieldOffset(0)] public uint type;
            [FieldOffset(4)] public MOUSEINPUT mi;
            [FieldOffset(4)] public KEYBDINPUT ki;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        const uint GA_ROOT = 2;

        /// <summary>在浏览器控件下找渲染窗口（Chrome_RenderWidgetHostHWND）</summary>
        static IntPtr FindRenderWidget(IntPtr root)
        {
            IntPtr found = IntPtr.Zero;
            if (root == IntPtr.Zero) return found;
            try
            {
                EnumChildWindows(root, delegate (IntPtr h, IntPtr l)
                {
                    var sb = new StringBuilder(256);
                    GetClassName(h, sb, sb.Capacity);
                    string cls = sb.ToString();
                    if (cls.StartsWith("Chrome_RenderWidgetHost"))
                    {
                        found = h;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return found;
        }

        /// <summary>
        /// 向本标签的页面发送一次 P 键（自动过回合用），不切标签、不抢前台窗口。
        /// 注意：CefSharp 87 默认 windowed 渲染下 host.SendKeyEvent 是无效的（官方注明只用于 windowless），
        /// 所以真正起作用的是给该标签的 render widget 窗口 PostMessage WM_KEYDOWN/UP。
        /// </summary>
        /// <returns>诊断信息（写进 auto_pass.log）</returns>
        public string SendPassKey()
        {
            string how = "none";
            try
            {
                // 1) 让 CEF 内部把焦点给这个标签（不改变系统前台窗口）
                var ib = _browser == null ? null : _browser.GetBrowser();
                var host = ib == null ? null : ib.GetHost();
                if (host != null)
                {
                    try { host.SetFocus(true); how = "cef-focus"; } catch { }
                }

                // 2) 给渲染窗口投递真实按键消息（windowed 模式下这条才是有效的）
                var hwnd = FindRenderWidget(_browser == null ? IntPtr.Zero : _browser.Handle);
                how = "hwnd=0+" + how;
                if (hwnd != IntPtr.Zero)
                {
                    const int VK_P = 0x50, SC_P = 0x19;   // P 的扫描码，lParam 里要用它而不是虚拟键码
                    IntPtr down = (IntPtr)((SC_P << 16) | 1);            // repeat=1, scancode
                    IntPtr up = (IntPtr)unchecked((int)(0xC0000000u | ((uint)SC_P << 16) | 1));
                    PostMessage(hwnd, WM_KEYDOWN, (IntPtr)VK_P, down);
                    System.Threading.Thread.Sleep(30);
                    PostMessage(hwnd, WM_KEYUP, (IntPtr)VK_P, up);
                    how = "postmsg(0x" + hwnd.ToInt64().ToString("X") + ")+" + how;
                }

                // 3) 仍然走一遍 CEF 的 API（windowless 环境或某些版本会生效）
                if (host != null)
                {
                    var ke = new KeyEvent { Type = KeyEventType.RawKeyDown, WindowsKeyCode = 0x50, NativeKeyCode = 0x19 };
                    var ku = new KeyEvent { Type = KeyEventType.KeyUp, WindowsKeyCode = 0x50, NativeKeyCode = 0x19 };
                    host.SendKeyEvent(ke);
                    host.SendKeyEvent(ku);
                }
            }
            catch (Exception ex) { how += " EX:" + ex.Message; }
            return how;
        }

        [DllImport("user32.dll")]
        static extern bool PostMessageMouse(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        const uint WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_MOUSEMOVE = 0x0200;

        /// <summary>
        static void KeyLParam(uint vk, out int up, out int down)
        {
            int sc = (int)(MapVirtualKey(vk, 0) & 0xFF);
            down = (sc << 16) | 1;
            up = unchecked((int)(0xC0000000u | ((uint)sc << 16) | 1));
        }

        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);

        void PostKey(IntPtr hwnd, uint vk)
        {
            int up, down;
            KeyLParam(vk, out up, out down);
            PostMessage(hwnd, WM_KEYDOWN, (IntPtr)vk, (IntPtr)down);
            System.Threading.Thread.Sleep(30);
            PostMessage(hwnd, WM_KEYUP, (IntPtr)vk, (IntPtr)up);
        }

        /// <summary>
        /// 1+2 自埋序列：方向键（左/右交替）+ 1 + 2 + 按住空格 100ms 再松开。
        /// </summary>
        public string SendBurySequence(bool left)        {
            try
            {
                if (_browser == null || !_browser.IsHandleCreated || _browser.Handle == IntPtr.Zero) return "no-hwnd";
                var hwnd = FindRenderWidget(_browser.Handle);
                if (hwnd == IntPtr.Zero) return "no-hwnd";
                if (_browser != null)
                {
                    var ib = _browser.GetBrowser();
                    if (ib != null && ib.GetHost() != null) { try { ib.GetHost().SetFocus(true); } catch { } }
                }

                PostKey(hwnd, left ? 0x25u : 0x27u);   // VK_LEFT / VK_RIGHT
                PostKey(hwnd, 0x31u);                  // '1'
                PostKey(hwnd, 0x32u);                  // '2'

                int up, down;
                KeyLParam(0x20u, out up, out down);    // 空格
                PostMessage(hwnd, WM_KEYDOWN, (IntPtr)0x20, (IntPtr)down);
                System.Threading.Thread.Sleep(10);
                PostMessage(hwnd, WM_KEYUP, (IntPtr)0x20, (IntPtr)up);
                return "ok(" + (left ? "左" : "右") + ")";
            }
            catch (Exception ex) { return "EX:" + ex.Message; }
        }

        /// <summary>
        /// 把一段文字填进游戏输入框：优先用系统级 SendInput 逐字发 Unicode（等同真实打字，
        /// Flash 文本域能收到 WM_CHAR）；窗口不在前台时退回 PostMessage WM_CHAR。
        /// </summary>
        public bool PasteText(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                var ib = _browser == null ? null : _browser.GetBrowser();
                var host = ib == null ? null : ib.GetHost();
                if (host != null) { try { host.SetFocus(true); } catch { } }
            }
            catch { }
            try { System.Threading.Thread.Sleep(60); } catch { }   // 等焦点落到渲染窗口再发字符

            IntPtr hwnd = GetRenderWidgetHandle();
            if (hwnd == IntPtr.Zero)
            {
                VoiceDiag.Log("paste: 找不到渲染窗口");
                return false;
            }

            IntPtr root = GetAncestor(hwnd, GA_ROOT);
            bool foreground = root != IntPtr.Zero && GetForegroundWindow() == root;
            VoiceDiag.Log("paste: len=" + text.Length + " hwnd=" + hwnd + " foreground=" + foreground);

            if (foreground)
            {
                int sent = SendUnicodeText(text);
                VoiceDiag.Log("paste: SendInput n=" + sent + "/" + (text.Length * 2));
                if (sent > 0) return true;
            }

            // 不在前台或 SendInput 失败：直接给渲染窗口塞字符
            int n = 0;
            foreach (char ch in text)
            {
                if (ch == '\r' || ch == '\n') continue;
                PostMessage(hwnd, WM_CHAR, (IntPtr)ch, (IntPtr)1);
                n++;
            }
            VoiceDiag.Log("paste: post WM_CHAR n=" + n);
            return n > 0;
        }

        /// <summary>
        /// 把文本填进游戏当前输入框并回车（多开助手「填入2级密码」用）。
        /// 调用前请确保游戏里 2 级密码输入框已经获得焦点。
        /// </summary>
        public bool FillTextAndEnter(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            bool ok = false;
            try { ok = PasteText(text); } catch { ok = false; }
            if (!ok) return false;

            try { System.Threading.Thread.Sleep(80); } catch { }
            try
            {
                const int VK_RETURN = 13;
                if (!PlaybackKey(VK_RETURN, true, 0, 1500)) PlaybackKeyFallback(VK_RETURN, true, 0);
                try { System.Threading.Thread.Sleep(30); } catch { }
                if (!PlaybackKey(VK_RETURN, false, 0, 1500)) PlaybackKeyFallback(VK_RETURN, false, 0);
                return true;
            }
            catch { return false; }
        }

        static int SendUnicodeText(string text)
        {
            int sent = 0;
            try
            {
                foreach (char ch in text)
                {
                    if (ch == '\r' || ch == '\n') continue;
                    var down = new INPUT
                    {
                        type = 1,   // INPUT_KEYBOARD
                        ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = 0x0004, time = 0, dwExtraInfo = IntPtr.Zero },   // KEYEVENTF_UNICODE
                    };
                    var up = new INPUT
                    {
                        type = 1,
                        ki = new KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = 0x0004 | 0x0002, time = 0, dwExtraInfo = IntPtr.Zero }, // 抬起
                    };
                    var arr = new[] { down, up };
                    sent += (int)SendInput(2, arr, Marshal.SizeOf(typeof(INPUT)));
                    System.Threading.Thread.Sleep(6);
                }
            }
            catch { }
            return sent;
        }

        /// <summary>兜底：向渲染窗口 PostMessage Ctrl+V（旧的粘贴方式）</summary>
        void PostPasteKeys()
        {
            try
            {
                IntPtr hwnd = GetRenderWidgetHandle();
                if (hwnd == IntPtr.Zero) return;
                int scCtrl = (int)(MapVirtualKey(0x11, 0) & 0xFF);
                int scV = (int)(MapVirtualKey(0x56, 0) & 0xFF);
                PostMessage(hwnd, WM_KEYDOWN, (IntPtr)0x11, (IntPtr)((scCtrl << 16) | 1));
                PostMessage(hwnd, WM_KEYDOWN, (IntPtr)0x56, (IntPtr)((scV << 16) | 1));
                System.Threading.Thread.Sleep(40);
                PostMessage(hwnd, WM_KEYUP, (IntPtr)0x56, (IntPtr)unchecked((int)(0xC0000000u | ((uint)scV << 16) | 1)));
                PostMessage(hwnd, WM_KEYUP, (IntPtr)0x11, (IntPtr)unchecked((int)(0xC0000000u | ((uint)scCtrl << 16) | 1)));
            }
            catch { }
        }

        /// <summary>
        /// 力度帮打：按住空格 holdMs 毫秒再松开（时长由调用方按 24帧/秒、倍速换算好）。
        /// 异步执行，不阻塞 UI；返回 false 表示找不到可用的渲染窗口。
        /// </summary>
        public bool BeginHoldSpace(int holdMs, Action done)
        {
            try
            {
                if (_browser == null || !_browser.IsHandleCreated || _browser.Handle == IntPtr.Zero) return false;
                IntPtr hwnd = _lastRenderHwnd;
                if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) hwnd = FindRenderWidget(_browser.Handle);
                if (hwnd == IntPtr.Zero) return false;

                var ib = _browser.GetBrowser();
                var host = ib == null ? null : ib.GetHost();
                if (host != null) { try { host.SetFocus(true); } catch { } }

                int up, down;
                KeyLParam(0x20u, out up, out down);
                PostMessage(hwnd, WM_KEYDOWN, (IntPtr)0x20, (IntPtr)down);

                var t = new Timer { Interval = Math.Max(60, holdMs) };
                t.Tick += delegate
                {
                    t.Stop(); t.Dispose();
                    try
                    {
                        IntPtr h = IsWindow(hwnd) ? hwnd : FindRenderWidget(_browser == null ? IntPtr.Zero : _browser.Handle);
                        if (h != IntPtr.Zero) PostMessage(h, WM_KEYUP, (IntPtr)0x20, (IntPtr)up);
                    }
                    catch { }
                    if (done != null) { try { done(); } catch { } }
                };
                t.Start();
                return true;
            }
            catch { return false; }
        }

        /// <summary>在页面里点一下（画面坐标 = 截图坐标，未缩放的 canvas 游戏成立）</summary>
        IntPtr _lastRenderHwnd;   // 最近一次取样用的渲染窗口，点击必须复用同一个

        public bool ClickAt(Point p) { string how; return ClickAt(p, out how); }

        /// <summary>
        /// 房间托管点击。返回实际通道（cdp / post），写进 room_auto.log 方便排查。
        /// 优先走 DevTools：PostMessage 的 WM_LBUTTONDOWN 会让 Chromium 把**键盘焦点**设到
        /// 那个渲染窗口。后台账号自动准备时点的是后台标签，焦点被抢走就表现为
        /// "焦点不在游戏"；后台标签也没做过 IME 切英文，后续按字母会触发中文输入法。
        /// CDP 注入只进入页面，不改变系统/控件焦点。
        /// </summary>
        public bool ClickAt(Point p, out string how)
        {
            how = "";
            if (ClickByCdp(p)) { how = "cdp"; return true; }
            try
            {
                // 兜底：DevTools 不可用（页面未就绪）时退回 PostMessage
                // 房间取色用的是逻辑 1000/1600 坐标；PostMessage 需要物理客户区坐标
                double z = GetPageScale();
                if (z > 0.01 && Math.Abs(z - 1.0) > 0.001)
                    p = new Point((int)Math.Round(p.X * z), (int)Math.Round(p.Y * z));
                // 必须用取样时那个窗口，否则可能点到别的标签（Handle=0 时枚举会扫到全桌面）
                var hwnd = _lastRenderHwnd;
                if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
                IntPtr lp = (IntPtr)((p.Y << 16) | (p.X & 0xFFFF));
                PostMessage(hwnd, WM_MOUSEMOVE, IntPtr.Zero, lp);
                System.Threading.Thread.Sleep(20);
                PostMessage(hwnd, WM_LBUTTONDOWN, (IntPtr)1, lp);
                System.Threading.Thread.Sleep(40);
                PostMessage(hwnd, WM_LBUTTONUP, IntPtr.Zero, lp);
                how = "post";
                return true;
            }
            catch { return false; }
        }

        /// <summary>CDP 鼠标点击（CSS 坐标；逻辑视口 1000×600 与 CSS 一致）</summary>
        bool ClickByCdp(Point css)
        {
            try
            {
                var input = InputClient;
                if (input == null) return false;
                lock (_inputLock)
                {
                    var mv = input.DispatchMouseEventAsync("mouseMoved", css.X, css.Y,
                        null, null, null, 0, 0, 0, null);
                    if (!mv.Wait(900)) return false;
                    var dn = input.DispatchMouseEventAsync("mousePressed", css.X, css.Y,
                        null, null, CefSharp.DevTools.Input.MouseButton.Left, 1, 1, 0, null);
                    if (!dn.Wait(900)) return false;
                    var up = input.DispatchMouseEventAsync("mouseReleased", css.X, css.Y,
                        null, null, CefSharp.DevTools.Input.MouseButton.Left, 0, 1, 0, null);
                    return up.Wait(900);
                }
            }
            catch { return false; }
        }

        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        /// <summary>
        /// 房间按钮取点判状态：直接用 GDI 把该标签窗口画到内存位图取 3×3 平均色，
        /// 不走 DevTools、不编 PNG（1 秒一次也几乎不耗）。
        /// </summary>
        public RoomAuto.State ProbeRoom(out Point click) { string d; return ProbeRoom(out click, out d); }

        /// <summary>带诊断：返回取到的颜色/坐标，排查用</summary>
        public RoomAuto.State ProbeRoom(out Point click, out string diag)
        {
            click = Point.Empty;
            diag = "";
            double pageScale = GetPageScale();
            if (pageScale <= 0.01) pageScale = 1.0;
            // 画面按系统 DPI 放大后，物理宽度要除以 zoom 才是逻辑 1000/1600
            int bw = _browser == null ? 0 : (int)Math.Round(_browser.Width / pageScale);
            int bh = _browser == null ? 0 : (int)Math.Round(_browser.Height / pageScale);
            Point[] pts; Point cPt;
            if (!RoomAuto.Region(bw, out pts, out cPt)) { diag = "宽度不匹配 W=" + bw; return RoomAuto.State.None; }

            Color[] cols = null; string how = "";
            int cw = 0, ch = 0; string note = "";

            // ① 正在看的标签先用 PrintWindow（毫秒级）。DevTools 截图要 1s+，
            //    还会强制渲染一帧，长按蓄力/走位时会明显卡顿。
            if (_active)
            {
                if (SampleWindowPoints(pts, pageScale, out cols, out cw, out ch, out note))
                    how = "printwindow " + cw + "x" + ch;
            }

            // ② 后台标签 / 上一步失败：DevTools（按标签各自渲染，能区分后台标签）。
            //    只截右下角那几个取色点的小区域（clip），比整屏 1000x600 快一个数量级，
            //    避免每秒整屏截图把渲染线程拖住。
            if (cols == null)
            {
                int minX = int.MaxValue, minY = int.MaxValue, maxX = 0, maxY = 0;
                foreach (var p in pts)
                {
                    if (p.X < minX) minX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y > maxY) maxY = p.Y;
                }
                const int pad = 8;
                int cx = Math.Max(0, minX - pad), cy = Math.Max(0, minY - pad);
                int cwd = (maxX - minX) + pad * 2 + 1, chh = (maxY - minY) + pad * 2 + 1;

                byte[] png = CapturePngClip(cx, cy, cwd, chh, 900);
                int ox = cx, oy = cy, clipW = cwd, clipH = chh;
                if (png == null)
                {
                    png = CapturePngForAnalysis(1500);   // clip 失败 → 退回整屏（已归一化到逻辑分辨率）
                    ox = 0; oy = 0; clipW = 0; clipH = 0;
                }
                if (png != null)
                {
                    try
                    {
                        using (var ms = new System.IO.MemoryStream(png))
                        using (var bmp = new Bitmap(ms))
                        {
                            if (bw < 900) bw = bmp.Width;
                            int bw2 = bmp.Width, bh2 = bmp.Height;
                            double kx = clipW > 0 ? (double)bw2 / clipW : 1.0;
                            double ky = clipH > 0 ? (double)bh2 / clipH : 1.0;
                            cols = new Color[pts.Length];
                            bool ok = true;
                            for (int i = 0; i < pts.Length; i++)
                            {
                                int sx = (int)Math.Round((pts[i].X - ox) * kx);
                                int sy = (int)Math.Round((pts[i].Y - oy) * ky);
                                if (sx < 1 || sy < 1 || sx + 1 >= bw2 || sy + 1 >= bh2) { ok = false; break; }
                                int r = 0, g = 0, b = 0, n = 0;
                                for (int dy = -1; dy <= 1; dy++)
                                    for (int dx = -1; dx <= 1; dx++)
                                    {
                                        Color c = bmp.GetPixel(sx + dx, sy + dy);
                                        r += c.R; g += c.G; b += c.B; n++;
                                    }
                                cols[i] = Color.FromArgb(r / n, g / n, b / n);
                            }
                            int sum = 0;
                            if (ok) foreach (var c in cols) sum += c.R + c.G + c.B;
                            if (!ok || sum <= 6 * pts.Length) cols = null;   // 黑帧 = 该标签没出帧
                            else how = "devtools" + (ox != 0 || oy != 0 ? "-clip" : "") + " " + bw2 + "x" + bh2;
                        }
                    }
                    catch { cols = null; }
                }
            }

            // ③ 兜底：PrintWindow（活动标签已经试过，不重复）
            if (cols == null && !_active)
            {
                if (SampleWindowPoints(pts, pageScale, out cols, out cw, out ch, out note))
                    how = "printwindow " + cw + "x" + ch;
            }
            if (cols == null)
            {
                diag = "取色失败 printwindow=" + note + " ctrl=" + bw + "x" + bh;
                return RoomAuto.State.None;
            }

            var st = RoomAuto.Classify(cols, bw >= 1500 ? 1600 : 1000, out click);
            var sb = new System.Text.StringBuilder();
            sb.Append(how + " pts=");
            for (int i = 0; i < cols.Length; i++)
                sb.Append(string.Format("#{0:x2}{1:x2}{2:x2} ", cols[i].R, cols[i].G, cols[i].B));
            sb.Append("→ " + st);
            diag = sb.ToString();
            return st;
        }

        /// <summary>把本标签窗口画到内存位图，取多个点的 3×3 平均色</summary>
        bool SampleWindowPoints(Point[] pt, double scale, out Color[] colors, out int cw, out int ch, out string note)
        {
            colors = null; cw = 0; ch = 0; note = "";
            if (_browser == null || !_browser.IsHandleCreated || _browser.Handle == IntPtr.Zero)
            { note = "浏览器控件尚未创建"; return false; }
            var hwnd = FindRenderWidget(_browser.Handle);
            if (hwnd == IntPtr.Zero) { note = "找不到渲染窗口"; return false; }
            _lastRenderHwnd = hwnd;
            RECT rc;
            if (!GetClientRect(hwnd, out rc)) { note = "GetClientRect失败"; return false; }
            int w = rc.Right, h = rc.Bottom;
            cw = w; ch = h;
            if (scale <= 0) scale = 1.0;
            foreach (var p in pt)
            {
                int px = (int)Math.Round(p.X * scale);
                int py = (int)Math.Round(p.Y * scale);
                if (w < px + 2 || h < py + 2) { note = "客户区比坐标小"; return false; }
            }

            lock (_capLock)
            {
                using (var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        IntPtr hdc = g.GetHdc();
                        bool ok = PrintWindow(hwnd, hdc, 2);   // PW_RENDERFULLCONTENT
                        g.ReleaseHdc(hdc);
                        if (!ok) { note = "PrintWindow失败"; return false; }
                    }
                    colors = new Color[pt.Length];
                    for (int i = 0; i < pt.Length; i++)
                    {
                        int r = 0, gg = 0, b = 0, n = 0;
                        int px0 = (int)Math.Round(pt[i].X * scale);
                        int py0 = (int)Math.Round(pt[i].Y * scale);
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                Color px = bmp.GetPixel(px0 + dx, py0 + dy);
                                r += px.R; gg += px.G; b += px.B; n++;
                            }
                        colors[i] = Color.FromArgb(r / n, gg / n, b / n);
                    }
                    int sum = 0;
                    foreach (var c in colors) sum += c.R + c.G + c.B;
                    if (sum <= 6 * pt.Length) { note = "PrintWindow全黑"; return false; }
                    return true;
                }
            }
        }

        /// <summary>切换手动静音，返回切换后的状态</summary>
        public bool ToggleManualMute()
        {
            ManualMuted = !ManualMuted;
            return ManualMuted;
        }

        /// <summary>应用实际静音（手动静音 或 多开自动静音 由 MainForm 计算后传入）</summary>
        public void ApplyMuted(bool muted)
        {
            _muted = muted;
            try
            {
                var ib = _browser == null ? null : _browser.GetBrowser();
                var host = ib == null ? null : ib.GetHost();
                if (host != null) host.SetAudioMuted(muted);
            }
            catch { }
        }

        public void LoadGame(string url)
        {
            CreateBrowser(url);
        }

        /// <summary>
        /// 掉线重连：销毁旧浏览器，用刚登录拿到的新游戏 URL 重建。
        /// 不能只调 Reload()——游戏 URL 里的 key 是一次性的，重载原地址会停在失效页。
        /// </summary>
        public void RestartBrowser(string url)
        {
            try
            {
                _session++;              // 先作废旧浏览器的所有回调
                var old = _browser;
                _browser = null;
                _dt = null;
                _gameLoaded = false;
                _disconnectReported = false;
                _splashHidden = false;
                _lastTitle = "";
                _turnLatched = false;
                if (old != null)
                {
                    try { Controls.Remove(old); } catch { }
                    try
                    {
                        var ib = old.GetBrowser();
                        if (ib != null) ib.CloseBrowser(true);
                    }
                    catch { }
                    try { old.Dispose(); } catch { }
                }
                CreateBrowser(url);
            }
            catch { }
        }

        /// <summary>内部：按 URL 创建浏览器控件并挂事件（首开和重连共用）</summary>
        void CreateBrowser(string url)
        {
            int sid = ++_session;
            _gameLoaded = false;
            _disconnectReported = false;
            _atLoginPage = false;
            // KeepActiveBrowser：吞掉去激活消息，避免 Flash 因失焦变暗/暂停
            _browser = new KeepActiveBrowser(url, _requestContext) { Dock = DockStyle.Fill };
            _browser.LifeSpanHandler = new ExternalPopupHandler();
            // 会话号校验：旧浏览器在销毁过程中迟到的事件不能把新会话再判成掉线
            _browser.RequestHandler = new ProbeRequestHandler(_tag, delegate (string kind, string detail)
            {
                if (sid == _session) ReportDisconnect(kind, detail);
            }, delegate (string navUrl, bool userGesture)
            {
                if (sid == _session) CheckLeaveGame(navUrl, userGesture);
            });
            _browser.LoadHandler = new GameLoadHandler(delegate (string kind, string detail)
            {
                if (sid == _session) ReportDisconnect(kind, detail);
            });
            _browser.JsDialogHandler = new AutoConfirmJsDialogHandler();
            // 变速：插件进程通常在页面加载完成前就创建了，必须在导航开始时就登记标签，
            // 否则 ppapi 进程会被当作"无主"，倍速下拉写不进去（表现为倍速不生效）。
            _browser.FrameLoadStart += delegate (object fs, FrameLoadStartEventArgs e)
            {
                if (sid != _session) return;
                try { if (e.Frame != null && e.Frame.IsMain) SpeedEngine.TabStarted(this); }
                catch { }
            };
            // CEF 的 SetZoomLevel 是"当前页面临时缩放"，跨域导航后会被重置回 100%：
            // 登录页 ddts.wan.com → 游戏页 ddt.7road.net 正好是跨域，zoom 一丢，
            // 窗口已经是 1000×600×缩放 的物理尺寸，游戏就缩在左上角不再跟着窗口放大。
            // 地址变化（导航提交）和主框架加载结束都补一次，保证游戏页始终按窗口缩放。
            _browser.AddressChanged += delegate
            {
                if (sid == _session) ApplyZoom();
            };
            // 浏览器一初始化就补挂一次（FrameLoadEnd 之前也可能已有内部窗口）
            _browser.IsBrowserInitializedChanged += delegate
            {
                if (sid != _session) return;
                if (!_browser.IsBrowserInitialized) return;
                try { NoDeactivate.Hook(Handle); } catch { }
                ApplyZoom();
                // 缩放诊断：DSF 方案下 devicePixelRatio = DSF × 页面 zoom，正常应等于界面缩放；
                // 若明显不相等，1000×600 的 Flash 会被裁切/留白，写进 Data/display_dpi.log 方便排查。
                try
                {
                    _browser.EvaluateScriptAsync("window.devicePixelRatio").ContinueWith(delegate (System.Threading.Tasks.Task<CefSharp.JavascriptResponse> t)
                    {
                        try
                        {
                            var r = t.Result;
                            if (r == null || !r.Success) return;
                            double dpr = Convert.ToDouble(r.Result);
                            double want = Dpi.CefDeviceScale * _pageZoom;
                            // Chromium 的 DPR 可能含 page zoom，也可能只反映 DSF，两者都算正常
                            if (Math.Abs(dpr - want) > 0.02 && Math.Abs(dpr - Dpi.CefDeviceScale) > 0.02)
                                Diag.Log("display_dpi.log", "tag=" + _tag + " dpr mismatch: got=" +
                                    dpr.ToString("0.###") + " want=" + want.ToString("0.###"));
                        }
                        catch { }
                    });
                }
                catch { }
            };
            // 页面标题监控（浏览器标签上显示的那个 document.title）：记录变化，用来核对
            // "轮到我出手" 时标题是否会变。每个标签单独一个文件：Data/title_<tag>.log
            _browser.TitleChanged += delegate (object s2, TitleChangedEventArgs e)
            {
                if (sid != _session) return;
                try
                {
                    string dir = Paths.DataDir;
                    Directory.CreateDirectory(dir);
                    string title = e.Title ?? "";
                    _lastTitle = title;
                    File.AppendAllText(Path.Combine(dir, "title_" + _tag + ".log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " | " + title + " | " + (_browser.Address ?? "") + Environment.NewLine);

                    // 回合判定：游戏会把 document.title 改成「轮到你出手了」，随后逐字滚动。
                    // 动画任意一帧都算命中（后台标签同样收得到，且不依赖截图）。
                    string t = title.Trim();
                    bool turnTitle = IsTurnTitle(title);

                    if (!turnTitle)
                    {
                        // 出现回合动画以外的标题（通常是动画结束、恢复成游戏名）→ 重新武装下一次触发
                        if (_turnLatched)
                        {
                            _turnLatched = false;
                            try
                            {
                                File.AppendAllText(Path.Combine(dir, "turn_title.log"),
                                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + _tag + " REARM | " + t + Environment.NewLine);
                            }
                            catch { }
                        }
                        return;
                    }

                    if (_turnLatched) return;
                    _turnLatched = true;          // 置位：一次出手只切一次，直到标题复位
                    LastTurnSignalAt = DateTime.Now;
                    File.AppendAllText(Path.Combine(dir, "turn_title.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " " + _tag + " " + t + Environment.NewLine);
                    if (TurnSignaled != null) TurnSignaled(this, EventArgs.Empty);
                    // 全局「自动切标签」关了也要给自动过回合留信号：该账号开着 AutoPass 时同样触发
                    // 由主窗体按「每账号设置 > 全局开关」决定要不要执行
                    if (TurnDetected != null)
                        TurnDetected(this, EventArgs.Empty);
                }
                catch { }
            };
            // Flash 自动运行（详见 docs/protocol.md）
            _browser.FrameLoadEnd += delegate (object fs, FrameLoadEndEventArgs e)
            {
                if (sid != _session) return;
                // 主框架加载完再补一次 zoom：AddressChanged 之后导航提交仍可能把它冲掉
                try { if (e.Frame != null && e.Frame.IsMain) ApplyZoom(); } catch { }
                try
                {
                    // 变速：告诉引擎"这个标签开始加载游戏页了"，之后新出的插件进程归它
                    SpeedEngine.TabStarted(this);
                    // 挂上"不去激活"钩子（CEF 内部窗口在导航后才创建，这里每次加载都补挂一次）
                    int n = NoDeactivate.Hook(Handle);
                    File.AppendAllText(Paths.Data("nodeactivate.log"),
                        DateTime.Now.ToString("HH:mm:ss") + " " + _tag + " hooked=" + n + Environment.NewLine);
                }
                catch { }
                try
                {
                    if (e.Frame != null && e.Frame.IsMain && e.Url != null
                        && e.Url.IndexOf("Default.aspx", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        HideSplash();
                        _gameLoaded = true;             // 游戏页真正起来了：看门狗从这里开始武装
                        _disconnectReported = false;
                        _atLoginPage = false;
                        LogScaleDiag();                // 记录 zoom/视口/DPR，排查"画面没跟着窗口放大"
                    }
                }
                catch { }
                try
                {
                    var ib = _browser.GetBrowser();
                    if (ib == null) return;
                    var host = ib.GetHost();
                    if (host == null) return;
                    var ctx = host.RequestContext;
                    if (ctx == null) return;
                    string err;
                    ctx.SetPreference("profile.default_content_setting_values.plugins", 1, out err);
                    ctx.SetPreference("profile.content_settings.exceptions.plugins",
                        "{\"http://[*.]7road.net:*\":{\"setting\":1},\"https://[*.]7road.net:*\":{\"setting\":1}}", out err);
                }
                catch { }

                // ddtclientLogin 返回 <pre> 纯文本游戏 URL —— 提取并跳转（原客户端同款逻辑）
                try
                {
                    if (e.Frame != null && e.Frame.IsMain && e.Url != null && e.Url.Contains("ddtclientLogin"))
                    {
                        e.Frame.GetSource(new StringVisitor(html =>
                        {
                            try
                            {
                                var m = System.Text.RegularExpressions.Regex.Match(html, "https?://[^\\s<>\"']+");
                                if (!m.Success) return;
                                string gameUrl = m.Value.Replace("&amp;", "&");
                                BeginInvoke((Action)delegate
                                {
                                    if (_browser != null) _browser.Load(gameUrl);
                                });
                            }
                            catch { }
                        }));
                    }
                }
                catch { }

                // 游戏页：页面底色改黑，避免「完整窗口」缩放后背景图之外露出白边
                try
                {
                    if (e.Frame != null && e.Frame.IsMain && e.Url != null && e.Url.Contains("Default.aspx"))
                    {
                        e.Frame.ExecuteJavaScriptAsync(
                            "document.documentElement.style.backgroundColor='#000';" +
                            "if(document.body){document.body.style.backgroundColor='#000';}");
                    }
                }
                catch { }
            };
            Controls.Add(_browser);
            _browser.BringToFront();

            // 深色遮罩：盖住标签刚打开时浏览器先渲染的空白页 / 裸 URL 文本页，等游戏页真正加载完再揭开
            ShowSplash();

            // Flash 占位符激活：CEF 内部鼠标事件（可信手势）—— 18 秒后程序化左键点击页面中心
            var activationTimer = new Timer { Interval = 18000 };
            int actStep = 0;
            activationTimer.Tick += delegate
            {
                if (sid != _session) { activationTimer.Stop(); activationTimer.Dispose(); return; }
                try
                {
                    var ib = _browser.GetBrowser();
                    var host = ib == null ? null : ib.GetHost();
                    if (host == null) return;
                    actStep++;
                    int cx = Math.Max(1, _browser.Width / 2);
                    int cy = Math.Max(1, _browser.Height / 2);
                    if (actStep == 1)
                    {
                        host.SendMouseClickEvent(new MouseEvent(cx, cy, CefEventFlags.None), MouseButtonType.Left, false, 0);
                    }
                    else if (actStep == 2)
                    {
                        host.SendMouseClickEvent(new MouseEvent(cx, cy, CefEventFlags.None), MouseButtonType.Left, true, 0);
                        activationTimer.Stop();
                    }
                }
                catch { }
            };
            activationTimer.Start();
        }

        void HideSplash()
        {
            if (_splashHidden || _splash == null) return;
            _splashHidden = true;
            try { _splash.Visible = false; _splash.Dispose(); _splash = null; } catch { }
        }

        /// <summary>显示深色遮罩（首开和重连共用）。重连时先盖住，等新会话加载完再揭开。</summary>
        void ShowSplash()
        {
            try
            {
                if (_splash != null) { try { _splash.Dispose(); } catch { } _splash = null; }
                _splashHidden = false;
                _splash = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(16, 18, 24) };
                Controls.Add(_splash);
                _splash.BringToFront();
                int sid = _session;
                var splashTimer = new Timer { Interval = 8000 };
                splashTimer.Tick += delegate
                {
                    splashTimer.Stop();
                    splashTimer.Dispose();
                    if (sid == _session) HideSplash();   // 8 秒兜底揭开，避免一直黑着
                };
                splashTimer.Start();
            }
            catch { }
        }

        /// <summary>
        /// 主框架离开游戏页。DDTank 的 config.xml 里 LOGIN_PATH = https://ddts.wan.com/index/guide，
        /// socket 断开后 SWF 会自动跳到这个登录页——页面加载本身不报错，只能从这里判断掉线。
        /// 带用户手势的（玩家点「退出」）只记录不自动重连，避免和用户操作打架。
        /// </summary>
        void CheckLeaveGame(string url, bool userGesture)
        {
            if (!_gameLoaded) return;   // 登录/加载阶段本来就会在几个 URL 之间跳
            string u = url ?? "";
            if (u.Length == 0) return;
            if (u.StartsWith("about:", StringComparison.OrdinalIgnoreCase)) return;
            if (u.IndexOf("chrome-error", StringComparison.OrdinalIgnoreCase) >= 0) return;

            bool leavesGame =
                u.IndexOf("ddts.wan.com", StringComparison.OrdinalIgnoreCase) >= 0
                || u.IndexOf("/index/guide", StringComparison.OrdinalIgnoreCase) >= 0
                || u.IndexOf("ddt.7road.net", StringComparison.OrdinalIgnoreCase) < 0;
            if (!leavesGame) return;

            _atLoginPage = true;
            if (userGesture)
            {
                Diag.Log("disconnect.log", "tag=" + _tag + " 用户主动离开游戏页 url=" + u);
                return;
            }
            ReportDisconnect("returned-login", u);
        }

        /// <summary>掉线上报入口：本轮去重 + 记录 + 抛给主窗体（自动重连）</summary>
        internal void ReportDisconnect(string kind, string detail)
        {
            if (_disconnectReported) return;
            _disconnectReported = true;
            _gameLoaded = false;   // 掉线后游戏页已不可用，看门狗/重连自行恢复后再置回 true
            string url = "";
            try { url = _browser == null ? "" : (_browser.Address ?? ""); } catch { }
            Diag.Log("disconnect.log", "tag=" + _tag + " kind=" + kind + " detail=" + detail
                + " speed=" + Speed.ToString("0.0") + " loaded=" + _gameLoaded + " url=" + url);

            var h = Disconnected;
            if (h == null) return;
            Action fire = delegate { try { h(this, new GameDisconnectedArgs(kind, detail)); } catch { } };
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke(fire);
                else fire();
            }
            catch { }
        }

        CefSharp.DevTools.DevToolsClient _dt;

        /// <summary>
        /// 供屏距识别用：截当前标签画面（PNG）。**必须在后台线程调用**，
        /// DevTools 的响应要靠 UI 线程消息循环派发，在 UI 线程同步等待会死锁。
        /// </summary>
        readonly object _capLock = new object();

        public byte[] CapturePngForAnalysis() { return CapturePngForAnalysis(8000); }

        /// <summary>截图（DevTools）。timeoutMs 超时返回 null；同一标签串行，避免并发抢 DevTools。</summary>
        public byte[] CapturePngForAnalysis(int timeoutMs)
        {
            try
            {
                lock (_capLock)
                {
                var dt = _dt ?? _browser.GetDevToolsClient();
                if (dt == null) return null;
                _dt = dt;
                var task = dt.Page.CaptureScreenshotAsync("png", null, null, true);
                if (!task.Wait(timeoutMs)) return null;
                var resp = task.Result;
                return resp == null ? null : NormalizeAnalysisPng(resp.Data);
                }
            }
            catch { return null; }
        }

        /// <summary>把整屏分析截图归一化到逻辑分辨率（1000×600 / 1600×900），供风力/屏距使用</summary>
        byte[] NormalizeAnalysisPng(byte[] png)
        {
            try
            {
                double z = GetPageScale();
                if (Math.Abs(z - 1.0) <= 0.001) return png;
                Size phys = GetSurfaceSize();
                int lw = (int)Math.Round(phys.Width / z);
                int lh = (int)Math.Round(phys.Height / z);
                if (lw < 50 || lh < 50) return png;
                using (var ms = new System.IO.MemoryStream(png))
                using (var src = new Bitmap(ms))
                {
                    if (Math.Abs(src.Width - lw) <= 2 && Math.Abs(src.Height - lh) <= 2) return png;
                    using (var dst = new Bitmap(lw, lh))
                    {
                        using (var gg = Graphics.FromImage(dst))
                        {
                            gg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            gg.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                            gg.DrawImage(src, new Rectangle(0, 0, lw, lh));
                        }
                        using (var om = new System.IO.MemoryStream())
                        {
                            dst.Save(om, System.Drawing.Imaging.ImageFormat.Png);
                            return om.ToArray();
                        }
                    }
                }
            }
            catch { return png; }
        }

        /// <summary>只截指定矩形（CSS 像素）的 DevTools 截图，用于房间按钮取色；失败返回 null</summary>
        public byte[] CapturePngClip(int x, int y, int w, int h, int timeoutMs)
        {
            try
            {
                lock (_capLock)
                {
                    var dt = _dt ?? _browser.GetDevToolsClient();
                    if (dt == null) return null;
                    _dt = dt;
                    var clip = new CefSharp.DevTools.Page.Viewport
                    {
                        X = x,
                        Y = y,
                        Width = w,
                        Height = h,
                        Scale = 1,
                    };
                    var task = dt.Page.CaptureScreenshotAsync("png", null, clip, true);
                    if (!task.Wait(timeoutMs)) return null;
                    var resp = task.Result;
                    return resp == null ? null : resp.Data;
                }
            }
            catch { return null; }
        }

        // 先按"界面缩放 / 渲染倍率"给一个合理默认值：浏览器初始化早于 SetWindowMode 时，
        // 也不会出现"DSF=2 但 zoom=1"这种把页面放大两倍的瞬间。
        double _pageZoom = Dpi.Factor / Math.Max(0.1f, Dpi.CefDeviceScale);

        /// <summary>
        /// 界面放大：scale = 物理像素 / 逻辑像素（1.0 = 100%）。窗口物理尺寸 = 逻辑尺寸 × scale，
        /// CSS 视口仍保持 1000×600 / 1600×900，游戏坐标不变。
        /// CEF 启动时按同一个倍率（Dpi.CefDeviceScale）渲染，所以页面 zoom 通常为 1；
        /// 只有屏幕放不下、窗口被等比压小时 zoom &lt; 1（此时渲染分辨率仍按设置值，相当于超采样）。
        /// </summary>
        public void SetZoom(double scale)
        {
            if (scale <= 0) scale = 1.0;
            double dsf = Dpi.CefDeviceScale;
            if (dsf < 0.1) dsf = 1.0;
            _pageZoom = scale / dsf;
            ApplyZoom();
        }

        /// <summary>当前页面的 CSS zoom（不含 device scale）</summary>
        double CssZoom()
        {
            try
            {
                var ib = _browser == null ? null : _browser.GetBrowser();
                var host = ib == null ? null : ib.GetHost();
                if (host == null) return _pageZoom;
                return Math.Pow(1.2, host.GetZoomLevel());
            }
            catch { return _pageZoom; }
        }

        void ApplyZoom()
        {
            try
            {
                var ib = _browser == null ? null : _browser.GetBrowser();
                var host = ib == null ? null : ib.GetHost();
                if (host == null) return;
                double level = Math.Log(_pageZoom) / Math.Log(1.2); // Chromium 每级缩放 1.2 倍
                host.SetZoomLevel(level);
                // 不在这里回读 GetZoomLevel 判断是否被截断：SetZoomLevel 是异步生效，
                // 立刻读到的是旧值（曾误报 "want=0.8 got=1"）。实际值在 LogScaleDiag 里核对。
            }
            catch { }
        }

        /// <summary>
        /// 缩放诊断：游戏页加载完记录内容缩放 / DSF / CSS zoom / 渲染窗口尺寸 / 页面视口 / DPR。
        /// 正常应该是 "scale=界面放大 dsf=界面放大 cssZoom=1 browser=逻辑尺寸×放大 inner=逻辑尺寸"；
        /// 若 scale≈1 而 browser 已经放大，说明 zoom 被导航重置了（画面缩在左上角就是这么来的）。
        /// </summary>
        void LogScaleDiag()
        {
            try
            {
                var b = _browser;
                if (b == null || !b.IsBrowserInitialized) return;
                int bw = b.Width, bh = b.Height;
                // CEF 的 host 调用必须在 UI 线程：先取好再进 ContinueWith
                string scale = GetPageScale().ToString("0.###");
                string cssZoom = CssZoom().ToString("0.###");
                string dsf = Dpi.CefDeviceScale.ToString("0.###");
                // 页面加载后核对实际生效的 zoom（SetZoomLevel 异步生效，这里读到的才准）
                if (_pageZoom > 0.01 && Math.Abs(CssZoom() - _pageZoom) / _pageZoom > 0.02)
                    Diag.Log("display_dpi.log", "tag=" + _tag + " zoom clamped: want=" +
                        _pageZoom.ToString("0.###") + " got=" + cssZoom);
                b.EvaluateScriptAsync("window.innerWidth+'x'+window.innerHeight+' dpr='+window.devicePixelRatio")
                 .ContinueWith(delegate (System.Threading.Tasks.Task<CefSharp.JavascriptResponse> t)
                 {
                     try
                     {
                         var r = t.Result;
                         Diag.Log("display_dpi.log", "tag=" + _tag + " scale=" + scale
                             + " dsf=" + dsf
                             + " cssZoom=" + cssZoom
                             + " browser=" + bw + "x" + bh
                             + " inner=" + (r != null && r.Success ? Convert.ToString(r.Result) : "n/a"));
                     }
                     catch { }
                 });
            }
            catch { }
        }

        // ================= 操作录制/回放支持的坐标与输入 =================

        // RECT / GetClientRect 已在上面的房间取色区声明（Left/Top/Right/Bottom），这里直接复用
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetFocus();
        [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr child);
        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        /// <summary>该标签的渲染窗口句柄（操作录制的坐标基准）</summary>
        public IntPtr GetRenderWidgetHandle()
        {
            try { return FindRenderWidget(_browser == null ? IntPtr.Zero : _browser.Handle); }
            catch { return IntPtr.Zero; }
        }

        /// <summary>游戏画面尺寸（渲染窗口客户区，= 录制坐标的取值范围）</summary>
        public Size GetSurfaceSize()
        {
            IntPtr h = GetRenderWidgetHandle();
            RECT r;
            if (h != IntPtr.Zero && GetClientRect(h, out r)) return new Size(r.Right, r.Bottom);
            try { return _browser == null ? new Size(1000, 600) : _browser.Size; }
            catch { return new Size(1000, 600); }
        }

        /// <summary>屏幕坐标 → 游戏画面客户区坐标</summary>
        public bool ScreenToSurface(Point screen, out Point surface)
        {
            surface = Point.Empty;
            IntPtr h = GetRenderWidgetHandle();
            if (h == IntPtr.Zero) return false;
            var p = new POINT { X = screen.X, Y = screen.Y };
            if (!ScreenToClient(h, ref p)) return false;
            surface = new Point(p.X, p.Y);
            return true;
        }

        /// <summary>游戏画面在屏幕上的矩形（用于判断鼠标是否在游戏区域内）</summary>
        public bool GetSurfaceScreenRect(out Rectangle rect)
        {
            rect = Rectangle.Empty;
            IntPtr h = GetRenderWidgetHandle();
            if (h == IntPtr.Zero) return false;
            RECT r;
            if (!GetWindowRect(h, out r)) return false;
            rect = new Rectangle(r.Left, r.Top, Math.Max(1, r.Right - r.Left), Math.Max(1, r.Bottom - r.Top));
            return true;
        }

        /// <summary>内容缩放（物理像素 / CSS 像素）：CDP 的坐标是 CSS 像素，需要 clientPx / scale</summary>
        public double GetPageScale()
        {
            try
            {
                float dsf = Dpi.CefDeviceScale;
                if (dsf < 0.1f) dsf = 1f;
                var ib = _browser == null ? null : _browser.GetBrowser();
                var host = ib == null ? null : ib.GetHost();
                if (host == null) return dsf;   // 浏览器还没起来：按 zoom=1 估
                // CSS→物理 = device scale × 页面 zoom。所有"逻辑 1000×600 坐标 ↔ 物理像素"
                // 的换算（点击、取色、截图归一化、录制回放）都走这里。
                return Math.Pow(1.2, host.GetZoomLevel()) * dsf;
            }
            catch { return Dpi.CefDeviceScale < 0.1f ? 1.0 : Dpi.CefDeviceScale; }
        }

        /// <summary>键盘焦点是否在游戏页上（录制键盘事件时过滤用）</summary>
        public bool HasInputFocus()
        {
            try
            {
                IntPtr f = GetFocus();
                if (f == IntPtr.Zero || _browser == null) return false;
                IntPtr root = _browser.Handle;
                IntPtr rw = GetRenderWidgetHandle();
                return f == rw || f == root || IsChild(root, f);
            }
            catch { return false; }
        }

        CefSharp.DevTools.DevToolsClient _inputDt;
        readonly object _inputLock = new object();

        CefSharp.DevTools.Input.InputClient InputClient
        {
            get
            {
                var dt = _inputDt ?? (_browser == null ? null : _browser.GetDevToolsClient());
                _inputDt = dt;
                return dt == null ? null : dt.Input;
            }
        }

        /// <summary>拖拽时按住的鼠标键掩码（CDP buttons：1=左 2=右 4=中）</summary>
        public static int MouseMask(string button)
        {
            if (button == "right") return 2;
            if (button == "middle") return 4;
            return 1;
        }

        static CefSharp.DevTools.Input.MouseButton MouseBtn(string button)
        {
            if (button == "none") return CefSharp.DevTools.Input.MouseButton.None;
            if (button == "right") return CefSharp.DevTools.Input.MouseButton.Right;
            if (button == "middle") return CefSharp.DevTools.Input.MouseButton.Middle;
            return CefSharp.DevTools.Input.MouseButton.Left;
        }

        Point ToCss(Point client)
        {
            double s = GetPageScale();
            if (s <= 0) s = 1.0;
            return new Point((int)Math.Round(client.X / s), (int)Math.Round(client.Y / s));
        }

        /// <summary>CDP 鼠标事件（画面坐标）。必须从后台线程调；失败返回 false，由调用方决定是否回退。</summary>
        public bool PlaybackMouse(string type, Point clientPt, string button, int clickCount, int buttonsMask,
                                  long deltaX, long deltaY, int timeoutMs)
        {
            try
            {
                var input = InputClient;
                if (input == null) return false;
                Point p = ToCss(clientPt);
                lock (_inputLock)
                {
                    var task = input.DispatchMouseEventAsync(type, p.X, p.Y, null, null,
                        type == "mouseMoved" ? (CefSharp.DevTools.Input.MouseButton?)null : MouseBtn(button),
                        buttonsMask, clickCount, deltaX, deltaY, null);
                    return task.Wait(timeoutMs);
                }
            }
            catch { return false; }
        }

        /// <summary>CDP 键盘事件（画面坐标无关）。失败返回 false。</summary>
        public bool PlaybackKey(int vk, bool down, int mods, int timeoutMs)
        {
            int m = 0;
            if ((mods & 4) != 0) m |= 1;      // CDP: Alt=1
            if ((mods & 1) != 0) m |= 2;      // Ctrl=2
            if ((mods & 2) != 0) m |= 8;      // Shift=8
            try
            {
                var input = InputClient;
                if (input == null) return false;
                lock (_inputLock)
                {
                    var task = input.DispatchKeyEventAsync(
                        down ? "rawKeyDown" : "keyUp", m, null, null, null, null, null, null,
                        vk, vk, false, false, false, 0, null);
                    return task.Wait(timeoutMs);
                }
            }
            catch { return false; }
        }

        /// <summary>CDP 失败时的兜底：PostMessage 到渲染窗口（客户区坐标）</summary>
        public void PlaybackMouseFallback(string type, Point clientPt, string button, int buttonsMask)
        {
            try
            {
                IntPtr h = GetRenderWidgetHandle();
                if (h == IntPtr.Zero) return;
                IntPtr lp = (IntPtr)(((clientPt.Y & 0xFFFF) << 16) | (clientPt.X & 0xFFFF));
                uint down = button == "right" ? 0x0204u : button == "middle" ? 0x0207u : 0x0201u;
                uint up = button == "right" ? 0x0205u : button == "middle" ? 0x0208u : 0x0202u;
                if (type == "mouseMoved") PostMessage(h, 0x0200, (IntPtr)buttonsMask, lp);
                else if (type == "mousePressed") PostMessage(h, down, (IntPtr)buttonsMask, lp);
                else if (type == "mouseReleased") PostMessage(h, up, IntPtr.Zero, lp);
            }
            catch { }
        }

        public void PlaybackKeyFallback(int vk, bool down, int mods)
        {
            try
            {
                IntPtr h = GetRenderWidgetHandle();
                if (h == IntPtr.Zero) return;
                int up, dn;
                KeyLParam((uint)vk, out up, out dn);
                PostMessage(h, down ? WM_KEYDOWN : WM_KEYUP, (IntPtr)vk, down ? (IntPtr)dn : (IntPtr)up);
            }
            catch { }
        }

        /// <summary>
        /// 把键盘焦点还给页面里的 Flash（识别小地图前调用）。
        /// 点计算器上的按钮会把 WinForms 焦点抢走，游戏失焦后动画/渲染可能暂停，导致截到旧画面。
        /// </summary>
        public void FocusGame()
        {
            try
            {
                // 已经持有焦点时不要再 Focus()：会把焦点从渲染子窗口弹回控件再弹回去，
                // 每次弹动都可能触发 Chromium 关 IME（屏距每 3 秒调一次，表现像"输入法被反复重置"）
                if (_browser != null && !_browser.ContainsFocus) _browser.Focus();
                var ib = _browser == null ? null : _browser.GetBrowser();
                var host = ib == null ? null : ib.GetHost();
                if (host != null) host.SetFocus(true);
                NoDeactivate.Hook(Handle);   // 顺带补挂（新开的子窗口可能还没挂上）
            }
            catch { }
        }

        /// <summary>
        /// 自动切屏把窗口拉到前台后调用：把该标签渲染窗口的输入法切到英文/字母数字模式，
        /// 避免没有输入框时打字母直接触发中文输入法。
        /// 之后由 WM_IME_SETCONTEXT 自动在有/无输入框时还原/切回（见 NoDeactivate + ImeSwitch）。
        /// </summary>
        public void DisableImeForGame()
        {
            try
            {
                if (_browser == null || !_browser.IsHandleCreated) return;
                IntPtr hwnd = _lastRenderHwnd;
                if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) hwnd = FindRenderWidget(_browser.Handle);
                if (hwnd == IntPtr.Zero) return;
                bool ok = ImeSwitch.Disable(hwnd);
                File.AppendAllText(Paths.Data("turn_switch.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + _tag + " IME alnum=" + ok + Environment.NewLine);
            }
            catch { }
        }

        public void SetActive(bool active)
        {
            _active = active;
            // 房间自动准备/开始 开启时，后台标签也要继续渲染（否则截不到图）：
            // 不再 Hide 掉，而是保持可见并被前台标签盖住。
            bool keep = KeepRendering;
            try
            {
                if (_browser != null)
                {
                    _browser.Visible = active || keep;
                    var ib = _browser.GetBrowser();
                    if (ib != null)
                    {
                        var host = ib.GetHost();
                        if (host != null)
                        {
                            host.WasHidden(!(active || keep));
                            if (active) host.SetFocus(true);
                        }
                    }
                }
            }
            catch { }
            if (active) { Show(); BringToFront(); }
            else if (keep) { Show(); SendToBack(); }
            else Hide();
        }

        public void CloseBrowser()
        {
            try
            {
                var ib = _browser.GetBrowser();
                if (ib != null) ib.CloseBrowser(true);
            }
            catch { }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            try
            {
                if (_browser != null) _browser.Dispose();
                if (_requestContext != null) _requestContext.Dispose();
            }
            catch { }
            base.OnHandleDestroyed(e);
        }
    }
}
