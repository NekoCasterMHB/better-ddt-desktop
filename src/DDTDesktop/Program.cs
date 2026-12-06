// Better DDT Desktop 主程序：标签页多开（🏠 工作台首页 + 每账号一个游戏标签）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Net.NetworkInformation;
using Microsoft.Win32;
using CefSharp;
using CefSharp.WinForms;

namespace DDTDesktop
{
    public class LoginSuccessArgs : EventArgs
    {
        public string User;
        public string GameUrl;
        public string Note;      // 账号备注：有备注时标签页用备注当标题
        public string Platform;  // 渠道：用于按账号定位缓存目录
    }

    public class GameTab
    {
        public string User;
        public string Note;   // 备注（有备注时标签名用备注）
        public string Platform; // 渠道：账号唯一键 = Platform + User
        public GamePanel Panel;
        // 房间自动准备/开始的去抖状态
        public RoomAuto.State RoomLastState;
        public RoomAuto.State RoomSeenState = RoomAuto.State.None;   // 连续两轮同一状态才点
        public int RoomSeenCount;
        public DateTime RoomLastClick = DateTime.MinValue;
        public DateTime RoomLastNoneLog = DateTime.MinValue;
        public bool BuryLeft = true;      // 自埋方向交替：true=下一次按左

        // ---- 掉线自动重连状态 ----
        public string StatusBadge;        // 标签角标："重连中" / "重连失败" / "需手动登录"
        public bool ReconnectBusy;
        public int ReconnectAttempt;
        public bool ReconnectGaveUp;
        public bool WatchArmed;           // 已经见过游戏 socket，之后连不上了才判定掉线
        public int WatchMisses;           // 连续几次 5s 检查没有游戏连接
        public DateTime NextAttemptUtc = DateTime.MinValue;
        public DateTime ReconnectWindowUtc = DateTime.MinValue;
        public DateTime LastWatchLogUtc = DateTime.MinValue;
        public DateTime CreatedUtc = DateTime.UtcNow;
    }

    public class MainForm : Form
    {
        // ---- 全局热键 ----
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);

        /// <summary>空格是否被按住（游戏里长按蓄力；这时不扫房间）</summary>
        static bool SpaceHeld
        {
            get { try { return (GetAsyncKeyState(0x20) & 0x8000) != 0; } catch { return false; } }
        }
        const int WM_HOTKEY = 0x0312;
        const uint MOD_NOREPEAT = 0x4000;
        const int HotBoss = 0x9001;
        const int HotPrev = 0x9002;
        const int HotShot = 0x9006;   // 截图
        const int HotNext = 0x9003;

        bool _bossMuted;
        bool _minimizedMute;   // 窗口最小化时全局静音（设置可开）

        readonly TabBar _tabBar;
        readonly LoginPanel _workspace;
        readonly Panel _content;
        readonly List<GameTab> _tabs = new List<GameTab>();
        readonly HashSet<string> _roomAutoApplied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool _fullscreen;
        Rectangle _restoreBounds;
        Timer _speedTimer;
        Timer _roomTimer;
        Timer _reconnectTimer;                     // 掉线看门狗：2s 一拍，socket 检查 5s 一次
        DateTime _nextWatchUtc = DateTime.MinValue;
        DateTime _lastWakeReconnectUtc = DateTime.MinValue;
        MemoPanel _memo;
        CalcPanel _calc;
        AutoPassPanel _pass;
        PowerAssistPanel _powerPanel;
        RecordingPanel _rec;
        BossShopPanel _boss;
        VoiceController _voice;
        VoiceOverlay _voiceOverlay;
        RightTabs _rightTabs;
        Panel _right;
        // 工具"打开"状态与当前显示的工具是两回事：多个工具同开时用选项卡切换显示
        // 右侧工具全部由注册表管理，新增工具只需要往 _rightTools 里加一条
        sealed class RightTool
        {
            public int Id;
            public string Title;
            public Control Panel;
        }
        readonly List<RightTool> _rightTools = new List<RightTool>();
        readonly HashSet<int> _openTools = new HashSet<int>();
        const int ToolPass = 0, ToolCalc = 1, ToolMemo = 2, ToolPower = 3, ToolRec = 4, ToolBoss = 5;
        int _rightSel = -1;           // 0=托管 1=屏距 2=备忘录 3=力度帮打 4=操作录制（-1 无）
        static readonly int RightWidth = Dpi.S(280);   // 右侧工具列宽度：窗口向右扩展这么多，游戏区宽度不变
        static readonly int RightTabsH = Dpi.S(32);    // 右侧选项卡条高度（只有一个工具时不显示）
        readonly List<int> _rightIds = new List<int>();   // 选项卡 index → 工具 id

        public MainForm()
        {
            Text = AppInfo.DisplayName;
            // 任务栏 / Alt+Tab 用 exe 内嵌图标（原版登陆器图标，由 -win32icon 打进 exe）
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            AutoScaleMode = AutoScaleMode.None; // DPI 感知 + 手动布局
            ClientSize = new Size(1000, 640); // 最小窗口：游戏页 1000×600 + 40 标签栏
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Theme.Bg;
            KeyPreview = true;
            DoubleBuffered = true;

            _tabBar = new TabBar { Dock = DockStyle.Top };
            _tabBar.SizeToggleRequested += delegate (object s, EventArgs a) { SetWindowMode(!_fullscreen); };
            _tabBar.SettingsRequested += delegate (object s, EventArgs a) { OpenSettings(); };
            _tabBar.MemoRequested += delegate { OpenTool(ToolMemo); };
            _tabBar.CalcRequested += delegate
            {
                if (!Settings.Current.CalcEnabled) return;   // 未启用时入口隐藏，双保险
                OpenTool(ToolCalc);
            };
            _tabBar.PassRequested += delegate { OpenTool(ToolPass); };
            _tabBar.PowerRequested += delegate { OpenTool(ToolPower); };
            _tabBar.RecordRequested += delegate { OpenTool(ToolRec); };
            _tabBar.AssistRequested += delegate { OpenTool(ToolPass); };
            _tabBar.BossRequested += delegate { OpenTool(ToolBoss); };
            _tabBar.MinimizeRequested += delegate (object s, EventArgs a) { WindowState = FormWindowState.Minimized; };
            _tabBar.CloseRequested += delegate (object s, EventArgs a) { Close(); };
            _workspace = new LoginPanel { Dock = DockStyle.Fill };
            _content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };

            _workspace.LoginSuccess += delegate (object s, LoginSuccessArgs a)
            {
                OpenGameTab(a.User, a.GameUrl, a.Note, a.Platform);
            };
            _workspace.ClearCacheRequested += delegate (Account a) { ClearAccountCache(a); };
            _workspace.OnlineProvider = delegate
            {
                var list = new List<string>();
                foreach (var t in _tabs) list.Add(t.Platform + "|" + t.User);
                return list;
            };
            // 双击已在线账号：切到该账号对应的标签（按 Platform + User 匹配，同名不同渠道不串）
            _workspace.SwitchToAccountRequested += delegate (Account a)
            {
                for (int i = 0; i < _tabs.Count; i++)
                {
                    if (_tabs[i].User == a.User && _tabs[i].Platform == a.Platform)
                    {
                        _tabBar.Selected = i;   // 触发 TabSelected → SwitchTo
                        try
                        {
                            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                            Activate(); SetForegroundWindow(Handle);
                        }
                        catch { }
                        return;
                    }
                }
            };
            _tabBar.TabSelected += delegate (object s, int idx) { SwitchTo(idx); };
            _tabBar.TabCloseRequested += delegate (object s, int idx)
            {
                if (idx < 0 || idx >= _tabs.Count) return;
                // 已经停在登录页（ddts.wan.com/index/guide）的标签没有在线连接，不必二次确认
                bool atLogin = _tabs[idx].Panel != null && _tabs[idx].Panel.IsAtLoginPage;
                if (Settings.Current.ConfirmCloseTab && !atLogin
                    && !ConfirmDialog.Ask(this, "关闭标签", "关闭后将断开该账号的游戏连接，确定关闭吗？"))
                    return;
                CloseGameTab(idx);
            };
            _tabBar.TabReloadRequested += delegate (object s, int idx)
            {
                if (idx < 0 || idx >= _tabs.Count) return;
                // 登录页上点刷新：关掉这个标签并用同一账号重新登录（旧 URL 的 key 已失效）
                if (_tabs[idx].Panel != null && _tabs[idx].Panel.IsAtLoginPage)
                {
                    RestartAccountTab(idx);
                    return;
                }
                // 自定义二次确认（替代游戏页原生 onbeforeunload 弹窗）
                if (!Settings.Current.ConfirmReload
                    || ConfirmDialog.Ask(this, "刷新游戏", "刷新会重新加载游戏页面并重新连接，确定要刷新吗？"))
                    _tabs[idx].Panel.Reload();
            };
            _tabBar.TabMuteToggleRequested += delegate (object s, int idx)
            {
                if (idx < 0 || idx >= _tabs.Count) return;
                _tabs[idx].Panel.ToggleManualMute();
                UpdateMuteState();
            };
            // 拖动标签换位：显示层已自行调整，这里只同步 _tabs 顺序（面板/静音按新索引对应）
            _tabBar.TabMoveRequested += delegate (object s, int[] mv)
            {
                int from = mv[0], to = mv[1];
                if (from < 0 || to < 0 || from >= _tabs.Count || to >= _tabs.Count || from == to) return;
                var moved = _tabs[from];
                _tabs.RemoveAt(from);
                _tabs.Insert(to, moved);
                UpdateMuteState();
                if (IsToolOpen(ToolPass)) _pass.RefreshTabs();
            };

            _content.Controls.Add(_workspace);

