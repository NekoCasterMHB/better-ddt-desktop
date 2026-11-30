// Better DDT Desktop 主程序：标签页多开（🏠 工作台首页 + 每账号一个游戏标签）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using CefSharp;
using CefSharp.WinForms;

namespace DDTDesktop
{
    public class LoginSuccessArgs : EventArgs
    {
        public string User;
        public string GameUrl;
        public string Note;      // 账号备注：有备注时标签页用备注当标题
    }

    public class GameTab
    {
        public string User;
        public string Note;   // 备注（有备注时标签名用备注）
        public GamePanel Panel;
    }

    public class MainForm : Form
    {
        // ---- 全局热键 ----
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        const int WM_HOTKEY = 0x0312;
        const uint MOD_NOREPEAT = 0x4000;
        const int HotBoss = 0x9001;
        const int HotPrev = 0x9002;
        const int HotShot = 0x9006;   // 截图
        const int HotNext = 0x9003;
        const int HotMark = 0x9004;

        bool _bossMuted;

        readonly TabBar _tabBar;
        readonly LoginPanel _workspace;
        readonly Panel _content;
        readonly List<GameTab> _tabs = new List<GameTab>();
        int _nextCacheIndex = 1;
        bool _fullscreen;
        Rectangle _restoreBounds;
        Timer _speedTimer;
        MemoPanel _memo;
        CalcPanel _calc;
        AutoPassPanel _pass;
        RightTabs _rightTabs;
        Panel _right;
        // 工具"打开"状态与当前显示的工具是两回事：多个工具同开时用选项卡切换显示
        bool _memoOpen, _calcOpen, _passOpen;
        int _rightSel = -1;           // 0=过回合 1=屏距 2=备忘录（-1 无）
        const int RightWidth = 280;   // 右侧工具列宽度：窗口向右扩展这么多，游戏区宽度不变
        const int RightTabsH = 32;    // 右侧选项卡条高度（只有一个工具时不显示）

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
            _tabBar.SpeedChanged += delegate (double v) { ApplySpeed(v); };
            _tabBar.MemoRequested += delegate { OpenTool(2); };
            _tabBar.CalcRequested += delegate
            {
                if (!Settings.Current.CalcEnabled) return;   // 未启用时入口隐藏，双保险
                OpenTool(1);
            };
            _tabBar.PassRequested += delegate { OpenTool(0); };
            _tabBar.MinimizeRequested += delegate (object s, EventArgs a) { WindowState = FormWindowState.Minimized; };
            _tabBar.CloseRequested += delegate (object s, EventArgs a) { Close(); };
            _workspace = new LoginPanel { Dock = DockStyle.Fill };
            _content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };

            _workspace.LoginSuccess += delegate (object s, LoginSuccessArgs a)
            {
                OpenGameTab(a.User, a.GameUrl, a.Note);
            };
            _workspace.OnlineProvider = delegate
            {
                var list = new List<string>();
                foreach (var t in _tabs) list.Add(t.User);
                return list;
            };
            _tabBar.TabSelected += delegate (object s, int idx) { SwitchTo(idx); };
            _tabBar.TabCloseRequested += delegate (object s, int idx)
            {
                if (idx < 0 || idx >= _tabs.Count) return;
                if (Settings.Current.ConfirmCloseTab
                    && !ConfirmDialog.Ask(this, "关闭标签", "关闭后将断开该账号的游戏连接，确定关闭吗？"))
                    return;
                CloseGameTab(idx);
            };
            _tabBar.TabReloadRequested += delegate (object s, int idx)
            {
                if (idx < 0 || idx >= _tabs.Count) return;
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
                if (_passOpen) _pass.RefreshTabs();
            };

            _content.Controls.Add(_workspace);

            _memo = new MemoPanel();
            _memo.CloseRequested += delegate { SetMemoVisible(false); };

            _calc = new CalcPanel();
            _calc.GetActivePanel = delegate { return ActiveGamePanel; };
            _calc.CloseRequested += delegate { SetCalcVisible(false); };

            _pass = new AutoPassPanel();
            _pass.Provider = delegate
            {
                var list = new List<PassEntry>();
                foreach (var t in _tabs)
                {
                    bool hasNote = !string.IsNullOrWhiteSpace(t.Note);
                    list.Add(new PassEntry
                    {
                        Panel = t.Panel,
                        Title = hasNote ? t.Note : t.User,
                        Sub = hasNote ? t.User : "",
                    });
                }
                return list;
            };
            _pass.CloseRequested += delegate { SetPassVisible(false); };

