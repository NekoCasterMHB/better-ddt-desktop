// 自动过回合工具：列出当前所有在线账号，每个账号一个独立开关。
// 开启后，该账号轮到出手时不切标签页，而是直接向它的页面发送一次 P 键。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    /// <summary>右侧工具面板里的一行账号</summary>
    public class PassEntry
    {
        public GamePanel Panel;
        public string Title;   // 备注优先，其次账号名
        public string Sub;     // 账号名（当标题就是账号时不显示）
        public Account Account; // 账号记录（有 2 级密码时显示快捷填写入口）
    }

    public class AutoPassPanel : Panel
    {
        public event EventHandler CloseRequested;

        /// <summary>由主窗体提供当前在线标签列表</summary>
        public Func<List<PassEntry>> Provider;

        readonly IconGlyphButton _closeBtn = new IconGlyphButton { Kind = Icons.Kind.Close };
        readonly CheckBox _autoOpen = new DarkCheckBox();

        /// <summary>顶部「启动时自动开启」勾选状态</summary>
        public bool AutoOpenOn
        {
            get { return _autoOpen.Checked; }
            set { _autoOpen.Checked = value; }
        }

        /// <summary>账号级开关变化（回合行为 / 自动准备）后回调主窗体刷新渲染策略</summary>
        public event EventHandler RoomAutoToggled;

        /// <summary>启动时自动打开本面板（写回设置）</summary>
        public event EventHandler AutoOpenChanged;
        readonly Panel _list = new Panel();
        readonly Label _empty = new Label();

        public AutoPassPanel()
        {
            BackColor = Theme.Panel;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            _closeBtn.Text = "\uE8BB";
            _closeBtn.Size = new Size(Dpi.S(30), Dpi.S(26));
            _closeBtn.ForeColor = Theme.TextDim;
            _closeBtn.BackColor = Theme.Panel;
            _closeBtn.FlatStyle = FlatStyle.Flat;
            _closeBtn.FlatAppearance.BorderSize = 0;
            _closeBtn.Cursor = Cursors.Hand;
            _closeBtn.Click += delegate { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); };

            _autoOpen.Text = "启动时自动开启多开助手";
            _autoOpen.ForeColor = Theme.TextDim;
            _autoOpen.Font = Theme.UiFont("Segoe UI", 8.5F);
            _autoOpen.AutoSize = true;
            _autoOpen.BackColor = Color.Transparent;
            _autoOpen.CheckedChanged += delegate
            {
                if (AutoOpenChanged != null) AutoOpenChanged(this, EventArgs.Empty);
            };
            Controls.Add(_autoOpen);
            _closeBtn.MouseEnter += delegate { _closeBtn.ForeColor = Theme.Err; };
            _closeBtn.MouseLeave += delegate { _closeBtn.ForeColor = Theme.TextDim; };
            // 关闭按钮已移到右侧选项卡 tab 上（×），面板内不再显示 _closeBtn.Visible = false;

            _list.BackColor = Theme.Panel;
            _list.AutoScroll = true;
            DarkControls.DarkenScrollbar(_list);
            _list.Location = new Point(0, Dpi.S(62));
            Controls.Add(_list);

            _empty.Text = "没有在线的账号";
            _empty.ForeColor = Theme.TextDim;
            _empty.Font = Theme.UiFont("Segoe UI", 9F);
            _empty.AutoSize = false;
            _empty.TextAlign = ContentAlignment.MiddleCenter;
            _empty.Visible = false;
            Controls.Add(_empty);
            _empty.BringToFront();   // Add 到末尾等于放在最底层，会被 _list 盖住
        }

        /// <summary>按主窗体当前的在线标签重建卡片列表（打开面板、增删标签、拖动换位时调用）</summary>
        public void RefreshTabs()
        {
            while (_list.Controls.Count > 0)
            {
                var c = _list.Controls[0];
                _list.Controls.RemoveAt(0);
                c.Dispose();
            }

            List<PassEntry> list = null;
            if (Provider != null)
            {
                try { list = Provider(); } catch { list = null; }
            }
            if (list == null) list = new List<PassEntry>();
            else PassRow.PruneUnlocked(list);   // 下线/关标签的账号重置「已解锁」

            // Dock=Top 是后加的在上，所以倒序添加
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var row = new PassRow(list[i]) { Dock = DockStyle.Top };
                // 开关变化要通知主窗体（房间托管需要据此启用定时器/保持后台渲染）
                row.Toggled += delegate { if (RoomAutoToggled != null) RoomAutoToggled(this, EventArgs.Empty); };
                _list.Controls.Add(row);
            }
            _empty.Visible = list.Count == 0;
            LayoutChildren();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        void LayoutChildren()
        {
            int h = Height;
            _closeBtn.Location = new Point(Width - Dpi.S(38), Dpi.S(7));
            _autoOpen.Location = new Point(Dpi.S(12), Dpi.S(8));
            _list.Bounds = new Rectangle(0, Dpi.S(36), Width, Math.Max(0, h - Dpi.S(36)));
            _empty.Bounds = new Rectangle(0, Dpi.S(36), Width, Math.Max(0, h - Dpi.S(36)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, 0, Dpi.S(34), Width, Dpi.S(34));
        }
    }

    /// <summary>一行账号卡片：名称/账号 → 自动准备勾选 → 回合开始时(下拉) → 倍速(下拉)</summary>
    class PassRow : Control
    {
        public readonly PassEntry Entry;
        public event EventHandler Toggled;

        readonly CheckBox _roomChk = new DarkCheckBox();
        readonly StyleTags _turn = new StyleTags();
        readonly SelectBox _speed = new SelectBox();
        SecondPassButton _secondBtn;

        // 本次运行内已成功发送过 2 级密码的账号（卡片重建后仍显示「已解锁」）
        static readonly HashSet<string> UnlockedAccounts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        static string AccountKey(PassEntry e)
        {
            return e == null || e.Account == null ? null : e.Account.Platform + "|" + e.Account.User;
        }

        /// <summary>只保留当前仍在线的账号的已解锁状态；卡片消失（关标签/下线）即重置</summary>
        internal static void PruneUnlocked(List<PassEntry> online)
        {
            var alive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (online != null)
            {
                foreach (var e in online)
                {
                    string k = AccountKey(e);
                    if (k != null) alive.Add(k);
                }
            }
            var dead = new List<string>();
            foreach (var k in UnlockedAccounts)
                if (!alive.Contains(k)) dead.Add(k);
            foreach (var k in dead) UnlockedAccounts.Remove(k);
        }
        static readonly double[] Speeds = { 1.0, 1.5, 2.0, 2.5, 3.0, 3.5, 4.0, 4.5, 5.0 };
        // 选项顺序固定，不能再用枚举值当下标（FollowGlobal 已移除）
        static readonly GamePanel.TurnBehavior[] TurnOptions =
        {
            GamePanel.TurnBehavior.SwitchTab,
            GamePanel.TurnBehavior.AutoPass,
            GamePanel.TurnBehavior.AutoBury,
        };

        bool _hot;

        public PassRow(PassEntry e)
        {
            Entry = e;
            Height = Dpi.S(150);
            BackColor = Theme.Panel;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            _roomChk.Text = "自动准备/开始";
            _roomChk.ForeColor = Theme.TextMain;
            _roomChk.Font = Theme.UiFont("Segoe UI", 8.5F);
            _roomChk.AutoSize = true;
            _roomChk.BackColor = Color.Transparent;
            _roomChk.Checked = e.Panel != null && e.Panel.RoomReadyAuto;
            _roomChk.CheckedChanged += delegate
            {
                if (Entry.Panel != null) Entry.Panel.RoomReadyAuto = _roomChk.Checked;
                if (Toggled != null) Toggled(this, EventArgs.Empty);
            };
            Controls.Add(_roomChk);

            // 回合开始时的动作：做成标签切换（比下拉更直观）
            _turn.BackColor = Theme.Card;
            _turn.ChipBack = Theme.Panel;
            // 旧配置里的「跟随全局」迁移为「切屏」：托管窗口打开后，行内选择即为最终行为
            var curBeh = e.Panel == null ? GamePanel.TurnBehavior.SwitchTab : e.Panel.Turn;
            if (curBeh == GamePanel.TurnBehavior.FollowGlobal || curBeh == GamePanel.TurnBehavior.None)
                curBeh = GamePanel.TurnBehavior.SwitchTab;
            if (e.Panel != null) e.Panel.Turn = curBeh;
            _turn.SetItems(new[] { "切屏", "自动 pass", "1+2 自埋" }, TurnLabel(curBeh));
            _turn.SelectedChanged += delegate
            {
                if (Entry.Panel != null && _turn.SelectedIndex >= 0 && _turn.SelectedIndex < TurnOptions.Length)
                    Entry.Panel.Turn = TurnOptions[_turn.SelectedIndex];
                if (Toggled != null) Toggled(this, EventArgs.Empty);
            };
            Controls.Add(_turn);

            var names = new string[Speeds.Length];
            for (int i = 0; i < Speeds.Length; i++) names[i] = Speeds[i].ToString("0.0") + "x";
            _speed.Items = names;
            double cur = e.Panel == null ? 1.0 : e.Panel.Speed;
            int si = 0;
            for (int i = 0; i < Speeds.Length; i++) if (Math.Abs(Speeds[i] - cur) < 0.01) { si = i; break; }
            _speed.SetSelected(si);
            _speed.Changed += delegate
            {
                if (Entry.Panel != null) SpeedEngine.SetSpeed(Entry.Panel, Speeds[_speed.SelectedIndex]);
                if (Toggled != null) Toggled(this, EventArgs.Empty);   // 让主窗体刷新标签角标
            };
            Controls.Add(_speed);

            if (e.Account != null && e.Account.HasSecondPass)
            {
                _secondBtn = new SecondPassButton();
                string key = AccountKey(e);
                if (key != null && UnlockedAccounts.Contains(key)) _secondBtn.SetUnlocked(true);
                _secondBtn.Click += delegate { FillSecondPass(); };
                Controls.Add(_secondBtn);
            }
        }

        /// <summary>把保存的 2 级密码发送到该账号游戏里的当前输入框并回车</summary>
        void FillSecondPass()
        {
            string pass = Entry.Account == null ? "" : Entry.Account.SecondPass;
            if (string.IsNullOrEmpty(pass))
            {
                MessageBox.Show(FindForm(),
                    "无法读取保存的 2 级密码（可能来自其他电脑/Windows 用户）。\n请重新编辑账号并填写 2 级密码。",
                    "2级密码");
                return;
            }
            var gp = Entry.Panel;
            if (gp == null)
            {
                MessageBox.Show(FindForm(), "该账号没有打开的游戏标签。", "2级密码");
                return;
            }

            // 二次确认：游戏里必须已经弹出 2 级密码框，且焦点不能在聊天框
            if (!ConfirmDialog.Ask(FindForm(), "发送前确认",
                "请确认游戏里已经弹出「2 级密码」输入框，并且输入框已获得焦点。\n" +
                "如果当前焦点在聊天框，密码会被发送到聊天框，导致密码泄露！\n\n" +
                "确定发送 2 级密码并回车吗？"))
                return;

            var btn = _secondBtn;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false;
                try { ok = gp.FillTextAndEnter(pass); } catch { }
                try
                {
                    if (!IsHandleCreated || IsDisposed) return;
                    BeginInvoke((Action)delegate
                    {
                        if (ok)
                        {
                            string key = AccountKey(Entry);
                            if (key != null) UnlockedAccounts.Add(key);
                            if (btn != null && !btn.IsDisposed) btn.SetUnlocked(true);
                        }
                        else
                        {
                            MessageBox.Show(FindForm(),
                                "发送失败。请先进入游戏的 2 级密码输入界面，点一下输入框再按按钮。",
                                "2级密码");
                        }
                    });
                }
                catch { }
            });
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, ClientRectangle);

            var card = new RectangleF(Dpi.S(6), Dpi.S(3), Width - Dpi.S(12), Height - Dpi.S(8));
            Theme.FillRounded(g, card, 6, _hot ? Theme.CardHover : Theme.Card);
            Theme.DrawRounded(g, card, 6, Theme.Border, 1f);

            var sf = Theme.SfEllipsis;
            var nameFont = Theme.GetFont("Segoe UI", 9.5F, FontStyle.Bold);
            using (var b = new SolidBrush(Theme.TextMain))
            {
                string title = Entry.Title ?? "";
                var sz = g.MeasureString(title, nameFont);
                float right = _secondBtn != null ? Width - Dpi.SF(96f) : Width - Dpi.SF(60f);
                float tw = Math.Min(sz.Width, Math.Max(Dpi.SF(30f), right - Dpi.SF(16f)));
                g.DrawString(title, nameFont, b, new RectangleF(Dpi.S(16), Dpi.S(8), tw, Dpi.S(18)), sf);
                if (!string.IsNullOrEmpty(Entry.Sub) && Entry.Sub != Entry.Title)
                {
                    float subX = Dpi.SF(16f) + tw + Dpi.SF(6f);
                    float subRight = _secondBtn != null ? Width - Dpi.SF(100f) : Width - Dpi.SF(30f);
                    using (var b2 = new SolidBrush(Theme.TextDim))
                        g.DrawString(Entry.Sub, Theme.GetFont("Segoe UI", 7.5F), b2,
                            new RectangleF(subX, Dpi.S(10), Math.Max(Dpi.SF(20f), subRight - subX), Dpi.S(16)), sf);
                }
            }

            // 标签
            using (var b = new SolidBrush(Theme.TextDim))
            {
                var fTiny = Theme.GetFont("Segoe UI", 8F);
                g.DrawString("回合开始时", fTiny, b, new RectangleF(Dpi.S(16), Dpi.S(62), Dpi.S(120), Dpi.S(16)), sf);
                g.DrawString("倍速", fTiny, b, new RectangleF(Dpi.S(16), Dpi.S(110), Dpi.S(30), Dpi.S(16)), sf);
            }
        }

        static string TurnLabel(GamePanel.TurnBehavior t)
        {
            switch (t)
            {
                case GamePanel.TurnBehavior.FollowGlobal: return "切屏";
                case GamePanel.TurnBehavior.AutoPass: return "自动 pass";
                case GamePanel.TurnBehavior.AutoBury: return "1+2 自埋";
                default: return "切屏";
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            _roomChk.Location = new Point(Dpi.S(14), Dpi.S(32));
            int tw = Math.Max(Dpi.S(40), Width - Dpi.S(32));
            _turn.Bounds = new Rectangle(Dpi.S(16), Dpi.S(78), tw, Math.Max(Dpi.S(22), _turn.Measure(tw)));
            _speed.Bounds = new Rectangle(Dpi.S(50), Dpi.S(108), Dpi.S(78), Dpi.S(24));
            if (_secondBtn != null)
                _secondBtn.SetBounds(Math.Max(Dpi.S(120), Width - Dpi.S(90)), Dpi.S(5), Dpi.S(82), Dpi.S(22));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = false; Invalidate(); }
    }

    /// <summary>带钥匙图标的「解锁2级」按钮；发送成功后变灰显示「已解锁」</summary>
    class SecondPassButton : Control
    {
        public string Caption = "解锁2级";
        bool _hot, _unlocked;

        public SecondPassButton()
        {
            Height = Dpi.S(22);
            BackColor = Theme.Panel;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public void SetUnlocked(bool on)
        {
            if (_unlocked == on) return;
            _unlocked = on;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Theme.FillRounded(g, r, 5, _hot ? Theme.CardHover : (_unlocked ? Theme.Panel : Theme.Card));
            Theme.DrawRounded(g, r, 5, Theme.Border, 1f);

            float sz = Dpi.SF(13);
            var icon = new RectangleF(Dpi.SF(5), (Height - sz) / 2f, sz, sz);
            Icons.Draw(g, Icons.Kind.Key, icon, _unlocked ? Theme.TextDim : Theme.AccentHover, 1f);

            using (var b = new SolidBrush(_unlocked ? Theme.TextDim : Theme.TextMain))
                g.DrawString(_unlocked ? "已解锁" : Caption, Theme.GetFont("Segoe UI", 8F), b,
                    new RectangleF(Dpi.SF(21), 0, Width - Dpi.SF(25), Height), Theme.SfEllipsisCenter);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hot = false; Invalidate(); }
    }

}