            _memo = new MemoPanel();
            _memo.CloseRequested += delegate { SetToolOpen(ToolMemo, false); };

            _calc = new CalcPanel();
            _calc.GetActivePanel = delegate { return ActiveGamePanel; };
            _calc.CloseRequested += delegate { SetToolOpen(ToolCalc, false); };

            _pass = new AutoPassPanel();
            _pass.RoomAutoToggled += delegate { RefreshRoomKeep(); };
            _pass.AutoOpenOn = Settings.Current.AssistAutoOpen;
            _pass.AutoOpenChanged += delegate
            {
                Settings.Current.AssistAutoOpen = _pass.AutoOpenOn;
                Settings.Current.Save();
            };
            _pass.Provider = delegate
            {
                var list = new List<PassEntry>();
                var accounts = AccountStore.Load();
                foreach (var t in _tabs)
                {
                    bool hasNote = !string.IsNullOrWhiteSpace(t.Note);
                    Account acc = null;
                    foreach (var a in accounts)
                    {
                        if (a.Platform == t.Platform && a.User == t.User) { acc = a; break; }
                    }
                    list.Add(new PassEntry
                    {
                        Panel = t.Panel,
                        Title = hasNote ? t.Note : t.User,
                        Sub = hasNote ? t.User : "",
                        Account = acc,
                    });
                }
                return list;
            };
            _pass.CloseRequested += delegate { SetToolOpen(ToolPass, false); };

            _powerPanel = new PowerAssistPanel();
            _powerPanel.GetActivePanel = delegate { return ActiveGamePanel; };
            _powerPanel.CloseRequested += delegate { SetToolOpen(ToolPower, false); };

            _rec = new RecordingPanel();
            _rec.GetActivePanel = delegate { return ActiveGamePanel; };
            _rec.GetFullscreen = delegate { return _fullscreen; };
            _rec.SetFullscreen = delegate (bool full)
            {
                try { BeginInvoke((Action)delegate { SetWindowMode(full); }); } catch { }
            };
            _rec.CloseRequested += delegate { SetToolOpen(ToolRec, false); };

            _boss = new BossShopPanel();
            _boss.CloseRequested += delegate { SetToolOpen(ToolBoss, false); };

            _right = new Panel { Dock = DockStyle.Right, Width = RightWidth, BackColor = Theme.Panel, Visible = false };
            _rightTabs = new RightTabs { Visible = false };
            _rightTabs.CloseRequested += delegate (int i)
            {
                if (i < 0 || i >= _rightIds.Count) return;
                CloseTool(_rightIds[i]);
            };
            _rightTabs.SelectedChanged += delegate (int i)
            {
                _rightSel = (i >= 0 && i < _rightIds.Count) ? _rightIds[i] : -1;
                ApplyRightLayout();
                if (_rightSel == ToolPass && IsToolOpen(ToolPass)) _pass.RefreshTabs();
            };
            _right.Controls.Add(_rightTabs);
            _right.Controls.Add(_memo);
            _right.Controls.Add(_calc);
            _right.Controls.Add(_pass);
            _right.Controls.Add(_powerPanel);
            _right.Controls.Add(_rec);
            _right.Controls.Add(_boss);
            _right.SizeChanged += delegate { ApplyRightLayout(); };

            // 停靠顺序：Fill 最先加（最后布局），Right 次之，Top 最后加
            Controls.Add(_content);
            Controls.Add(_right);
            Controls.Add(_tabBar);
            _right.Visible = false;  // 加入 Controls 后会被改回可见，这里再压一次（否则启动就多一条空栏、窗口还宽 280）
            _memo.Visible = false;   // 显式再关一次，避免被布局流程改回可见
            _calc.Visible = false;
            _powerPanel.Visible = false;
            _rec.Visible = false;
            _boss.Visible = false;
            _pass.Visible = false;

            // 加速：每 2 秒检查一次有没有新开的 Flash 插件进程需要注入
            _speedTimer = new Timer { Interval = 3000 };
            _speedTimer.Tick += delegate { SpeedEngine.MaintainAsync(); };
            _speedTimer.Start();

            InitReconnect();

            // 房间自动准备/开始：每 3 秒看一次右下角按钮（开始=橙 / 准备=绿）
            _roomTimer = new Timer { Interval = 1000 };
            _roomTimer.Tick += delegate { RoomAutoTick(); };
            _roomTimer.Enabled = false;   // 改成账号级开关：有账号打开时才启用