            _right = new Panel { Dock = DockStyle.Right, Width = RightWidth, BackColor = Theme.Panel, Visible = false };
            _rightTabs = new RightTabs { Visible = false };
            _rightTabs.SelectedChanged += delegate (int i)
            {
                _rightSel = i;
                ApplyRightLayout();
                if (i == 0 && _passOpen) _pass.RefreshTabs();
            };
            _right.Controls.Add(_rightTabs);
            _right.Controls.Add(_memo);
            _right.Controls.Add(_calc);
            _right.Controls.Add(_pass);
            _right.SizeChanged += delegate { ApplyRightLayout(); };

            // 停靠顺序：Fill 最先加（最后布局），Right 次之，Top 最后加
            Controls.Add(_content);
            Controls.Add(_right);
            Controls.Add(_tabBar);
            _right.Visible = false;  // 加入 Controls 后会被改回可见，这里再压一次（否则启动就多一条空栏、窗口还宽 280）
            _memo.Visible = false;   // 显式再关一次，避免被布局流程改回可见
            _calc.Visible = false;
            _pass.Visible = false;

            // 加速：每 2 秒检查一次有没有新开的 Flash 插件进程需要注入
            _speedTimer = new Timer { Interval = 2000 };
            _speedTimer.Tick += delegate { if (SpeedEngine.Ratio > 1.001) SpeedEngine.Maintain(); };
            _speedTimer.Start();

