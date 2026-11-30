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

    // 抓包探针：记录游戏域所有请求（为识别「战斗回合开始」信号采集数据）
    // CefSharp 87：资源级钩子在 IResourceRequestHandler（RequestHandler.OnBeforeResourceLoad 已移除）
    public class ProbeRequestHandler : CefSharp.Handler.RequestHandler
    {
        readonly string _tag;
        static readonly object _lock = new object();

        public ProbeRequestHandler(string tag) { _tag = tag; }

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
    public class SuppressPopupHandler : ILifeSpanHandler
    {
        public bool OnBeforePopup(IWebBrowser browserControl, IBrowser browser, IFrame frame, string targetUrl,
            string targetFrameName, WindowOpenDisposition targetDisposition, bool userGesture,
            IPopupFeatures popupFeatures, IWindowInfo windowInfo, IBrowserSettings browserSettings,
            ref bool noJavascriptAccess, out IWebBrowser newBrowser)
        {
            newBrowser = null;
            if (!Settings.Current.BlockPopups) return false; // 设置关闭：允许默认弹窗行为
            try
            {
                File.AppendAllText(Paths.Data("popup_blocked.log"),
                    DateTime.Now.ToString("HH:mm:ss") + " " + targetUrl + Environment.NewLine);
            }
            catch { }
            return true; // 取消弹窗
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
        public bool IsFullscreen { get { return _fullscreen; } }

        ChromiumWebBrowser _browser;
        IRequestContext _requestContext;
        string _tag = "tab";
        bool _active = true;
        Panel _splash;                    // 盖住浏览器启动瞬间的白屏（裸 URL 文本页）
        bool _splashHidden;
        bool _turnLatched;      // 本轮"轮到你出手"动画已触发过；标题复位（出现非回合内容）后重新武装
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

        /// <summary>自动托管（按 P 过回合）：轮到该账号出手时不切屏，改为向本标签发送 P 键</summary>
        public bool AutoPass;


        /// <summary>标签标识（账号名，用于日志）</summary>
        public string AccountTag { get { return _tag; } }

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

        const uint WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101;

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
            // KeepActiveBrowser：吞掉去激活消息，避免 Flash 因失焦变暗/暂停
            _browser = new KeepActiveBrowser(url, _requestContext) { Dock = DockStyle.Fill };
            _browser.LifeSpanHandler = new SuppressPopupHandler();
            _browser.RequestHandler = new ProbeRequestHandler(_tag);
            _browser.JsDialogHandler = new AutoConfirmJsDialogHandler();
            // 页面标题监控（浏览器标签上显示的那个 document.title）：记录变化，用来核对
            // "轮到我出手" 时标题是否会变。每个标签单独一个文件：Data/title_<tag>.log
            _browser.TitleChanged += delegate (object s2, TitleChangedEventArgs e)
            {
                try
                {
                    string dir = Paths.DataDir;
                    Directory.CreateDirectory(dir);
                    string title = e.Title ?? "";
                    File.AppendAllText(Path.Combine(dir, "title_" + _tag + ".log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " | " + title + " | " + (_browser.Address ?? "") + Environment.NewLine);

                    // 回合判定：游戏会把 document.title 改成「轮到你出手了」，随后逐字滚动。
                    // 动画任意一帧都算命中（后台标签同样收得到，且不依赖截图）。
                    string t = title.Trim();
                    bool turnTitle = t.IndexOf("轮到你", StringComparison.Ordinal) >= 0
                                  || t.IndexOf("出手了", StringComparison.Ordinal) >= 0
                                  || t.IndexOf("手了", StringComparison.Ordinal) >= 0
                                  || t == "了";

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

                    // 全局「自动切标签」关了也要给自动过回合留信号：该账号开着 AutoPass 时同样触发
                    if ((!Settings.Current.AutoSwitchOnTurn && !AutoPass) || _turnLatched) return;
                    _turnLatched = true;          // 置位：一次出手只切一次，直到标题复位
                    LastTurnSignalAt = DateTime.Now;
                    File.AppendAllText(Path.Combine(dir, "turn_title.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " " + _tag + " " + t + Environment.NewLine);
                    if (TurnDetected != null) TurnDetected(this, EventArgs.Empty);
                }
                catch { }
            };
            // Flash 自动运行（详见 docs/protocol.md）
            _browser.FrameLoadEnd += delegate (object fs, FrameLoadEndEventArgs e)
            {
                try
                {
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
                        HideSplash();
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
            _splash = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(16, 18, 24) };
            Controls.Add(_splash);
            _splash.BringToFront();

            // 兜底：8 秒内没等到 Default.aspx 也把遮罩揭开，避免一直黑着
            var splashTimer = new Timer { Interval = 8000 };
            splashTimer.Tick += delegate { splashTimer.Stop(); HideSplash(); };
            splashTimer.Start();

            // Flash 占位符激活：CEF 内部鼠标事件（可信手势）—— 18 秒后程序化左键点击页面中心
            var activationTimer = new Timer { Interval = 18000 };
            int actStep = 0;
            activationTimer.Tick += delegate
            {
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

        CefSharp.DevTools.DevToolsClient _dt;

        /// <summary>
        /// 供屏距识别用：截当前标签画面（PNG）。**必须在后台线程调用**，
        /// DevTools 的响应要靠 UI 线程消息循环派发，在 UI 线程同步等待会死锁。
        /// </summary>
        public byte[] CapturePngForAnalysis()
        {
            try
            {
                var dt = _dt ?? _browser.GetDevToolsClient();
                if (dt == null) return null;
                _dt = dt;
                var task = dt.Page.CaptureScreenshotAsync("png", null, null, true);
                if (!task.Wait(8000)) return null;
                var resp = task.Result;
                return resp == null ? null : resp.Data;
            }
            catch { return null; }
        }

        /// <summary>页面缩放（不拉伸 Flash）：1.0 = 100%，0.9 = 90%。用于「完整窗口」完整显示 1600×900 背景图</summary>
        public void SetZoom(double scale)
        {
            try
            {
                if (scale <= 0) scale = 1.0;
                var ib = _browser == null ? null : _browser.GetBrowser();
                var host = ib == null ? null : ib.GetHost();
                if (host == null) return;
                host.SetZoomLevel(Math.Log(scale) / Math.Log(1.2)); // Chromium 每级缩放 1.2 倍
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
                if (_browser != null) _browser.Focus();
                var ib = _browser == null ? null : _browser.GetBrowser();
                var host = ib == null ? null : ib.GetHost();
                if (host != null) host.SetFocus(true);
            }
            catch { }
        }

        public void SetActive(bool active)
        {
            _active = active;
            try
            {
                if (_browser != null)
                {
                    _browser.Visible = active;
                    var ib = _browser.GetBrowser();
                    if (ib != null)
                    {
                        var host = ib.GetHost();
                        if (host != null)
                        {
                            host.WasHidden(!active);
                            if (active) host.SetFocus(true);
                        }
                    }
                }
            }
            catch { }
            if (active) { Show(); BringToFront(); }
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