            // 语音输入：按住快捷键录音，松开识别后粘贴进当前游戏输入框
            _voice = new VoiceController();
            _voice.GetActivePanel = delegate { return ActiveGamePanel; };
            _voice.CanHandle = delegate
            {
                var gp = ActiveGamePanel;
                return gp != null && gp.HasInputFocus() && Form.ActiveForm == this;
            };
            _voice.OnText = delegate (string text)
            {
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke((Action)delegate
                        {
                            HideVoiceMask();
                            var gp = ActiveGamePanel;
                            VoiceDiag.Log("paste dispatch len=" + (text == null ? 0 : text.Length) + " gp=" + (gp != null));
                            if (gp != null && !string.IsNullOrEmpty(text)) gp.PasteText(text);
                        });
                }
                catch { }
            };
            _voice.Started = delegate
            {
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke((Action)ShowVoiceMask);
                }
                catch { }
            };
            _voice.Stopped = delegate
            {
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke((Action)delegate
                        {
                            if (_voiceOverlay != null) _voiceOverlay.SetRecognizing();
                        });
                }
                catch { }
            };
            _voice.Start();

            // 回合（自动切标签）由页面标题信号驱动：见 GamePanel 的 TitleChanged 处理。
        }

        // ---------------- 语音遮罩 ----------------

        void ShowVoiceMask()
        {
            try
            {
                var gp = ActiveGamePanel;
                if (gp == null) return;
                if (_voiceOverlay == null || _voiceOverlay.IsDisposed) _voiceOverlay = new VoiceOverlay();
                _voiceOverlay.ShowFor(gp.RectangleToScreen(gp.ClientRectangle),
                    delegate { return _voice == null ? 0f : _voice.Level; });
            }
            catch { }
        }

        void HideVoiceMask()
        {
            try { if (_voiceOverlay != null) _voiceOverlay.HideOverlay(); } catch { }
        }

        // ---------------- 右侧工具栏（注册表） ----------------

        void EnsureRightTools()
        {
            if (_rightTools.Count > 0) return;
            _rightTools.Add(new RightTool { Id = ToolPass, Title = "托管", Panel = _pass });
            _rightTools.Add(new RightTool { Id = ToolCalc, Title = "屏距", Panel = _calc });
            _rightTools.Add(new RightTool { Id = ToolMemo, Title = "备忘录", Panel = _memo });
            _rightTools.Add(new RightTool { Id = ToolPower, Title = "力度", Panel = _powerPanel });
            _rightTools.Add(new RightTool { Id = ToolRec, Title = "录制", Panel = _rec });
            _rightTools.Add(new RightTool { Id = ToolBoss, Title = "Boss", Panel = _boss });
        }

        /// <summary>工具箱点某个工具：打开并切过去（已打开也切过去，不关闭）</summary>
        void OpenTool(int id)
        {
            if (id == ToolCalc && !Settings.Current.CalcEnabled) return;
            EnsureRightTools();
            bool wasPass = _openTools.Contains(ToolPass);
            _openTools.Add(id);
            _rightSel = id;
            SyncRightPanel(wasPass);
        }

        /// <summary>打开/关闭某个工具（关闭后若还有别的工具，自动切到第一个）</summary>
        void SetToolOpen(int id, bool on)
        {
            EnsureRightTools();
            bool wasPass = _openTools.Contains(ToolPass);
            if (on)
            {
                if (_openTools.Add(id)) _rightSel = id;
            }
            else
            {
                _openTools.Remove(id);
                if (_rightSel == id) _rightSel = -1;
            }
            SyncRightPanel(wasPass);
        }

        void CloseTool(int id) { SetToolOpen(id, false); }

        bool IsToolOpen(int id) { return _openTools.Contains(id); }

        int FirstOpenTool()
        {
            EnsureRightTools();
            for (int i = 0; i < _rightTools.Count; i++)
                if (_openTools.Contains(_rightTools[i].Id)) return _rightTools[i].Id;
            return -1;
        }

        /// <summary>按打开集合重新布局右侧栏、按需加宽/收回窗口</summary>
        void SyncRightPanel(bool passWasOpen)
        {
            if (_right == null) return;
            EnsureRightTools();
            bool wasVisible = _right.Visible;
            bool any = _openTools.Count > 0;
            if (!any) _rightSel = -1;
            else if (!IsToolOpen(_rightSel)) _rightSel = FirstOpenTool();

            ApplyRightLayout();

            if (any)
            {
                _right.Visible = true;
                if (!wasVisible)
                {
                    ClientSize = new Size(ClientSize.Width + RightWidth, ClientSize.Height);
                    KeepInsideWorkingArea();
                }
            }
            else
            {
                if (wasVisible) ClientSize = new Size(Math.Max(200, ClientSize.Width - RightWidth), ClientSize.Height);
                _right.Visible = false;
            }
            PerformLayout();
            if (IsToolOpen(ToolPass)) _pass.RefreshTabs();
            if (IsToolOpen(ToolPass) != passWasOpen) RefreshRoomKeep();
        }

        /// <summary>按"已打开的工具"布置选项卡条与当前工具</summary>
        void ApplyRightLayout()
        {
            if (_right == null || _rightTabs == null) return;
            EnsureRightTools();

            // 先把所有工具藏起来，再显示当前选中的那个（避免上次关闭的面板又被 z-order 顶出来）
            for (int i = 0; i < _rightTools.Count; i++) _rightTools[i].Panel.Visible = false;

            var opened = new List<RightTool>();
            for (int i = 0; i < _rightTools.Count; i++)
                if (_openTools.Contains(_rightTools[i].Id)) opened.Add(_rightTools[i]);

            int n = opened.Count;
            if (n == 0) { _rightTabs.Visible = false; _rightIds.Clear(); return; }

            int sel = opened.FindIndex(delegate (RightTool t) { return t.Id == _rightSel; });
            if (sel < 0) { sel = 0; _rightSel = opened[0].Id; }

            _rightIds.Clear();
            var names = new List<string>();
            for (int i = 0; i < n; i++) { _rightIds.Add(opened[i].Id); names.Add(opened[i].Title); }

            int w = _right.ClientSize.Width;
            int h = _right.ClientSize.Height;

            _rightTabs.Visible = true;
            _rightTabs.Dock = DockStyle.None;
            _rightTabs.Bounds = new Rectangle(0, 0, w, RightTabsH);
            _rightTabs.SetItems(names, sel);

            int top = RightTabsH;
            for (int i = 0; i < n; i++)
            {
                var ctl = opened[i].Panel;
                ctl.Dock = DockStyle.None;
                ctl.Visible = (i == sel);
                ctl.Bounds = new Rectangle(0, top, w, Math.Max(80, h - top));
            }
        }

        /// <summary>全局加速：写入共享内存并注入到各 Flash 插件进程（内置 speedhook32.dll，无外部依赖）</summary>
        /// <summary>保存了「房间自动准备/开始」的账号名集合（重启后自动恢复）</summary>
        static HashSet<string> RoomAutoUsers()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string f = Paths.Data("room_auto_accounts.txt");
                if (File.Exists(f))
                    foreach (var line in File.ReadAllLines(f))
                        if (!string.IsNullOrWhiteSpace(line)) set.Add(line.Trim());
            }
            catch { }
            return set;
        }

        void SaveRoomAutoUsers()
        {
            try
            {
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in _tabs) if (t.Panel != null && t.Panel.RoomReadyAuto) set.Add(t.User);
                File.WriteAllLines(Paths.Data("room_auto_accounts.txt"), new List<string>(set));
            }
            catch { }
        }

        /// <summary>有账号开了房间托管 → 所有标签都要保持渲染（否则后台截不到图）</summary>
        void RefreshRoomKeep()
        {
            bool any = false;
            if (IsToolOpen(ToolPass))
                foreach (var t in _tabs) if (t.Panel != null && t.Panel.RoomReadyAuto) { any = true; break; }
            GamePanel.KeepRendering = any;
            SaveRoomAutoUsers();
            try
            {
                int on = 0;
                foreach (var t in _tabs) if (t.Panel != null && t.Panel.RoomReadyAuto) on++;
                File.AppendAllText(DataFile("room_auto.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " 开关变更：房间托管账号数=" + on +
                    " 渲染保持=" + any + Environment.NewLine);
            }
            catch { }
            var act = ActiveGamePanel;
            foreach (var t in _tabs) if (t.Panel != null) t.Panel.SetActive(t.Panel == act);
            if (_roomTimer != null)
            {
                _roomTimer.Enabled = any;
                if (any)
                {
                    // 刚开启时别等下一拍：清掉旧冷却并立刻扫一轮（之前最多要等 12s 冷却 + 一个扫描周期）
                    foreach (var t in _tabs)
                        if (t.Panel != null && t.Panel.RoomReadyAuto)
                        {
                            t.RoomLastState = RoomAuto.State.None;
                            t.RoomLastClick = DateTime.MinValue;
                        }
                    RoomAutoTick();
                    try
                    {
                        File.AppendAllText(DataFile("room_auto.log"),
                            DateTime.Now.ToString("HH:mm:ss.fff") + " 开启后立即扫描" + Environment.NewLine);
                    }
                    catch { }
                }
            }
        }

        /// <summary>房间自动准备/开始：逐个标签探测，命中就点一下（带冷却，防重复点击变成取消）</summary>
        volatile bool _roomBusy;

        void RoomAutoTick()
        {
            // 蓄力/瞄准时不要截图：DevTools/PrintWindow 会占渲染线程，长按空格会明显卡顿
            if (_bossMuted || _roomBusy || SpaceHeld) return;
            GameTab[] snap;
            try
            {
                var list = new List<GameTab>();
                foreach (var t in _tabs) if (t.Panel != null && t.Panel.RoomReadyAuto) list.Add(t);
                snap = list.ToArray();
            }
            catch { return; }
            if (snap.Length == 0) return;
            _roomBusy = true;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { RoomAutoScan(snap); }
                catch { }
                finally { _roomBusy = false; }
            });
        }

        /// <summary>在后台线程跑：截图 + 判状态 + 发点击（都不碰 UI）</summary>
        void RoomAutoScan(GameTab[] snap)
        {
            var now = DateTime.Now;
            foreach (var t in snap)
            {
                var gp = t.Panel;
                if (gp == null) continue;
                Point click; string diag;
                var st = gp.ProbeRoom(out click, out diag);
                if ((now - t.RoomLastNoneLog).TotalMilliseconds > 3000)
                {
                    t.RoomLastNoneLog = now;
                    try
                    {
                        File.AppendAllText(DataFile("room_auto.log"),
                            now.ToString("HH:mm:ss.fff") + " " + t.User + " " + diag + Environment.NewLine);
                    }
                    catch { }
                }
                if (st == RoomAuto.State.None)
                {
                    t.RoomLastClick = DateTime.MinValue;
                    t.RoomSeenState = RoomAuto.State.None;
                    t.RoomSeenCount = 0;
                    continue;
                }

                // 连续两轮扫到同一状态才点：单帧误判（战斗特效/动画瞬间蒙对）不会触发点击
                if (st != t.RoomSeenState) { t.RoomSeenState = st; t.RoomSeenCount = 1; continue; }
                t.RoomSeenCount++;
                if (t.RoomSeenCount < 2) continue;

                // 同一状态 10 秒内只点一次：点了没反应就等下一轮；点了生效（状态变了）会自然重置。
                // 之前去掉冷却后，误判/点击没生效时会每秒连点，容易把状态切来切去还影响输入。
                if (t.RoomLastState == st && (now - t.RoomLastClick).TotalSeconds < 10) continue;

                string clickHow;
                if (gp.ClickAt(click, out clickHow))
                {
                    t.RoomLastState = st;
                    t.RoomLastClick = now;
                    try
                    {
                        File.AppendAllText(DataFile("room_auto.log"),
                            now.ToString("HH:mm:ss.fff") + " " + t.User + " " + (st == RoomAuto.State.Start ? "开始" : "准备") +
                            " @" + click.X + "," + click.Y + " [" + clickHow + "]" + Environment.NewLine);
                    }
                    catch { }
                }
            }
        }


        /// <summary>启动时按设置里的默认窗口模式应用一次（以前只在打开设置对话框后才生效）</summary>
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                var st = Settings.Current;
                // 变速改为按标签页独立（1.0~5.0），启动时全部为 1.0x
                bool full = st.LastWindowMode == "full" ? true
                          : st.LastWindowMode == "min" ? false
                          : st.DefaultFullscreen;
                SetWindowMode(full);
                if (Settings.Current.AssistAutoOpen) OpenTool(ToolPass);
            }
            catch { }
            CheckUpdateInBackground();
        }

        /// <summary>启动后检查更新：12 小时内查过直接用缓存；有新版本在标题栏亮「新」徽标</summary>
        bool _updChecking;

        /// <summary>检查更新（每次调用都真查，不再用 12 小时缓存）：启动一次 / 开新标签一次 / 关于页按钮一次</summary>
        void CheckUpdateInBackground()
        {
            try
            {
                if (_updChecking) return;
                _updChecking = true;
                UpdateCheck.CheckAsync(delegate (UpdateInfo r)
                {
                    try
                    {
                        if (!IsHandleCreated || IsDisposed) return;
                        BeginInvoke((Action)delegate
                        {
                            _updChecking = false;
                            if (r.HasNew) _tabBar.ShowUpdateBadge(r.Latest, r.Url, r.Notes);
                        });
                    }
                    catch { _updChecking = false; }
                });
            }
            catch { }
        }

        void OpenGameTab(string user, string url, string note, string platform, int insertAt = -1)
        {
            // 每个账号固定一个缓存目录（acc_<hash>），同一账号同时多开时才加 _2/_3
            string cacheName = AccountCache.NextName(platform, user, IsCacheNameInUse);
            string cacheDir = Path.Combine(Paths.CacheDir, cacheName);

            var gp = new GamePanel(this, cacheDir);
            gp.TabClosed += delegate (object s, EventArgs e) { CloseGameTabByPanel(gp); };
            gp.Disconnected += OnGameDisconnected;
            // 页面标题检测到「轮到你出手了」→ 切到**这个面板所在的标签**
            // 注意不能按账号名找：同名账号（同一号开两个标签）会永远命中第一个，导致跳错账号
            gp.TurnDetected += delegate
            {
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke((Action)delegate { SwitchToPanel(gp); });
                }
                catch { }
            };
            gp.LoadGame(url);

            _content.Controls.Add(gp);
            // 房间托管按「标签」绑定：同一个账号开第二个标签时不继承（1:1）
            // 持久化只在本次运行中给该账号的**第一个**标签回填一次
            bool restore = RoomAutoUsers().Contains(user) && !_roomAutoApplied.Contains(user);
            if (restore) _roomAutoApplied.Add(user);
            gp.RoomReadyAuto = restore;
            _tabs.Add(new GameTab { User = user, Note = note, Platform = platform, Panel = gp });
            CheckUpdateInBackground();   // 每开一个新标签检查一次更新（内部有并发保护）
            if (gp.RoomReadyAuto) RefreshRoomKeep();
            _tabBar.AddTab(string.IsNullOrWhiteSpace(note) ? user : note); // 有备注就用备注当标签名
            AppendTabEvent("TABLOGIN " + user + " " + DateTimeOffset.Now.ToUnixTimeMilliseconds());
            _tabs[_tabs.Count - 1].Panel.ManualMuted = Settings.Current.DefaultMute || Settings.Current.MuteNewTabs;
            SwitchTo(_tabs.Count - 1);
            SetWindowMode(_fullscreen); // 尺寸模式全局保持（最小/完整窗口由标题栏图标切换）
            _workspace.ApplySettings(); // 刷新在线标记
            if (IsToolOpen(ToolPass)) _pass.RefreshTabs();

            // 指定插入位置（登录页刷新重开时用来保持原标签位置）
            int newIdx = _tabs.Count - 1;
            if (insertAt >= 0 && insertAt < newIdx)
            {
                var moved = _tabs[newIdx];
                _tabs.RemoveAt(newIdx);
                _tabs.Insert(insertAt, moved);
                _tabBar.MoveTab(newIdx, insertAt);
                SwitchTo(insertAt);
            }
        }

        /// <summary>该缓存目录名是否已被打开中的标签占用（同账号多开才需要 _2/_3）</summary>
        bool IsCacheNameInUse(string name)
        {
            foreach (var t in _tabs)
                if (t.Panel != null && t.Panel.CacheDirName == name) return true;
            return false;
        }

        /// <summary>清空某账号的本地缓存（二次确认；标签开着时先要求关闭）</summary>
        void ClearAccountCache(Account a)
        {
            var dirs = AccountCache.Dirs(a.Platform, a.User);
            if (dirs.Count == 0)
            {
                _workspace.SetStatus("账号 " + a.User + " 还没有本地缓存目录", true);
                return;
            }
            foreach (var t in _tabs)
            {
                if (t.Panel == null) continue;
                foreach (var d in dirs)
                    if (t.Panel.CacheDirName == Path.GetFileName(d))
                    {
                        _workspace.SetStatus("账号 " + a.User + " 的游戏标签还开着，请先关闭该标签再清空缓存", true);
                        return;
                    }
            }

            long mb = AccountCache.Size(dirs) / (1024 * 1024);
            if (!ConfirmDialog.Ask(this, "清空缓存",
                "将删除账号 " + a.User + " 的本地缓存（约 " + mb + " MB）。\n下次进入游戏需要重新下载素材。"))
                return;
            if (!ConfirmDialog.Ask(this, "再次确认",
                "再次确认：清空 " + a.User + " 的缓存后无法恢复，确定继续吗？"))
                return;

            long freed = AccountCache.Delete(dirs);
            _workspace.SetStatus("已清空 " + a.User + " 的缓存，释放约 " + Math.Max(1, freed / (1024 * 1024)) + " MB", false);
        }

        void OpenSettings()
        {
            SettingsDialog.ShowSettings(this);   // 变更已在对话框内即时保存
            try { if (_voice != null) _voice.Reload(); } catch { }
            var s = Settings.Current;
            // 屏距计算被关掉时，已经打开的面板一并收起（窗口宽度随之收回）
            if (!s.CalcEnabled && IsToolOpen(ToolCalc)) SetToolOpen(ToolCalc, false);
            // 窗口尺寸由设置页里切换时即时应用，这里不再强行套用默认值（避免只是打开设置窗口尺寸就变）
            _workspace.ApplySettings();
            UpdateMuteState();
            RegisterHotkeys();                    // 关闭后重新注册热键
        }

        static string DataFile(string name)
        {
            return Paths.Data(name);
        }

        void AppendTabEvent(string line)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DataFile("tab_events.log")));
                File.AppendAllText(DataFile("tab_events.log"), line + Environment.NewLine);
            }
            catch { }
        }

        GamePanel _lastActivePanel;   // 最后一个活跃的游戏标签（切到工作台时静音规则沿用它）


        /// <summary>
        /// 回合自动切换：按**面板实例**定位标签（不按账号名，同名账号会跳错），
        /// 8 秒内对同一标签只切一次（一次回合里会连续命中多帧）。
        /// </summary>
        void SwitchToPanel(GamePanel gp)
        {
            int idx = -1;
            for (int i = 0; i < _tabs.Count; i++) if (_tabs[i].Panel == gp) { idx = i; break; }
            if (idx < 0) return;

            // 去重全部交给 GamePanel 的 latch（一次出手只触发一次，标题复位后重新武装）

            // 优先级：托管工具打开时，行内选择强制覆盖全局开关；关闭时才回落到全局设置
            var beh = gp.Turn;
            if (IsToolOpen(ToolPass))
            {
                // 旧配置/默认值里的 FollowGlobal 视为「切屏」
                if (beh == GamePanel.TurnBehavior.FollowGlobal || beh == GamePanel.TurnBehavior.None)
                    beh = GamePanel.TurnBehavior.SwitchTab;
            }
            else
            {
                beh = Settings.Current.AutoSwitchOnTurn ? GamePanel.TurnBehavior.SwitchTab : GamePanel.TurnBehavior.None;
            }
            if (beh == GamePanel.TurnBehavior.None) return;

            // 1+2 自埋
            if (beh == GamePanel.TurnBehavior.AutoBury)
            {
                bool left = _tabs[idx].BuryLeft;
                _tabs[idx].BuryLeft = !left;
                UpdateTabBadges();
                var panel = gp;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    string how = panel.SendBurySequence(left);
                    try
                    {
                        File.AppendAllText(DataFile("auto_pass.log"),
                            DateTime.Now.ToString("HH:mm:ss.fff") + " bury(1+2) -> tab" + (idx + 1) + " " + _tabs[idx].User +
                            " [" + how + "]" + Environment.NewLine);
                    }
                    catch { }
                });
                return;
            }

            if (beh == GamePanel.TurnBehavior.AutoPass)
            {
                // 记住用户此刻正在看的标签：SendPassKey 会把 CEF 内部焦点给到后台标签，
                // 不还回来的话键盘输入会落到那个号上（表现为"当前窗口打不了字"）。
                var viewing = ActiveGamePanel;
                string how = gp.SendPassKey();
                // 把焦点带回当前标签（仅当本窗口处于激活状态，避免从别的程序抢焦点）
                try
                {
                    if (viewing != null && ContainsFocus) viewing.FocusGame();
                }
                catch { }
                try
                {
                    File.AppendAllText(DataFile("auto_pass.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " auto-pass -> tab" + (idx + 1) + " " + _tabs[idx].User +
                        " [" + how + "]" + Environment.NewLine);
                }
                catch { }
                return;
            }

            bool switched = _tabBar.Selected != idx;
            if (switched) _tabBar.Selected = idx;
            // 老板模式（F9：全部静音 + 窗口隐藏）期间不要抢焦点/弹窗出来
            if (Settings.Current.BringToFrontOnTurn && !_bossMuted)
            {
                try
                {
                    if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                    Show();
                    Activate();
                    SetForegroundWindow(Handle);
                }
                catch { }
            }
            if (switched)
            {
                // 窗口从后台被拉到前台时，WinForms 可能把焦点还给右侧工具栏里的输入框
                // （力度帮打的力度框、备忘录），Chromium 也可能把 DOM 焦点还给隐藏 input，
                // 结果按空格开火触发输入法。这里统一把焦点交给游戏页并清掉 DOM 焦点。
                try { if (ActiveControl is TextBox) ActiveControl = null; } catch { }
                try
                {
                    gp.FocusGame();
                    if (Settings.Current.SwitchImeOnTurnSwitch) gp.DisableImeForGame();
                }
                catch { }
            }
            try
            {
                double dt = gp.LastTurnSignalAt == DateTime.MinValue ? -1 : (DateTime.Now - gp.LastTurnSignalAt).TotalMilliseconds;
                File.AppendAllText(DataFile("turn_switch.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " -> tab" + (idx + 1) + " " + _tabs[idx].User +
                    " dt=" + (dt < 0 ? "?" : dt.ToString("0")) + "ms" + Environment.NewLine);
            }
            catch { }
        }

        void CloseGameTabByPanel(GamePanel gp)
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                if (_tabs[i].Panel == gp)
                {
                    CloseGameTab(i);
                    return;
                }
            }
        }

        void CloseGameTab(int idx)
        {
            if (idx < 0 || idx >= _tabs.Count) return;
            var tab = _tabs[idx];
            if (_lastActivePanel == tab.Panel) _lastActivePanel = null;
            tab.Panel.SetActive(false);
            tab.Panel.CloseBrowser();
            _content.Controls.Remove(tab.Panel);
            tab.Panel.Dispose();
            _tabs.RemoveAt(idx);
            _tabBar.RemoveTab(idx);
            UpdateMuteState();
            if (IsToolOpen(ToolPass)) _pass.RefreshTabs();
            _workspace.ApplySettings(); // 刷新在线标记
            if (_tabs.Count == 0)
            {
                _tabBar.Selected = TabBar.HomeIndex;
                SwitchTo(TabBar.HomeIndex);
            }
            else if (_tabBar.Selected == TabBar.HomeIndex)
            {
                SwitchTo(TabBar.HomeIndex);
            }
        }

        /// <summary>
        /// 登录页（ddts.wan.com/index/guide）上点刷新：关掉这个标签并用保存的账号重新登录，
        /// 重新打开的标签仍放回原来的位置。旧的游戏 URL key 一次性，不能直接 Reload。
        /// </summary>
        void RestartAccountTab(int idx)
        {
            if (idx < 0 || idx >= _tabs.Count) return;
            var t = _tabs[idx];
            string user = t.User, platform = t.Platform, note = t.Note;
            Account acc = FindAccount(platform, user);
            if (acc == null || string.IsNullOrEmpty(acc.Pass))
            {
                _workspace.SetStatus("账号 " + user + " 没有保存密码，无法自动重新登录", true);
                return;
            }

            int at = idx;
            CloseGameTab(idx);   // 登录页没有在线连接，直接关，不再二次确认
            _workspace.SetStatus("正在重新登录账号 " + user + " ...", false);
            string pass = acc.Pass, sid = acc.ServerId;

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Protocol.LoginResult r = null;
                try { r = Protocol.Login(user, pass, sid, platform); }
                catch (Exception ex) { Diag.Log("disconnect.log", "user=" + user + " 登录页重开异常: " + ex.Message); }
                try
                {
                    if (!IsHandleCreated || IsDisposed) return;
                    BeginInvoke((Action)delegate
                    {
                        try
                        {
                            if (r != null && r.Ok && !string.IsNullOrEmpty(r.GameUrl))
                            {
                                OpenGameTab(user, r.GameUrl, note, platform, Math.Min(at, _tabs.Count));
                                _workspace.SetStatus("账号 " + user + " 已重新登录", false);
                                Diag.Log("disconnect.log", "user=" + user + " 登录页刷新：已关闭旧标签并重新打开");
                            }
                            else
                            {
                                string msg = r == null ? "登录无响应" : (r.Message ?? "");
                                _workspace.SetStatus("账号 " + user + " 重新登录失败：" + msg, true);
                                Diag.Log("disconnect.log", "user=" + user + " 登录页重开失败: " + msg);
                            }
                        }
                        catch { }
                    });
                }
                catch { }
            });
        }

        void SwitchTo(int idx)
        {
            if (idx == TabBar.HomeIndex)
            {
                foreach (var t in _tabs) t.Panel.SetActive(false);
                _workspace.Show();
                _workspace.BringToFront();
                SetWindowMode(_fullscreen); // 尺寸模式全局保持
                UpdateMuteState();
                return;
            }
            if (idx < 0 || idx >= _tabs.Count) return;
            _lastActivePanel = _tabs[idx].Panel;
            _workspace.Hide();
            for (int i = 0; i < _tabs.Count; i++) _tabs[i].Panel.SetActive(i == idx);
            SetWindowMode(_fullscreen); // 切换标签后按当前模式重算窗口尺寸
            UpdateMuteState();
        }

        /// <summary>统一计算并应用各标签静音：手动静音 或 （多开自动静音开启且非当前标签）</summary>
        void UpdateMuteState()
        {
            // 按"最后一个活跃的游戏标签"算，而不是按当前选中的标签：
            // 这样切到工作台等于不做任何改动，仍然只有那个标签在发声。
            GamePanel activePanel = _lastActivePanel;
            int sel = _tabBar.Selected;
            if (sel >= 0 && sel < _tabs.Count) activePanel = _tabs[sel].Panel;
            bool autoMulti = Settings.Current.AutoMuteOnMultiOpen && _tabs.Count > 1 && activePanel != null;
            bool minMute = _minimizedMute && Settings.Current.MuteOnMinimize;
            for (int i = 0; i < _tabs.Count; i++)
            {
                bool muted = _bossMuted || minMute || _tabs[i].Panel.ManualMuted || (autoMulti && _tabs[i].Panel != activePanel);
                _tabs[i].Panel.ApplyMuted(muted);
                _tabBar.SetMuted(i, muted);
            }
            UpdateTabBadges();
        }

        /// <summary>同步标签右侧的轻量状态角标：倍速 / 自埋 / 托管 / pass</summary>
        void UpdateTabBadges()
        {
            for (int i = 0; i < _tabs.Count; i++)
            {
                GamePanel p = _tabs[i].Panel;
                string b = "";
                if (p != null)
                {
                    if (!string.IsNullOrEmpty(_tabs[i].StatusBadge)) b = _tabs[i].StatusBadge;   // 重连状态优先
                    else if (p.Speed > 1.001) b = p.Speed.ToString("0.0") + "x";
                    else if (p.Turn == GamePanel.TurnBehavior.AutoBury) b = "自埋";
                    else if (p.RoomReadyAuto) b = "托管";
                    else if (p.Turn == GamePanel.TurnBehavior.AutoPass) b = "pass";
                }
                _tabBar.SetBadge(i, b);
            }
        }

        // ---------------- 掉线自动重连 ----------------
        //
        // 触发来源三处：
        //   1. GamePanel 的崩溃钩子（渲染进程退出 / Flash 插件崩溃 / 主框架加载失败）
        //   2. 连接看门狗：ppapi 进程曾连上游戏服，之后连续 30s 没有任何非 HTTP 连接
        //      （阈值取 30s 而不是 15s：切频道/进退房间时 socket 会短暂断开，别误判成掉线）
        //   3. 系统睡眠恢复 / 网络恢复
        // 处理方式：用保存的账号密码重新走 Protocol.Login 拿新 GameUrl（旧 key 一次性），
        // 再让标签整体重建浏览器；失败按 5s/15s/45s 退避，3 次后停手等用户手动处理。

        void InitReconnect()
        {
            _reconnectTimer = new Timer { Interval = 2000 };
            _reconnectTimer.Tick += delegate { ReconnectTick(); };
            _reconnectTimer.Start();
            try
            {
                SystemEvents.PowerModeChanged += OnPowerModeChanged;
                NetworkChange.NetworkAvailabilityChanged += OnNetworkAvailabilityChanged;
            }
            catch { }
        }

        void OnGameDisconnected(object sender, GameDisconnectedArgs e)
        {
            var gp = sender as GamePanel;
            if (gp == null) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((Action)delegate { OnGameDisconnected(sender, e); }); } catch { }
                return;
            }
            for (int i = 0; i < _tabs.Count; i++)
            {
                var t = _tabs[i];
                if (!ReferenceEquals(t.Panel, gp)) continue;

                Diag.Log("disconnect.log", "user=" + t.User + " accountTag=" + gp.AccountTag
                    + " kind=" + e.Kind + " detail=" + e.Detail
                    + " speed=" + gp.Speed.ToString("0.0") + " uptimeMin="
                    + Math.Max(0, (int)(DateTime.UtcNow - t.CreatedUtc).TotalMinutes));

                if (!Settings.Current.AutoReconnect) return;
                if (t.ReconnectGaveUp || t.ReconnectBusy) return;

                DateTime now = DateTime.UtcNow;
                // 5 分钟内的反复掉线共享同一组重试次数，避免"连上就掉"无限循环
                if ((now - t.ReconnectWindowUtc).TotalSeconds > 300)
                {
                    t.ReconnectWindowUtc = now;
                    t.ReconnectAttempt = 0;
                    t.ReconnectGaveUp = false;
                }
                t.NextAttemptUtc = now;
                t.WatchArmed = false;
                t.WatchMisses = 0;
                SetTabStatus(t, "重连中");
                return;
            }
        }

        void ReconnectTick()
        {
            if (!Settings.Current.AutoReconnect)
            {
                // 关闭开关后清掉残留角标；正在飞的登录请求回来时会自己放弃
                for (int i = 0; i < _tabs.Count; i++)
                    if (!string.IsNullOrEmpty(_tabs[i].StatusBadge))
                    {
                        _tabs[i].StatusBadge = "";
                        UpdateTabBadges();
                    }
                return;
            }

            bool watchDue = DateTime.UtcNow >= _nextWatchUtc;
            if (watchDue) _nextWatchUtc = DateTime.UtcNow.AddSeconds(5);

            for (int i = 0; i < _tabs.Count; i++)
            {
                var t = _tabs[i];
                if (t.Panel == null) continue;

                if (!t.ReconnectBusy && !t.ReconnectGaveUp
                    && t.NextAttemptUtc != DateTime.MinValue && DateTime.UtcNow >= t.NextAttemptUtc)
                {
                    t.NextAttemptUtc = DateTime.MinValue;
                    TryReconnect(t);
                }
                if (watchDue) WatchOne(t);
            }
        }

        /// <summary>连接看门狗：只对"已经见过游戏 socket"的标签判定，避免加载页/登录页误报</summary>
        void WatchOne(GameTab t)
        {
            var p = t.Panel;
            if (p == null) { t.WatchArmed = false; t.WatchMisses = 0; return; }
            if (!p.IsGameLoaded || t.ReconnectBusy || t.ReconnectGaveUp)
            {
                t.WatchArmed = false;
                t.WatchMisses = 0;
                return;
            }

            var pids = SpeedEngine.PidsOf(p);
            if (pids.Count == 0)
            {
                if (!t.WatchArmed)
                {
                    // 从未见过 socket：可能是登录页/插件进程还没起来，只留一条诊断（每 60s 最多一条）
                    if ((DateTime.UtcNow - t.LastWatchLogUtc).TotalSeconds >= 60)
                    {
                        t.LastWatchLogUtc = DateTime.UtcNow;
                        Diag.Log("disconnect.log", "user=" + t.User + " 看门狗：没有 ppapi 进程映射，无法归因（跳过）");
                    }
                    return;
                }
                // 已经武装过，插件进程却消失了 → 按掉线处理
                t.WatchMisses++;
                if (t.WatchMisses < 6) return;
                t.WatchMisses = 0;
                t.WatchArmed = false;
                p.ReportDisconnect("watchdog", "ppapi gone 30s");
                return;
            }

            int conns = 0;
            string desc = "";
            foreach (int one in pids)
            {
                int c;
                string d;
                TcpWatch.GetGameConnections(one, out c, out d);
                conns += c;
                if (!string.IsNullOrEmpty(d)) desc = desc.Length == 0 ? d : desc + "," + d;
            }

            if (conns > 0)
            {
                if (!t.WatchArmed)
                {
                    t.WatchArmed = true;
                    Diag.Log("disconnect.log", "user=" + t.User + " 看门狗武装 pids=" + JoinInts(pids)
                        + " conns=" + conns + " remote=" + desc);
                }
                t.WatchMisses = 0;
                if (!string.IsNullOrEmpty(t.StatusBadge) && !t.ReconnectBusy)
                    SetTabStatus(t, "");   // 手动刷新/重连成功后清掉"重连中/重连失败"角标
                return;
            }

            if (!t.WatchArmed) return;   // 还没见过游戏连接：可能还在加载/频道切换，不判定
            t.WatchMisses++;
            if (t.WatchMisses < 6) return;   // 5s × 6 = 30s 没有任何游戏连接

            t.WatchMisses = 0;
            t.WatchArmed = false;
            p.ReportDisconnect("watchdog", "no game socket 30s pids=" + JoinInts(pids));
        }

        static string JoinInts(List<int> list)
        {
            if (list == null || list.Count == 0) return "";
            var arr = new string[list.Count];
            for (int i = 0; i < list.Count; i++) arr[i] = list[i].ToString();
            return string.Join(",", arr);
        }

        void TryReconnect(GameTab t)
        {
            if (t == null || t.Panel == null || t.ReconnectBusy || t.ReconnectGaveUp) return;

            Account acc = FindAccount(t.Platform, t.User);
            if (acc == null || string.IsNullOrEmpty(acc.Pass))
            {
                t.ReconnectGaveUp = true;
                SetTabStatus(t, "需手动登录");
                Diag.Log("disconnect.log", "user=" + t.User + " 没有保存密码，跳过自动重连");
                return;
            }

            t.ReconnectBusy = true;
            int attempt = ++t.ReconnectAttempt;
            string user = acc.User, pass = acc.Pass, sid = acc.ServerId, platform = acc.Platform;
            var panel = t.Panel;
            Diag.Log("disconnect.log", "user=" + user + " 开始第 " + attempt + " 次自动重连");

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Protocol.LoginResult r = null;
                try { r = Protocol.Login(user, pass, sid, platform); }
                catch (Exception ex) { Diag.Log("disconnect.log", "user=" + user + " 重连登录异常: " + ex.Message); }

                try
                {
                    if (!IsHandleCreated || IsDisposed) return;
                    BeginInvoke((Action)delegate
                    {
                        try
                        {
                            if (!_tabs.Contains(t) || t.Panel != panel) return;   // 期间标签被关掉了
                            t.ReconnectBusy = false;
                            if (panel.IsGameLoaded)
                            {
                                // 重登期间用户已经手动刷新/恢复了，不要再打断
                                SetTabStatus(t, "");
                                Diag.Log("disconnect.log", "user=" + user + " 已自行恢复，取消第 " + attempt + " 次重连");
                                return;
                            }
                            if (r != null && r.Ok && !string.IsNullOrEmpty(r.GameUrl))
                            {
                                if (!Settings.Current.AutoReconnect)
                                {
                                    SetTabStatus(t, "");
                                    Diag.Log("disconnect.log", "user=" + user + " 自动重连已被关闭，放弃重载");
                                    return;
                                }
                                try { panel.RestartBrowser(r.GameUrl); } catch { }
                                t.WatchArmed = false;
                                t.WatchMisses = 0;
                                SetTabStatus(t, "");
                                Diag.Log("disconnect.log", "user=" + user + " 第 " + attempt + " 次重连成功");
                            }
                            else
                            {
                                string msg = r == null ? "登录无响应" : (r.Message ?? "");
                                Diag.Log("disconnect.log", "user=" + user + " 第 " + attempt + " 次重连失败: " + msg);
                                if (attempt >= 3)
                                {
                                    t.ReconnectGaveUp = true;
                                    SetTabStatus(t, "重连失败");
                                    try { _workspace.SetStatus("账号 " + user + " 掉线自动重连失败：" + msg + "，请手动刷新或重新登录", true); } catch { }
                                }
                                else
                                {
                                    int[] backoff = { 5, 15, 45 };
                                    int wait = backoff[Math.Min(attempt - 1, backoff.Length - 1)];
                                    t.NextAttemptUtc = DateTime.UtcNow.AddSeconds(wait);
                                    SetTabStatus(t, "重连中");
                                    Diag.Log("disconnect.log", "user=" + user + " " + wait + " 秒后重试");
                                }
                            }
                        }
                        catch { }
                    });
                }
                catch { }
            });
        }

        static Account FindAccount(string platform, string user)
        {
            try
            {
                foreach (var a in AccountStore.Load())
                    if (a.Platform == platform && a.User == user) return a;
            }
            catch { }
            return null;
        }

        void SetTabStatus(GameTab t, string status)
        {
            if (t == null) return;
            t.StatusBadge = status ?? "";
            UpdateTabBadges();
        }

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume) return;
            Diag.Log("disconnect.log", "系统从睡眠恢复，安排重连");
            ReconnectAllDelayed("resume");
        }

        void OnNetworkAvailabilityChanged(object sender, NetworkAvailabilityEventArgs e)
        {
            if (!e.IsAvailable) return;
            ReconnectAllDelayed("network");
        }

        /// <summary>唤醒/网络恢复后重新验证登录：睡眠一定会掐断 TCP，等看门狗发现太慢</summary>
        void ReconnectAllDelayed(string why)
        {
            try
            {
                if (!IsHandleCreated || IsDisposed) return;
                BeginInvoke((Action)delegate
                {
                    try
                    {
                        if (!Settings.Current.AutoReconnect) return;
                        DateTime now = DateTime.UtcNow;
                        if ((now - _lastWakeReconnectUtc).TotalSeconds < 20) return;   // 网络事件常常连发
                        _lastWakeReconnectUtc = now;

                        int n = 0;
                        for (int i = 0; i < _tabs.Count; i++)
                        {
                            var t = _tabs[i];
                            if (t.Panel == null || t.ReconnectBusy) continue;
                            if (!t.Panel.IsGameLoaded) continue;   // 还在登录页/加载中的标签不动
                            t.ReconnectGaveUp = false;
                            // 错开几秒，避免所有标签同时挤登录服
                            DateTime when = now.AddSeconds(4 + n * 2);
                            if (t.NextAttemptUtc == DateTime.MinValue || when < t.NextAttemptUtc)
                                t.NextAttemptUtc = when;
                            SetTabStatus(t, "重连中");
                            n++;
                        }
                        if (n > 0) Diag.Log("disconnect.log", "触发=" + why + " 安排重连标签数=" + n);
                    }
                    catch { }
                });
            }
            catch { }
        }

        public bool Fullscreen
        {
            get { return _fullscreen; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RegisterHotkeys();
            // 明确要求方角：Win11 默认可能给顶层窗口加系统圆角，无边框窗口不需要
            try
            {
                int pref = 1; // DWMWCP_DONOTROUND
                DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
            }
            catch { }
        }

        void RegisterHotkeys()
        {
            UnregisterHotKey(Handle, HotBoss);
            UnregisterHotKey(Handle, HotPrev);
            UnregisterHotKey(Handle, HotShot);
            UnregisterHotKey(Handle, HotNext);
            var s = Settings.Current;
            bool okShot = TryRegisterHotkey(HotShot, s.ShotKey);
            bool okBoss = TryRegisterHotkey(HotBoss, s.BossKey);
            bool okPrev = TryRegisterHotkey(HotPrev, s.PrevTabKey);
            bool okNext = TryRegisterHotkey(HotNext, s.NextTabKey);
            try
            {
                System.IO.File.AppendAllText(
                    Paths.Data("hotkeys.log"),
                    DateTime.Now.ToString("HH:mm:ss") + string.Format(" shot({0})={1} boss({2})={3} prev({4})={5} next({6})={7}",
                        s.ShotKey, okShot, s.BossKey, okBoss, s.PrevTabKey, okPrev, s.NextTabKey, okNext) + Environment.NewLine);
            }
            catch { }
        }

        bool TryRegisterHotkey(int id, string spec)
        {
            if (string.IsNullOrWhiteSpace(spec)) return false;
            Keys keys;
            try { keys = (Keys)Enum.Parse(typeof(Keys), spec); }
            catch { return false; }
            uint mod = MOD_NOREPEAT;
            if ((keys & Keys.Control) != 0) mod |= 2;
            if ((keys & Keys.Shift) != 0) mod |= 4;
            if ((keys & Keys.Alt) != 0) mod |= 1;
            uint vk = (uint)(keys & Keys.KeyCode);
            if (vk == 0) return false;
            return RegisterHotKey(Handle, id, mod, vk);
        }

        // 老板键：全部标签静音开关；切屏：上一个/下一个标签
        void OnHotkey(int id)
        {
            if (id == HotBoss)
            {
                ToggleBossMode();
            }
            else if (id == HotShot)
            {
                TakeScreenshot();
            }
            else if (id == HotPrev)
            {
                CycleTab(-1);
            }
            else if (id == HotNext)
            {
                CycleTab(1);
            }
        }

        /// <summary>老板键：静音所有标签 + 启动器整体隐藏（再按恢复显示并解除老板静音）</summary>
        void ToggleBossMode()
        {
            if (!_bossMuted)
            {
                _bossMuted = true;
                UpdateMuteState();
                try { Hide(); } catch { }
                return;
            }
            _bossMuted = false;
            UpdateMuteState();
            try
            {
                Show();
                WindowState = FormWindowState.Normal;
                Activate();
                SetForegroundWindow(Handle);
            }
            catch { }
            _workspace.ApplySettings();
        }

        /// <summary>截图：抓当前游戏标签的画面，存到设置里的目录（默认 安装目录\Screenshots）</summary>
        void TakeScreenshot()
        {
            var gp = ActiveGamePanel;
            if (gp == null) return;

            string dir = Settings.Current.ShotPath;
            if (string.IsNullOrWhiteSpace(dir))
                dir = Path.Combine(Paths.DataDir, "Screenshots");

            // 截图必须在后台线程（DevTools 的响应要靠 UI 线程消息循环）
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    byte[] png = gp.CapturePngForAnalysis();
                    if (png == null) return;
                    Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, "shot_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
                    File.WriteAllBytes(file, png);
                }
                catch { }
            });
        }

        void CycleTab(int dir)
        {
            if (_tabs.Count == 0) return;
            int cur = _tabBar.Selected;
            int n = _tabs.Count;
            int next = cur < 0 ? (dir > 0 ? 0 : n - 1) : ((cur + dir) % n + n) % n;
            _tabBar.Selected = next;
            try { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); SetForegroundWindow(Handle); } catch { }
        }

        /// <summary>游戏页原始内容尺寸（Default.aspx 内嵌 Flash 1000×600）</summary>
        public static readonly Size GameContentSize = new Size(1000, 600);

        /// <summary>游戏页外层背景图 images/bg_all.jpg 的尺寸（完整窗口按它取尺寸）</summary>
        public static readonly Size BackgroundSize = new Size(1600, 900);

        /// <summary>
        /// 窗口尺寸唯一入口（全局生效，工作台与游戏标签共用）：
        ///   最小窗口 = 游戏页 1000×600 逻辑视口；完整窗口 = 1600×900 逻辑视口。
        ///   窗口物理尺寸 = 逻辑尺寸 × 界面放大；CEF 的 device scale factor 取同一倍率
        ///   （Flash 按 1 物理像素 = 1 屏幕像素渲染），页面 zoom 只补"屏幕放不下被压小"的差额，
        ///   保证 CSS 视口仍是逻辑尺寸（游戏内坐标、托管取色/点击、录制回放都继续用它）。
        /// </summary>
        public void SetWindowMode(bool full)
        {
            FormBorderStyle = FormBorderStyle.None;
            int chromeH = _tabBar.Height; // 标题栏与标签栏已合并为一行
            // 用 WorkingArea：Bounds 包含任务栏区域，1080p/1366×768 上完整窗口底部会被任务栏遮住
            var scr = Screen.FromControl(this).WorkingArea;

            Size logical = full ? BackgroundSize : GameContentSize;
            double want = Dpi.Factor;                 // 实际界面缩放：手动设置优先，默认跟随系统
            if (want < 1.0) want = 1.0;
            double zoom = want;

            int contentW = (int)Math.Round(logical.Width * want);
            int contentH = (int)Math.Round(logical.Height * want);
            int availH = Math.Max(logical.Height, scr.Height - chromeH);
            if (contentW > scr.Width || contentH > availH)
            {
                // 屏幕放不下时按可用区域等比缩小，但不放大超过系统缩放
                zoom = Math.Min((double)scr.Width / logical.Width, (double)availH / logical.Height);
                if (zoom > want) zoom = want;
                contentW = (int)Math.Round(logical.Width * zoom);
                contentH = (int)Math.Round(logical.Height * zoom);
            }
            Size target = new Size(contentW, contentH + chromeH);

            // 备忘录打开时是"窗口右侧额外挂一块"，目标宽度要把它算上
            if (_right != null && _right.Visible) target.Width += RightWidth;

            // 只在尺寸真的变化时改尺寸并居中；尺寸不变就保持用户自己摆的位置
            if (ClientSize != target)
            {
                ClientSize = target;
                Location = new Point(scr.X + (scr.Width - Width) / 2, scr.Y + (scr.Height - Height) / 2);
            }
            if (_fullscreen != full)
            {
                _fullscreen = full;
                // 记住本次尺寸，下次启动沿用
                try
                {
                    var st = Settings.Current;
                    string mode = full ? "full" : "min";
                    if (st.LastWindowMode != mode) { st.LastWindowMode = mode; st.Save(); }
                }
                catch { }
            }
            _fullscreen = full;
            _tabBar.SetFullscreen(full); // 右上角尺寸切换图标状态
            foreach (var t in _tabs) t.Panel.SetZoom(zoom);
            PerformLayout();
            Invalidate(true);
        }

        /// <summary>窗口加宽/展开侧栏后若超出屏幕右/下边界，平移回工作区，避免被裁掉</summary>
        void KeepInsideWorkingArea()
        {
            try
            {
                var wa = Screen.FromControl(this).WorkingArea;
                int x = Math.Min(Left, wa.Right - Width);
                int y = Math.Min(Top, wa.Bottom - Height);
                x = Math.Max(wa.Left, x);
                y = Math.Max(wa.Top, y);
                if (x != Left || y != Top) Location = new Point(x, y);
            }
            catch { }
        }

        // 兼容旧调用名
        public void SetFullscreen(bool fs)
        {
            SetWindowMode(fs);
        }

        GamePanel ActiveGamePanel
        {
            get
            {
                int idx = _tabBar.Selected;
                if (idx < 0 || idx >= _tabs.Count) return null;
                return _tabs[idx].Panel;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var gp = ActiveGamePanel;
            if (e.KeyCode == Keys.F11 && gp != null && Settings.Current.F11Enabled)
            {
                SetFullscreen(!_fullscreen);
                e.Handled = true;
            }
            if (e.KeyCode == Keys.Escape && gp != null && _fullscreen)
            {
                SetFullscreen(false);
                e.Handled = true;
            }
        }

        /// <summary>
        /// 重启客户端（设置改完界面缩放后点「立即重启」）。
        /// 单文件版会释放/占用 CEF 运行库，交给 cmd 等约 2 秒再启动，避免新旧进程抢文件。
        /// </summary>
        public void RestartAppNow()
        {
            if (_restarting) return;
            _restarting = true;
            _exitConfirmed = true;   // 用户主动点重启：不再弹"还有账号在线"确认
            try
            {
                string exe = Application.ExecutablePath;
                var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe",
                    "/c ping 127.0.0.1 -n 3 >nul & start \"\" \"" + exe + "\"");
                psi.CreateNoWindow = true;
                psi.WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden;
                System.Diagnostics.Process.Start(psi);
                Diag.Log("restart.log", "用户点击重启，2 秒后拉起 " + exe);
            }
            catch (Exception ex)
            {
                try { Diag.Log("restart.log", "重启失败: " + ex.Message); } catch { }
                MessageBox.Show(this, "自动重启失败，请手动关闭后重新打开客户端。" + Environment.NewLine + ex.Message,
                    AppInfo.DisplayName);
            }
            try { Close(); } catch { }
        }

        // 关闭确认：有账号在线（游戏标签存在）时二次询问
        bool _exitConfirmed;
        bool _restarting;              // 设置里点「立即重启」：跳过退出确认，延迟拉起新进程
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try
            {
                System.IO.Directory.CreateDirectory(Paths.DataDir);
                System.IO.File.AppendAllText(Paths.Data("exit_log.txt"),
                    DateTime.Now.ToString("HH:mm:ss") + " OnFormClosing reason=" + e.CloseReason
                    + " tabs=" + _tabs.Count + Environment.NewLine);
            }
            catch { }
            try
            {
                UnregisterHotKey(Handle, HotBoss);
                UnregisterHotKey(Handle, HotPrev);
                UnregisterHotKey(Handle, HotNext);
                UnregisterHotKey(Handle, HotShot);
            }
            catch { }
            try
            {
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                NetworkChange.NetworkAvailabilityChanged -= OnNetworkAvailabilityChanged;
                if (_reconnectTimer != null) { _reconnectTimer.Stop(); _reconnectTimer.Dispose(); }
            }
            catch { }
            try { if (_voice != null) _voice.Stop(); } catch { }
            try { if (_voiceOverlay != null) { _voiceOverlay.HideOverlay(); _voiceOverlay.Dispose(); } } catch { }

            base.OnFormClosing(e);
            if (_tabs.Count > 0 && !_exitConfirmed && !_restarting)
            {
                if (!ConfirmDialog.Ask(this, "退出 " + AppInfo.DisplayName, "当前还有 " + _tabs.Count + " 个账号在线，退出将全部断开，确定要退出吗？"))
                {
                    e.Cancel = true;
                    return;
                }
                _exitConfirmed = true;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_tabBar == null || _tabs == null) return; // 构造期 ClientSize 赋值会先触发 Resize

            // 最小化/还原：按设置决定是否全局静音
            bool min = WindowState == FormWindowState.Minimized;
            if (min != _minimizedMute)
            {
                _minimizedMute = min;
                UpdateMuteState();
            }

            if (WindowState == FormWindowState.Minimized) return;
            int idx = _tabBar.Selected;
            if (idx != TabBar.HomeIndex && idx >= 0 && idx < _tabs.Count)
            {
                _tabs[idx].Panel.SetActive(true);
            }
            Invalidate(true);
        }

        // 无边框窗口右下角拖拽缩放
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                OnHotkey(m.WParam.ToInt32());
                return;
            }
            if (m.Msg == 0x84 /*WM_NCHITTEST*/ && FormBorderStyle == FormBorderStyle.None)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1 /*HTCLIENT*/)
                {
                    // 必须按有符号 short 解析：副屏在主屏左侧/上方时坐标为负，
                    // 只取无符号低 16 位会变成 65xxx，右侧/底部缩放命中全部失效。
                    int lp = m.LParam.ToInt32();
                    var pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                    if (pt.X > ClientSize.Width - 16 && pt.Y > ClientSize.Height - 16)
                        m.Result = (IntPtr)17 /*HTBOTTOMRIGHT*/;
                }
                return;
            }
            base.WndProc(ref m);
        }
    }

    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            // 必须在创建任何 IWin32Window 之前调用：Bootstrap 首次运行会弹"释放运行库"的小窗（WithSplash），
            // 这个窗口一创建，后面再调 SetCompatibleTextRenderingDefault 就会抛
            // "在应用程序中创建第一个 IWin32Window 对象之前…"，导致单文件版首次启动报"启动失败"。
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Main 里不能出现 CefSharp 类型：运行库目录/程序集解析要先在 Bootstrap 里准备好
            try { Bootstrap.Prepare(); }
            catch (Exception ex)
            {
                TryLogStartupError(ex);
                MessageBox.Show("运行库初始化失败：" + Environment.NewLine + ex.Message, "Better DDT Desktop");
                return;
            }
            // 启动前确认 VC++ 2015-2022 (x86) 运行库可用：
            // 发行包已把 msvcp140 / vcruntime140 放在运行库目录（应用本地部署），
            // 正常直接通过；缺失时才提示安装/下载，避免以"启动失败"收场。
            try { if (!VcRuntime.Ensure()) return; }
            catch { }

            // 取真实显示器 DPI（125%/150%）：必须在创建主窗口前初始化，
            // 否则 TabBar 等静态尺寸会按 96 DPI 算好，后面再改就来不及了。
            try
            {
                using (var probe = new Form
                {
                    FormBorderStyle = FormBorderStyle.None,
                    ShowInTaskbar = false,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(Screen.PrimaryScreen.WorkingArea.Right - 8,
                                         Screen.PrimaryScreen.WorkingArea.Bottom - 8),
                    Size = new Size(8, 8),
                })
                {
                    // 必须真正 Show 一次：未显示的窗口 GetDpiForWindow 只会给 96
                    probe.Show();
                    Application.DoEvents();
                    Dpi.InitFromWindow(probe.Handle);
                    probe.Hide();
                }
            }
            catch { }

            try { Run(); }
            catch (Exception ex)
            {
                TryLogStartupError(ex);
                MessageBox.Show("启动失败：" + Environment.NewLine + ex.Message, "Better DDT Desktop");
            }
        }

        static void TryLogStartupError(Exception ex)
        {
            try
            {
                System.IO.Directory.CreateDirectory(Paths.DataDir);
                System.IO.File.AppendAllText(Paths.Data("startup_error.txt"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }

        /// <summary>读取 pepflashplayer.dll 的真实版本，避免用户换用 32.x 后版本号不匹配</summary>
        static string DetectFlashVersion()
        {
            try
            {
                if (File.Exists(Paths.FlashPath))
                {
                    var v = System.Diagnostics.FileVersionInfo.GetVersionInfo(Paths.FlashPath).FileVersion;
                    if (!string.IsNullOrWhiteSpace(v))
                    {
                        // 有些版本号是 26.0.0.151 或 32,0,0,465，统一成点分格式
                        v = v.Replace(',', '.').Trim();
                        if (v.Contains(".")) return v.TrimEnd('.');
                    }
                }
            }
            catch { }
            return "26.0.0.151";
        }

        static void Run()
        {
            var settings = new CefSettings
            {
                CachePath = Paths.CacheDir,   // 全局共享层；每个游戏标签另有独立 RequestContext cache
                BrowserSubprocessPath = Path.Combine(Paths.RuntimeDir, "CefSharp.BrowserSubprocess.exe"),
                ResourcesDirPath = Paths.RuntimeDir,
                LocalesDirPath = Path.Combine(Paths.RuntimeDir, "locales"),
                Locale = "zh-CN",
                LogSeverity = LogSeverity.Info,
                LogFile = Paths.Data("cef_debug.log"),
            };
            settings.CefCommandLineArgs.Add("ppapi-flash-path", Paths.FlashPath);
            settings.CefCommandLineArgs.Add("ppapi-flash-version", DetectFlashVersion());
            settings.CefCommandLineArgs.Add("allow-outdated-plugins", "1");
            settings.CefCommandLineArgs.Add("plugin-policy", "allow");
            settings.CefCommandLineArgs.Add("run-all-flash-in-allow-listing", "1");
            // 游戏视口固定 1000×600 逻辑像素（Flash 也是这个尺寸）：窗口物理尺寸 = 逻辑尺寸 × 界面放大，
            // Chromium 的 device scale factor 取同一个值，Flash 就按 1 物理像素 = 1 屏幕像素渲染（最清晰）。
            // 屏幕放不下被等比压小、或调试时固定 DSF 时，page zoom 补差额，CSS 视口仍是 1000×600。
            // Dpi.InitFromWindow 在这之前已经跑过（SystemFactor/Factor 就绪），所以这里能拿到值。
            float dsf = Dpi.Factor;
            if (dsf < 1f) dsf = 1f;
            if (dsf > 3f) dsf = 3f;
            try
            {
                // 排障开关：DDT_CEF_DSF=0 回到旧方案；也可直接给个数字强制 DSF
                string dbg = Environment.GetEnvironmentVariable("DDT_CEF_DSF");
                if (!string.IsNullOrEmpty(dbg))
                {
                    if (dbg.Trim() == "0") dsf = 1f;
                    else
                    {
                        float f;
                        if (float.TryParse(dbg, System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out f) && f >= 0.5f)
                            dsf = f > 3f ? 3f : f;
                    }
                }
            }
            catch { }
            Dpi.CefDeviceScale = dsf;
            settings.CefCommandLineArgs["force-device-scale-factor"] =
                dsf.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            Diag.Log("display_dpi.log", "startup dsf=" + dsf.ToString("0.###") +
                " uiFactor=" + Dpi.Factor.ToString("0.###") +
                " systemFactor=" + Dpi.SystemFactor.ToString("0.###"));
            settings.CefCommandLineArgs["disable-features"] = "PreferHtmlOverPlugins,BlockSmallPlugins,PluginPlaceholder,CalculateNativeWinOcclusion";
            // 多开托管：后台/被遮挡的标签也要正常出帧，否则截图是空的
            settings.CefCommandLineArgs["disable-backgrounding-occluded-windows"] = "1";
            settings.CefCommandLineArgs["disable-renderer-backgrounding"] = "1";
            settings.CefCommandLineArgs["disable-background-timer-throttling"] = "1";
            settings.CefCommandLineArgs["enable-features"] = "AllowFlashInListing";

            // ===== 渲染：不额外加任何 GPU 开关 =====
            //   2026-11-30 实测：给 CEF 加 gpu-rasterization / zero-copy 等开关后，全屏 PPAPI Flash
            //   反而整局掉帧（关掉才恢复）。这里保持 Chromium 默认（GPU 合成）最稳。
            //   也绝不能加 --disable-gpu：软件合成会让 Flash 严重卡顿。

            // ===== 游戏素材磁盘缓存上限（每个账号的 RequestContext 各一份，默认 1GB）=====
            //   Chromium 默认约 320MB；调大后切换地图/场景能命中更多已下载资源，减少重复下载。
            int cacheMb = Math.Max(128, Math.Min(8192, Settings.Current.CacheSizeMb));
            settings.CefCommandLineArgs["disk-cache-size"] =
                ((long)cacheMb * 1024L * 1024L).ToString(System.Globalization.CultureInfo.InvariantCulture);

            // 多开流畅度：每个标签独立渲染进程（同源标签默认共用一个进程，一个卡会影响其它）
            if (Settings.Current.TabIsolation)
            {
                settings.CefCommandLineArgs["process-per-tab"] = "1";
                settings.CefCommandLineArgs["renderer-process-limit"] = "0";
            }

            // 启动时补齐 Flash 的 mms.cfg（新标签在 GamePanel 构造时单独写）
            FlashCache.PrepareAll(Paths.CacheDir, Settings.Current.CacheSizeMb);

            try
            {
                Cef.Initialize(settings, performDependencyCheck: true, browserProcessHandler: null);
            }
            catch (Exception ex)
            {
                string detail = ex.ToString();
                if (ex.InnerException != null)
                    detail += Environment.NewLine + "---" + Environment.NewLine + ex.InnerException;
                File.WriteAllText(Paths.Data("cef_error.txt"), detail);
                MessageBox.Show(ex.Message);
                return;
            }

            // 全局异常记录（排查崩溃用）
            Application.ThreadException += delegate (object s, System.Threading.ThreadExceptionEventArgs e)
            {
                try
                {
                    File.AppendAllText(Paths.Data("ddt_crash.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " UI线程异常: " + e.Exception + Environment.NewLine);
                }
                catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e)
            {
                try
                {
                    File.AppendAllText(Paths.Data("ddt_crash.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " 未处理异常: " + e.ExceptionObject + Environment.NewLine);
                }
                catch { }
            };
            // Cef.Initialize 之后进程 DPI 感知可能已变为 per-monitor，
            // 此时再探测一次才能拿到显示器实际的 125%/150%（之前是 96）。
            try
            {
                using (var probe = new Form
                {
                    FormBorderStyle = FormBorderStyle.None,
                    ShowInTaskbar = false,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(Screen.PrimaryScreen.WorkingArea.Right - 8,
                                         Screen.PrimaryScreen.WorkingArea.Bottom - 8),
                    Size = new Size(8, 8),
                })
                {
                    probe.Show();
                    Application.DoEvents();
                    Dpi.InitFromWindow(probe.Handle);
                    probe.Hide();
                }
            }
            catch { }

            Application.Run(new MainForm());

            Cef.Shutdown();
        }
    }
}