            // 回合（自动切标签）由页面标题信号驱动：见 GamePanel 的 TitleChanged 处理。
        }

        /// <summary>
        /// 右侧工具列在窗口外侧：打开任意工具时把窗口向右加宽 RightWidth，游戏/工作台区域宽度保持不变；
        /// 全部关闭时收回去。窗口 Left 不动，所以是"向右长出来"。
        /// </summary>
        /// <summary>
        /// 工具箱点某个工具：已打开就直接切到它（不是关掉）。
        /// 以前是"开关"语义，导致"点自动过回合反而显示屏距"——因为该工具已打开却被关掉，
        /// 右侧仍停在上一个显示的工具上。
        /// </summary>
        void OpenTool(int idx)
        {
            bool calc = _calcOpen, memo = _memoOpen, pass = _passOpen;
            if (idx == 0) pass = true;
            else if (idx == 1) { if (!Settings.Current.CalcEnabled) return; calc = true; }
            else memo = true;
            SetRightPanel(calc, memo, pass);
            _rightSel = idx;
            ApplyRightLayout();
        }

        void SetMemoVisible(bool on) { SetRightPanel(_calcOpen, on, _passOpen); }
        void SetCalcVisible(bool on)
        {
            if (on && !Settings.Current.CalcEnabled) return;
            SetRightPanel(on, _memoOpen, _passOpen);
        }
        void SetPassVisible(bool on) { SetRightPanel(_calcOpen, _memoOpen, on); }

        /// <summary>
        /// 右侧追加空间统一入口：工具可以同时打开多个，但同一时间只显示一个，
        /// 多个已打开时在顶部显示选项卡切换（自动托管 / 屏距计算 / 备忘录）。
        /// 首次打开时窗口向右加宽 RightWidth，最后一个关闭时收回。
        /// </summary>
        void SetRightPanel(bool calc, bool memo, bool pass)
        {
            if (_right == null) return;
            bool wasVisible = _right.Visible;

            // 新打开的工具自动选中，省一次点击
            if (pass && !_passOpen) _rightSel = 0;
            else if (calc && !_calcOpen) _rightSel = 1;
            else if (memo && !_memoOpen) _rightSel = 2;

            _calcOpen = calc;
            _memoOpen = memo;
            _passOpen = pass;

            bool any = calc || memo || pass;
            if (!any) _rightSel = -1;
            else if (!IsToolOpen(_rightSel)) _rightSel = FirstOpenTool();

            ApplyRightLayout();

            if (any)
            {
                _right.Visible = true;
                if (!wasVisible) ClientSize = new Size(ClientSize.Width + RightWidth, ClientSize.Height);
            }
            else
            {
                if (wasVisible) ClientSize = new Size(Math.Max(200, ClientSize.Width - RightWidth), ClientSize.Height);
                _right.Visible = false;
            }
            PerformLayout();
            if (_passOpen) _pass.RefreshTabs();
        }

        bool IsToolOpen(int sel)
        {
            if (sel == 0) return _passOpen;
            if (sel == 1) return _calcOpen;
            if (sel == 2) return _memoOpen;
            return false;
        }

        int FirstOpenTool()
        {
            if (_passOpen) return 0;
            if (_calcOpen) return 1;
            if (_memoOpen) return 2;
            return -1;
        }

        /// <summary>按"已打开的工具"布置选项卡条与当前工具（顺序：自动过回合 → 屏距计算 → 备忘录）</summary>
        void ApplyRightLayout()
        {
            if (_right == null || _rightTabs == null) return;

            var tools = new List<Control>();
            var names = new List<string>();
            if (_passOpen) { tools.Add(_pass); names.Add("托管"); }
            if (_calcOpen) { tools.Add(_calc); names.Add("屏距"); }
            if (_memoOpen) { tools.Add(_memo); names.Add("备忘录"); }

            int n = tools.Count;
            if (n == 0) { _rightTabs.Visible = false; return; }
            if (_rightSel < 0 || _rightSel >= n) _rightSel = 0;

            int w = _right.ClientSize.Width;
            int h = _right.ClientSize.Height;

            _rightTabs.Visible = n > 1;
            int top = 0;
            if (n > 1)
            {
                _rightTabs.Dock = DockStyle.None;
                _rightTabs.Bounds = new Rectangle(0, 0, w, RightTabsH);
                _rightTabs.SetItems(names, _rightSel);
                top = RightTabsH;
            }

            for (int i = 0; i < n; i++)
            {
                var c = tools[i];
                c.Dock = DockStyle.None;
                c.Visible = (i == _rightSel);
                c.Bounds = new Rectangle(0, top, w, Math.Max(80, h - top));
            }
        }

        /// <summary>全局加速：写入共享内存并注入到各 Flash 插件进程（内置 speedhook32.dll，无外部依赖）</summary>
        void ApplySpeed(double v)
        {
            try
            {
                // 倍速不落盘（用户要求：每次启动回到 1.0x），只在本次运行内生效
                Settings.Current.SpeedRatio = v;
                File.AppendAllText(DataFile("speed.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " ApplySpeed " + v.ToString("0.0") + Environment.NewLine);
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(DataFile("speed.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " ApplySpeed EX " + ex.Message + Environment.NewLine); } catch { }
            }
            try { SpeedEngine.SetRatio(v); } catch { }
        }

        /// <summary>启动时按设置里的默认窗口模式应用一次（以前只在打开设置对话框后才生效）</summary>
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                var st = Settings.Current;
                // 倍速每次启动都重置为 1.0x（不记忆上次）
                st.SpeedRatio = 1.0;
                _tabBar.SetSpeed(1.0, false);
                File.AppendAllText(DataFile("speed.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " startup reset speed to 1.0" + Environment.NewLine);
                SpeedEngine.SetRatio(1.0);
                bool full = st.LastWindowMode == "full" ? true
                          : st.LastWindowMode == "min" ? false
                          : st.DefaultFullscreen;
                SetWindowMode(full);
            }
            catch { }
            CheckUpdateInBackground();
        }

        /// <summary>启动后检查更新：12 小时内查过直接用缓存；有新版本在标题栏亮「新」徽标</summary>
        void CheckUpdateInBackground()
        {
            try
            {
                var cached = UpdateCheck.RecentCache();
                if (cached != null)
                {
                    if (cached.HasNew) _tabBar.ShowUpdateBadge(cached.Latest, cached.Url);
                    return;
                }
                UpdateCheck.CheckAsync(delegate (UpdateInfo r)
                {
                    try
                    {
                        if (!IsHandleCreated || IsDisposed) return;
                        BeginInvoke((Action)delegate
                        {
                            if (r.HasNew) _tabBar.ShowUpdateBadge(r.Latest, r.Url);
                        });
                    }
                    catch { }
                });
            }
            catch { }
        }

        void OpenGameTab(string user, string url, string note)
        {
            string cacheDir = Path.Combine(Paths.CacheDir, "tab" + _nextCacheIndex);
            _nextCacheIndex++;

            var gp = new GamePanel(this, cacheDir);
            gp.TabClosed += delegate (object s, EventArgs e) { CloseGameTabByPanel(gp); };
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
            _tabs.Add(new GameTab { User = user, Note = note, Panel = gp });
            _tabBar.AddTab(string.IsNullOrWhiteSpace(note) ? user : note); // 有备注就用备注当标签名
            AppendTabEvent("TABLOGIN " + user + " " + DateTimeOffset.Now.ToUnixTimeMilliseconds());
            _tabs[_tabs.Count - 1].Panel.ManualMuted = Settings.Current.DefaultMute || Settings.Current.MuteNewTabs;
            SwitchTo(_tabs.Count - 1);
            SetWindowMode(_fullscreen); // 尺寸模式全局保持（最小/完整窗口由标题栏图标切换）
            _workspace.ApplySettings(); // 刷新在线标记
            if (_passOpen) _pass.RefreshTabs();
        }

        void OpenSettings()
        {
            SettingsDialog.ShowSettings(this);   // 变更已在对话框内即时保存
            var s = Settings.Current;
            // 屏距计算被关掉时，已经打开的面板一并收起（窗口宽度随之收回）
            if (!s.CalcEnabled && _calcOpen) SetCalcVisible(false);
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

            // 自动过回合：这个账号开了开关 → 不切屏、不抢焦点，直接给它的页面按一次 P
            if (gp.AutoPass)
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

            if (_tabBar.Selected != idx) _tabBar.Selected = idx;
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
            if (_passOpen) _pass.RefreshTabs();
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
            for (int i = 0; i < _tabs.Count; i++)
            {
                bool muted = _bossMuted || _tabs[i].Panel.ManualMuted || (autoMulti && _tabs[i].Panel != activePanel);
                _tabs[i].Panel.ApplyMuted(muted);
                _tabBar.SetMuted(i, muted);
            }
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
            UnregisterHotKey(Handle, HotMark);
            var s = Settings.Current;
            bool okShot = TryRegisterHotkey(HotShot, s.ShotKey);
            bool okBoss = TryRegisterHotkey(HotBoss, s.BossKey);
            bool okPrev = TryRegisterHotkey(HotPrev, s.PrevTabKey);
            bool okNext = TryRegisterHotkey(HotNext, s.NextTabKey);
            bool okMark = TryRegisterHotkey(HotMark, "F10");
            try
            {
                System.IO.File.AppendAllText(
                    Paths.Data("hotkeys.log"),
                    DateTime.Now.ToString("HH:mm:ss") + string.Format(" boss({0})={1} prev({2})={3} next({4})={5} mark(F10)={6}",
                        s.BossKey, okBoss, s.PrevTabKey, okPrev, s.NextTabKey, okNext, okMark) + Environment.NewLine);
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
            else if (id == HotMark)
            {
                WriteTurnMark();
            }
        }

        /// <summary>回合标记：把时间戳写入抓包日志，便于离线对齐「回合开始」对应的下行包</summary>
        void WriteTurnMark()
        {
            try
            {
                string path = Paths.Data("socket_capture.log");
                string line = DateTime.Now.ToString("HH:mm:ss") + "." + DateTime.Now.Millisecond.ToString("000") + " MARK turn-start" + Environment.NewLine;
                System.IO.File.AppendAllText(path, line);
            }
            catch { }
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
        ///   最小窗口 = 游戏页 1:1（工作台与游戏标签统一 1000×600 视口，切标签不改窗口大小）
        ///   完整窗口 = 外层背景图 1600×900 完整显示的尺寸；屏幕装不下时按比例缩放页面（不拉伸 Flash）
        /// </summary>
        public void SetWindowMode(bool full)
        {
            FormBorderStyle = FormBorderStyle.None;
            int chromeH = _tabBar.Height; // 标题栏与标签栏已合并为一行
            double zoom = 1.0;
            var scr = Screen.FromControl(this).Bounds;
            Size target;

            if (full)
            {
                int wantH = BackgroundSize.Height + chromeH;
                if (BackgroundSize.Width <= scr.Width && wantH <= scr.Height)
                {
                    target = new Size(BackgroundSize.Width, wantH);
                }
                else
                {
                    target = new Size(scr.Width, scr.Height);
                    int availW = scr.Width;
                    int availH = scr.Height - chromeH;
                    zoom = Math.Min((double)availW / BackgroundSize.Width, (double)availH / BackgroundSize.Height);
                }
            }
            else
            {
                // 最小窗口：工作台与游戏标签统一 1000×600 内容区，切标签时窗口大小不变
                target = new Size(GameContentSize.Width, GameContentSize.Height + chromeH);
            }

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

        // 关闭确认：有账号在线（游戏标签存在）时二次询问
        bool _exitConfirmed;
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
                UnregisterHotKey(Handle, HotMark);
            }
            catch { }

            base.OnFormClosing(e);
            if (_tabs.Count > 0 && !_exitConfirmed)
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
                    var pt = PointToClient(new Point(m.LParam.ToInt32() & 0xFFFF, (m.LParam.ToInt32() >> 16) & 0xFFFF));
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
            // Main 里不能出现 CefSharp 类型：运行库目录/程序集解析要先在 Bootstrap 里准备好
            try { Bootstrap.Prepare(); }
            catch (Exception ex)
            {
                TryLogStartupError(ex);
                MessageBox.Show("运行库初始化失败：" + Environment.NewLine + ex.Message, "Better DDT Desktop");
                return;
            }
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
            settings.CefCommandLineArgs.Add("ppapi-flash-version", "26.0.0.151");
            settings.CefCommandLineArgs.Add("allow-outdated-plugins", "1");
            settings.CefCommandLineArgs.Add("plugin-policy", "allow");
            settings.CefCommandLineArgs.Add("run-all-flash-in-allow-listing", "1");
            settings.CefCommandLineArgs["disable-features"] = "PreferHtmlOverPlugins,BlockSmallPlugins,PluginPlaceholder";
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

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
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
            Application.Run(new MainForm());

            Cef.Shutdown();
        }
    }
}
