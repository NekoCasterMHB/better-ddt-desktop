// 设置模态框：左侧窄分类（基础/战斗/快捷键）+ 右侧详情
// 布局：右上角 × 关闭；无底部按钮；所有变更即时保存（自动生效）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class SettingsDialog : Form
    {
        const int NavW = 150;
        const int HeadH = 56;

        readonly string[] _cats = { "基础设置", "战斗设置", "语音", "快捷键", "关于" };
        readonly FilterButton[] _navBtns;
        readonly Panel[] _pages;
        readonly IconGlyphButton _closeBtn = new IconGlyphButton { Kind = Icons.Kind.Close };
        int _selected = 0;
        readonly Settings _s = Settings.Current;
        int _nameClicks;              // 关于页连点项目名的次数（满 10 次解锁隐藏选项）
        CheckBox _calcCheck;          // 隐藏选项：启用屏距计算工具

        /// <summary>用户在「界面缩放」旁点了「立即重启」：关闭对话框后由主窗体重启进程</summary>
        internal bool RestartRequested;

        SettingsDialog()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 480);
            Padding = new Padding(1);           // 外边框留位
            BackColor = Theme.Bg;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;

            // 右上角 ×
            _closeBtn.Text = "\uE8BB"; // ChromeClose
            _closeBtn.FlatStyle = FlatStyle.Flat;
            _closeBtn.FlatAppearance.BorderSize = 0;
            _closeBtn.FlatAppearance.MouseOverBackColor = Theme.CardHover;
            _closeBtn.BackColor = Theme.Panel;
            _closeBtn.ForeColor = Theme.TextDim;
            _closeBtn.Cursor = Cursors.Hand;
            _closeBtn.Size = new Size(32, 28);
            _closeBtn.Location = new Point(ClientSize.Width - 44, 14);
            _closeBtn.Click += delegate { Close(); };
            _closeBtn.MouseEnter += delegate { _closeBtn.ForeColor = Theme.Err; };
            _closeBtn.MouseLeave += delegate { _closeBtn.ForeColor = Theme.TextDim; };
            Controls.Add(_closeBtn);

            // 左侧分类
            var nav = new Panel { BackColor = Theme.Panel, Location = new Point(1, 1), Size = new Size(NavW - 1, ClientSize.Height - 2) };
            Controls.Add(nav);

            _navBtns = new FilterButton[_cats.Length];
            for (int i = 0; i < _cats.Length; i++)
            {
                var b = new FilterButton(_cats[i])
                {
                    Size = new Size(NavW - 20, 36),
                    Location = new Point(10, 20 + i * 44),
                    Font = Theme.UiFont("Segoe UI", 10F),
                    Checked = i == 0,
                };
                int idx = i;
                b.Click += delegate { ShowCategory(idx); };
                _navBtns[i] = b;
                nav.Controls.Add(b);
            }

            // 右侧内容页（占满剩余高度）
            _pages = new Panel[_cats.Length];
            for (int i = 0; i < _cats.Length; i++)
            {
                var page = new Panel
                {
                    BackColor = Theme.Bg,
                    Location = new Point(NavW + 1, HeadH + 1),
                    Size = new Size(ClientSize.Width - NavW - 2, ClientSize.Height - HeadH - 2),
                    // 内容超出窗口高度时出现纵向滚动条（之前被直接截断，看不到底部的项）
                    AutoScroll = true,
                };
                _pages[i] = page;
                DarkControls.DarkenScrollbar(page);
                Controls.Add(page);
            }
            BuildBasicPage(_pages[0]);
            BuildBattlePage(_pages[1]);
            BuildVoicePage(_pages[2]);
            BuildHotkeyPage(_pages[3]);
            BuildAboutPage(_pages[4]);
            Dpi.Layout(this, true);   // 非游戏区按系统 DPI 整体放大

            ShowCategory(0);
        }

        /// <summary>窗口模式立即生效（主窗体同时会把"上次尺寸"记下来）</summary>
        void ApplyWindowMode(bool full)
        {
            var mf = Owner as MainForm;
            if (mf != null) { try { mf.SetWindowMode(full); } catch { } }
        }

        void Persist()
        {
            try { _s.Save(); } catch { }
        }

        void ShowCategory(int idx)
        {
            _selected = idx;
            for (int i = 0; i < _cats.Length; i++)
            {
                _navBtns[i].Checked = i == idx;
                if (i == idx) _pages[i].BringToFront();
                _pages[i].Visible = i == idx;
            }
            Invalidate();
        }

        void BuildBasicPage(Panel page)
        {
            int y = 16;
            Title(page, "启动与窗口", ref y);

            RowLabel(page, "默认窗口模式", y);
            var radMin = new DarkRadioButton { Text = "最小窗口", ForeColor = Theme.TextMain, Font = Theme.UiFont("Microsoft YaHei UI", 10F), Location = new Point(180, y), AutoSize = true };
            var radFull = new DarkRadioButton { Text = "完整窗口", ForeColor = Theme.TextMain, Font = Theme.UiFont("Microsoft YaHei UI", 10F), Location = new Point(180, y + 26), AutoSize = true };
            radMin.Checked = !_s.DefaultFullscreen;
            radFull.Checked = _s.DefaultFullscreen;
            radMin.CheckedChanged += delegate { if (radMin.Checked) { _s.DefaultFullscreen = false; Persist(); ApplyWindowMode(false); } };
            radFull.CheckedChanged += delegate { if (radFull.Checked) { _s.DefaultFullscreen = true; Persist(); ApplyWindowMode(true); } };
            page.Controls.Add(radMin);
            page.Controls.Add(radFull);
            y += 62;

            var winTip = new Label
            {
                Text = "下次启动会自动沿用上次关闭时的窗口尺寸；这里只是首次启动的默认值。",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(28, y),
                Size = new Size(540, 20),
            };
            page.Controls.Add(winTip);
            y += 28;

            // 界面放大是启动时构建的，改完给一个「立即重启」入口
            var restartBtn = new Button
            {
                Text = "立即重启",
                Location = new Point(372, y - 4),
                Size = new Size(96, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                Visible = false,
                Cursor = Cursors.Hand,
            };
            restartBtn.FlatAppearance.BorderSize = 0;
            restartBtn.Click += delegate { RestartRequested = true; Close(); };

            RowLabel(page, "游戏界面放大", y);
            var scale = new DarkComboBox
            {
                Location = new Point(180, y - 4),
                Size = new Size(180, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = Theme.UiFont("Segoe UI", 10F),
            };
            scale.Items.Add("自动（默认）");
            var scalePcts = new List<int> { 100, 110, 125, 150, 175, 200, 225, 250 };
            // 兼容手工改过 settings.xml 的自定义值：不在预设里也显示出来
            if (_s.UiScalePercent > 0 && !scalePcts.Contains(_s.UiScalePercent))
                scalePcts.Add(_s.UiScalePercent);
            scalePcts.Sort();
            foreach (int p in scalePcts) scale.Items.Add(p + "%");
            scale.SelectedIndex = _s.UiScalePercent > 0 ? scalePcts.IndexOf(_s.UiScalePercent) + 1 : 0;
            scale.SelectedIndexChanged += delegate
            {
                _s.UiScalePercent = scale.SelectedIndex <= 0 ? 0 : scalePcts[scale.SelectedIndex - 1];
                Persist();
                restartBtn.Visible = true;
            };
            page.Controls.Add(scale);
            page.Controls.Add(restartBtn);
            var scaleTip = new Label
            {
                Text = "自适应屏幕，一般不用改；调大后窗口和游戏画面一起变大，也更清晰（需重启生效）。",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(28, y + 30),
                Size = new Size(560, 20),
            };
            page.Controls.Add(scaleTip);
            y += 58;

            Title(page, "账号列表", ref y);

            RowLabel(page, "账号排序", y);
            var sort = new DarkComboBox
            {
                Location = new Point(180, y - 4),
                Size = new Size(260, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = Theme.UiFont("Segoe UI", 10F),
            };
            sort.Items.Add("上次启动时间");
            sort.Items.Add("账号名称");
            sort.SelectedIndex = _s.SortByLastUsed ? 0 : 1;
            sort.SelectedIndexChanged += delegate { _s.SortByLastUsed = sort.SelectedIndex == 0; Persist(); };
            page.Controls.Add(sort);
            y += 40;

            Check(page, "关闭游戏标签前二次确认", y, _s.ConfirmCloseTab, delegate (bool v) { _s.ConfirmCloseTab = v; Persist(); });
            y += 34;
            Check(page, "新游戏标签默认静音", y, _s.DefaultMute, delegate (bool v) { _s.DefaultMute = v; Persist(); });
            y += 34;
            Check(page, "多开时自动静音非当前标签", y, _s.AutoMuteOnMultiOpen,
                delegate (bool v) { _s.AutoMuteOnMultiOpen = v; Persist(); });
            y += 34;
            Check(page, "窗口最小化时全局静音", y, _s.MuteOnMinimize,
                delegate (bool v) { _s.MuteOnMinimize = v; Persist(); });
            y += 34;
            Check(page, "自动切屏后输入法切英文", y, _s.SwitchImeOnTurnSwitch,
                delegate (bool v) { _s.SwitchImeOnTurnSwitch = v; Persist(); });
            y += 34;
            Check(page, "刷新游戏前二次确认", y, _s.ConfirmReload, delegate (bool v) { _s.ConfirmReload = v; Persist(); });
            y += 34;
            Check(page, "F11 快捷切换窗口尺寸", y, _s.F11Enabled, delegate (bool v) { _s.F11Enabled = v; Persist(); });
            y += 34;
            Check(page, "多开时每个标签独立进程（更流畅，内存占用更高，重启生效）", y, _s.TabIsolation,
                delegate (bool v) { _s.TabIsolation = v; Persist(); });
            y += 34;
            Check(page, "掉线自动重连（崩溃/断网/睡眠恢复后自动重新登录并重载游戏）", y, _s.AutoReconnect,
                delegate (bool v) { _s.AutoReconnect = v; Persist(); });
            y += 34;

            Title(page, "缓存", ref y);
            RowLabel(page, "游戏素材/Flash 缓存上限", y);
            var cacheMb = new DarkTextBox
            {
                Location = new Point(228, y - 2),
                Size = new Size(72, 26),
                Font = Theme.UiFont("Segoe UI", 9.5F),
                Text = _s.CacheSizeMb.ToString(),
            };
            var cacheUnit = new Label
            {
                Text = "MB（每个账号，128~8192，重启生效）",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(306, y + 2),
                AutoSize = true,
            };
            cacheMb.Leave += delegate
            {
                int mb;
                if (!int.TryParse(cacheMb.Text.Trim(), out mb)) mb = 1024;
                mb = Math.Max(128, Math.Min(8192, mb));
                _s.CacheSizeMb = mb;
                Persist();
                cacheMb.Text = mb.ToString();
            };
            page.Controls.Add(cacheMb);
            page.Controls.Add(cacheUnit);
            y += 34;

            RowLabel(page, "截图保存目录", y);
            var shotPath = new DarkTextBox
            {
                Location = new Point(180, y - 2),
                Size = new Size(300, 26),
                Font = Theme.UiFont("Segoe UI", 9.5F),
                Text = _s.ShotPath ?? "",
            };
            var browse = new Button
            {
                Text = "浏览",
                Location = new Point(486, y - 3),
                Size = new Size(52, 26),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
            };
            browse.FlatAppearance.BorderSize = 0;
            // 不能在 TextChanged 里 Trim 并回写 Text：手动输入 "C:\Program Files\..." 时
            // 空格会被立即删掉且光标跳回开头。改为离开输入框时再 Trim 保存。
            shotPath.TextChanged += delegate { _s.ShotPath = shotPath.Text; Persist(); };
            shotPath.Leave += delegate
            {
                string p = (shotPath.Text ?? "").Trim();
                if (p != shotPath.Text) shotPath.Text = p;
                _s.ShotPath = p;
                Persist();
            };
            browse.Click += delegate
            {
                using (var dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "选择截图保存目录（留空 = 安装目录下的 Screenshots 文件夹）";
                    if (dlg.ShowDialog() == DialogResult.OK) shotPath.Text = dlg.SelectedPath;
                }
            };
            page.Controls.Add(shotPath);
            page.Controls.Add(browse);
            y += 40;

            // 底部留白：内容滚到底时最后一行不要贴着面板下沿
            page.Controls.Add(new Label
            {
                AutoSize = false,
                Location = new Point(28, y),
                Size = new Size(1, 24),
            });
        }

        void BuildBattlePage(Panel page)
        {
            int y = 16;
            Title(page, "游戏内行为", ref y);

            y += 34;
            Check(page, "轮到出手时自动切到对应账号标签", y, _s.AutoSwitchOnTurn,
                delegate (bool v) { _s.AutoSwitchOnTurn = v; Persist(); });
            y += 34;
            Check(page, "回合切换时把客户端置顶", y, _s.BringToFrontOnTurn,
                delegate (bool v) { _s.BringToFrontOnTurn = v; Persist(); });
            y += 40;

            var tip = new Label
            {
                Text = "说明：上面的「自动切到对应账号标签」是全局默认；多开助手里给某个账号单独选了" +
                       "「切屏 / 自动 pass / 1+2 自埋」的，以那个为准。" + Environment.NewLine +
                       "回合判定读取游戏改写的页面标题（轮到你出手了），不抓包、不截图；同一回合只触发一次。",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                AutoSize = false,
                Location = new Point(28, y + 4),
                Size = new Size(540, 58),
            };
            page.Controls.Add(tip);
        }

        void BuildVoicePage(Panel page)
        {
            int y = 16;
            Title(page, "语音输入", ref y);

            var desc = new Label
            {
                Text = "按住快捷键说话，松开后离线识别，并把文字粘贴进游戏输入框（不发送）。" +
                       "首次使用需下载约 254MB（引擎 + SenseVoice 模型，中英日韩粤，带标点），仅需一次。",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                AutoSize = false,
                Location = new Point(28, y),
                Size = new Size(540, 40),
            };
            page.Controls.Add(desc);
            y += 48;

            HotkeyRow(page, "按住说话（游戏内）", ref y, _s.VoiceKey,
                delegate (string k) { _s.VoiceKey = k; Persist(); });
            y += 10;

            Title(page, "识别模型", ref y);

            var status = new Label
            {
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                AutoSize = false,
                Location = new Point(28, y),
                Size = new Size(360, 20),
            };
            page.Controls.Add(status);

            var btnDownload = new Button
            {
                Text = "下载模型",
                Location = new Point(392, y - 4),
                Size = new Size(96, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 9F),
                Cursor = Cursors.Hand,
            };
            btnDownload.FlatAppearance.BorderSize = 0;
            page.Controls.Add(btnDownload);

            var btnTest = new Button
            {
                Text = "测试",
                Location = new Point(496, y - 4),
                Size = new Size(72, 30),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Accent,
                ForeColor = Color.White,
                Font = Theme.UiFont("Segoe UI", 9F, FontStyle.Bold),
                Cursor = Cursors.Hand,
            };
            btnTest.FlatAppearance.BorderSize = 0;
            page.Controls.Add(btnTest);
            y += 40;

            var note = new Label
            {
                Text = "识别引擎为 sherpa-onnx（x64，本地运行），模型仅保存在本机 Data\\voice，不上传任何音频。",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 8.5F),
                AutoSize = false,
                Location = new Point(28, y),
                Size = new Size(540, 20),
            };
            page.Controls.Add(note);
            y += 30;

            bool downloading = false;

            Action refresh = null;
            refresh = delegate
            {
                if (VoiceEngine.Ready)
                {
                    long mb = Math.Max(1, VoiceEngine.DownloadedBytes / (1024 * 1024));
                    status.Text = "已安装（约 " + mb + " MB），可直接测试";
                    status.ForeColor = Theme.Ok;
                    btnDownload.Text = "重新下载";
                    btnTest.Enabled = true;
                }
                else
                {
                    status.Text = "未安装，点击右侧「下载模型」";
                    status.ForeColor = Theme.TextDim;
                    btnDownload.Text = "下载模型";
                    btnTest.Enabled = false;
                }
                btnDownload.Enabled = !downloading;
                btnTest.BackColor = btnTest.Enabled ? Theme.Accent : Theme.Card;
                btnTest.ForeColor = btnTest.Enabled ? Color.White : Theme.TextDim;
            };

            btnDownload.Click += delegate
            {
                if (downloading) return;
                downloading = true;
                refresh();
                btnDownload.Text = "下载中…";
                VoiceEngine.Download(
                    delegate (double prog)
                    {
                        try
                        {
                            if (!IsHandleCreated) return;
                            BeginInvoke((Action)delegate
                            {
                                status.Text = "下载中 " + (int)(prog * 100) + "%";
                                status.ForeColor = Theme.TextDim;
                            });
                        }
                        catch { }
                    },
                    delegate
                    {
                        try
                        {
                            BeginInvoke((Action)delegate
                            {
                                downloading = false;
                                refresh();
                                status.Text = "模型已安装，可以测试";
                                status.ForeColor = Theme.Ok;
                            });
                        }
                        catch { }
                    },
                    delegate (string err)
                    {
                        try
                        {
                            BeginInvoke((Action)delegate
                            {
                                downloading = false;
                                refresh();
                                status.Text = "下载失败：" + err;
                                status.ForeColor = Theme.Err;
                            });
                        }
                        catch { }
                    });
            };

            btnTest.Click += delegate
            {
                if (!VoiceEngine.Ready) return;
                using (var dlg = new VoiceTestDialog())
                    dlg.ShowDialog(this);
            };

            refresh();
        }

        void BuildHotkeyPage(Panel page)
        {
            int y = 16;
            Title(page, "全局热键", ref y);

            HotkeyRow(page, "老板键：静音并隐藏启动器", ref y, _s.BossKey, delegate (string k) { _s.BossKey = k; Persist(); });
            HotkeyRow(page, "上一个游戏标签", ref y, _s.PrevTabKey, delegate (string k) { _s.PrevTabKey = k; Persist(); });
            HotkeyRow(page, "下一个游戏标签", ref y, _s.NextTabKey, delegate (string k) { _s.NextTabKey = k; Persist(); });
            HotkeyRow(page, "截图（保存当前画面）", ref y, _s.ShotKey, delegate (string k) { _s.ShotKey = k; Persist(); });

            var tip = new Label
            {
                Text = "用法：点击右侧输入框后直接按下想要的按键（支持 Ctrl / Alt / Shift 组合）；Backspace 清空。修改后关闭本窗口即重新注册。",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(44, y + 16),
                Size = new Size(540, 60),
            };
            page.Controls.Add(tip);
        }

        void HotkeyRow(Panel page, string label, ref int y, string value, Action<string> onChange)
        {
            var l = new Label
            {
                Text = label,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 10F),
                Location = new Point(44, y + 4),
                AutoSize = true,
            };
            page.Controls.Add(l);

            var tb = new DarkTextBox
            {
                Text = value ?? "",
                ReadOnly = true,
                ShortcutsEnabled = false,
                Location = new Point(320, y),
                Size = new Size(200, 28),
                Font = Theme.UiFont("Segoe UI", 10F),
                TextAlign = HorizontalAlignment.Center,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
            };
            tb.KeyDown += delegate (object s2, KeyEventArgs ke)
            {
                ke.SuppressKeyPress = true;
                ke.Handled = true;
                if (ke.KeyCode == Keys.Back) { tb.Text = ""; onChange(""); return; }
                if (ke.KeyCode == Keys.ControlKey || ke.KeyCode == Keys.ShiftKey
                    || ke.KeyCode == Keys.Menu || ke.KeyCode == Keys.None) return;
                tb.Text = ke.KeyData.ToString();
                onChange(ke.KeyData.ToString());
            };
            page.Controls.Add(tb);
            y += 46;
        }

        /// <summary>关于：版本 / 亮点 / 技术栈 / 免责声明 / 项目地址</summary>
        void BuildAboutPage(Panel page)
        {
            int y = 14;

            var name = new Label
            {
                Text = AppInfo.DisplayName + "  v" + AppInfo.Version,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 14F, FontStyle.Bold),
                Location = new Point(28, y),
                AutoSize = true,
            };
            page.Controls.Add(name);
            // 隐藏入口：连点项目名 10 次才显示「启用屏距计算工具」
            // 注意必须同时接 Click 和 DoubleClick：连点太快时系统把第 2、4、6… 次点击
            // 派发成 WM_LBUTTONDBLCLK，只接 Click 会有一半点不到（实测 10 次只记到 5 次）
            EventHandler bump = delegate
            {
                if (_calcCheck != null && _calcCheck.Visible) return;
                _nameClicks++;
                if (_nameClicks < 10) return;
                if (_calcCheck != null)
                {
                    _calcCheck.Visible = true;
                    _calcCheck.BringToFront();
                }
            };
            name.Click += bump;
            name.DoubleClick += bump;
            y += 38;

            var tag = new Label
            {
                Text = AppInfo.Tagline,
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9.5F),
                Location = new Point(28, y),
                Size = new Size(540, 20),
            };
            page.Controls.Add(tag);
            y += 34;

            Title(page, "亮点功能", ref y);
            string[] feats =
            {
                "· 多开免手切 —— 轮到哪个号出手，自动切到对应标签（读页面标题，后台标签同样生效）",
                "· 多账号管理 —— 多渠道登录、备注、卡片双击登录、在线状态",
                "· 老板键 —— 一键全部静音并隐藏窗口，再按恢复",
                "· 智能声音控制 —— 多开只让当前标签发声，切到工作台保持原状态",
            };
            foreach (var f in feats)
            {
                var l = new Label
                {
                    Text = f,
                    ForeColor = Theme.TextDim,
                    Font = Theme.UiFont("Segoe UI", 9F),
                    Location = new Point(28, y),
                    Size = new Size(560, 20),
                };
                page.Controls.Add(l);
                y += 24;
            }
            y += 6;

            Title(page, "技术栈", ref y);
            var tech = new Label
            {
                Text = "C# / WinForms（自绘无边框界面） · CefSharp 87（Chromium 87 + PPAPI Flash 26）",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(28, y),
                Size = new Size(560, 20),
            };
            page.Controls.Add(tech);
            y += 30;

            var link = new LinkLabel
            {
                Text = AppInfo.RepoUrl,
                ForeColor = Theme.AccentHover,
                LinkColor = Theme.AccentHover,
                ActiveLinkColor = Theme.Accent,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(28, y),
                AutoSize = true,
            };
            link.LinkClicked += delegate
            {
                try { System.Diagnostics.Process.Start(AppInfo.RepoUrl); } catch { }
            };
            page.Controls.Add(link);
            y += 34;

            // 检查更新（Gitee 镜像 / GitHub API 级联，失败静默）
            var updBtn = new Button
            {
                Text = "检查更新",
                Size = new Size(110, 28),
                Location = new Point(28, y),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 9.5F),
                Cursor = Cursors.Hand,
            };
            updBtn.FlatAppearance.BorderSize = 0;
            page.Controls.Add(updBtn);

            var updResult = new Label
            {
                Text = "当前 v" + AppInfo.Version,
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(150, y + 5),
                AutoSize = true,
            };
            page.Controls.Add(updResult);
            y += 40;

            updBtn.Click += delegate
            {
                updBtn.Enabled = false;
                updResult.Text = "检查中…";
                UpdateCheck.CheckAsync(delegate (UpdateInfo r)
                {
                    try
                    {
                        BeginInvoke((Action)delegate
                        {
                            updBtn.Enabled = true;
                            if (!r.Checked)
                            {
                                updResult.Text = "检查失败（不影响使用，稍后再试）";
                                updResult.ForeColor = Theme.Err;
                                return;
                            }
                            if (r.HasNew)
                            {
                                updResult.Text = "发现新版本 v" + r.Latest + "，正在打开下载页…";
                                updResult.ForeColor = Theme.AccentHover;
                                try { System.Diagnostics.Process.Start(r.Url); } catch { }
                            }
                            else
                            {
                                updResult.Text = "已是最新版本 v" + r.Latest;
                                updResult.ForeColor = Theme.TextDim;
                            }
                        });
                    }
                    catch { }
                });
            };

            var disc = new Label
            {
                Text = "本软件为第三方非官方客户端，与游戏运营方无关；不含任何游戏资源，仅供学习与个人使用。" +
                       "使用第三方客户端存在账号风险，请自行评估。",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(28, y),
                Size = new Size(560, 40),
            };
            page.Controls.Add(disc);
            y += 48;

            // 隐藏选项（默认不可见）：连点上面的项目名 10 次出现；之前已启用过则直接可见
            _calcCheck = new DarkCheckBox
            {
                Text = "启用屏距计算工具（工具箱菜单中显示）",
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 10F),
                Location = new Point(28, y),
                AutoSize = true,
                Checked = _s.CalcEnabled,
            };
            _calcCheck.CheckedChanged += delegate { _s.CalcEnabled = _calcCheck.Checked; Persist(); };
            page.Controls.Add(_calcCheck);
            _calcCheck.Visible = _s.CalcEnabled;   // 加入 Controls 后会被改回可见，这里再压一次
        }

        void Title(Panel page, string text, ref int y)
        {
            var l = new Label
            {
                Text = text,
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9.5F, FontStyle.Bold),
                Location = new Point(28, y),
                AutoSize = true,
            };
            page.Controls.Add(l);
            y += 32;
        }

        void RowLabel(Panel page, string text, int y)
        {
            var l = new Label
            {
                Text = text,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 10F),
                Location = new Point(44, y + 2),
                AutoSize = true,
            };
            page.Controls.Add(l);
        }

        void Check(Panel page, string text, int y, bool value, Action<bool> onChange)
        {
            var c = new DarkCheckBox
            {
                Text = text,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 10F),
                Location = new Point(44, y),
                AutoSize = true,
                Checked = value,
            };
            c.CheckedChanged += delegate { onChange(c.Checked); };
            page.Controls.Add(c);
        }

        /// <summary>打开设置框：变更即时保存；关闭后由调用方统一应用(窗口模式/热键/静音)</summary>
        public static void ShowSettings(IWin32Window owner)
        {
            bool restart;
            using (var dlg = new SettingsDialog())
            {
                dlg.ShowDialog(owner);
                restart = dlg.RestartRequested;
            }
            // 对话框已经关闭、模态循环结束，再让主窗体重启（不在 Close 调用栈里直接退出）
            var mf = owner as MainForm;
            if (restart && mf != null)
            {
                try { mf.BeginInvoke((Action)mf.RestartAppNow); } catch { }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Panel))
                g.FillRectangle(b, Dpi.S(1), Dpi.S(1), Width - Dpi.S(2), Dpi.S(HeadH) - Dpi.S(1));
            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString("设置", Theme.GetFont("Segoe UI", 13F, FontStyle.Bold), b, Dpi.S(22), Dpi.S(15));
            using (var b = new SolidBrush(Theme.TextDim))
                g.DrawString(_cats[_selected], Theme.GetFont("Segoe UI", 10F), b, Dpi.S(NavW + 24), Dpi.S(22));

            using (var pen = new Pen(Theme.Border, 1))
            {
                // 标题下分隔线：只画在右侧内容区，不穿过标题
                g.DrawLine(pen, Dpi.S(NavW), Dpi.S(HeadH), Width - Dpi.S(1), Dpi.S(HeadH));
                // 左栏竖分隔线：从标题栏下方开始
                g.DrawLine(pen, Dpi.S(NavW), Dpi.S(HeadH), Dpi.S(NavW), Height - Dpi.S(1));
                // 整体外边框
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84 /*WM_NCHITTEST*/)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1)
                    m.Result = (IntPtr)2;
                return;
            }
            base.WndProc(ref m);
        }
    }
}
