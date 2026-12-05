// Boss 下单 / 历史订单 模态框（开放接口 v1）
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace DDTDesktop
{
    /// <summary>余量进度条仪表盘：0~1 比例 + 颜色</summary>
    public class SupplyGauge : Control
    {
        double _ratio;
        Color _color = Theme.TextDim;

        public SupplyGauge()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
        }

        public void Set(double ratio, Color color)
        {
            _ratio = Math.Max(0, Math.Min(1, ratio));
            _color = color;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var bg = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Theme.FillRounded(g, bg, Height / 2f, Theme.Card);
            if (_ratio > 0)
            {
                float w = Math.Max(Height, (float)(Width * _ratio));
                var fg = new RectangleF(0.5f, 0.5f, w - 1, Height - 1);
                Theme.FillRounded(g, fg, Height / 2f, _color);
            }
            Theme.DrawRounded(g, bg, Height / 2f, Theme.Border, 1f);
        }
    }

    /// <summary>下单前的账户/库存快照：决定走平台单还是代售单，以及按钮提示</summary>
    public class BossOrderOptions
    {
        public bool ConsignmentMode;      // true = 平台暂停接单、走代售履约
        public long ConsignmentPrice;     // 代售实时最低价（ConsignmentMode 时 > 0）
        public double AvailablePoints;    // points.available
        public double PaidAvailable;      // points.paid_available（代售只能用这部分）
        public double BasePrice;          // pricing.base_price
        public double EstimatedPrice;     // pricing.estimated_price
    }

    /// <summary>下单对话框：频道 1~3 / 房间号 / 可选密码 → 回调给面板真正下单</summary>
    public class BossOrderDialog : Form
    {
        readonly SelectBox _channel = new SelectBox();
        readonly TextBox _room = new TextBox(), _pass = new TextBox();
        readonly CheckBox _hasPass = new CheckBox();
        readonly Label _hint = new Label(), _passCap = new Label(), _tip = new Label(), _mode = new Label();
        readonly Button _okBtn = new Button();
        readonly Action<int, int, string, bool> _submit;
        readonly BossOrderOptions _opt;

        public BossOrderDialog(BossClient api, string zoneLabel, BossOrderOptions opt,
                               Action<int, int, string, bool> submit)
        {
            _submit = submit;
            _opt = opt ?? new BossOrderOptions();
            Text = "下单";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(440, 350);
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            var closeBtn = new Button
            {
                Text = "\uE8BB",
                Location = new Point(ClientSize.Width - 44, 8),
                Size = new Size(32, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Panel,
                ForeColor = Theme.TextDim,
                Font = new Font("Segoe MDL2 Assets", 10F),
                Cursor = Cursors.Hand,
            };
            closeBtn.FlatAppearance.BorderSize = 0;
            closeBtn.Click += delegate { Close(); };
            closeBtn.MouseEnter += delegate { closeBtn.ForeColor = Theme.Err; };
            closeBtn.MouseLeave += delegate { closeBtn.ForeColor = Theme.TextDim; };
            Controls.Add(closeBtn);

            _hint.Text = "目标区服：" + zoneLabel;
            _hint.ForeColor = Theme.TextDim;
            _hint.Font = new Font("Segoe UI", 9F);
            _hint.SetBounds(24, 52, 390, 20);
            Controls.Add(_hint);

            _mode.ForeColor = _opt.ConsignmentMode ? Color.FromArgb(230, 170, 80) : Theme.TextDim;
            _mode.Font = new Font("Segoe UI", 8.5F, _opt.ConsignmentMode ? FontStyle.Bold : FontStyle.Regular);
            _mode.SetBounds(24, 74, 390, 38);
            if (_opt.ConsignmentMode)
                _mode.Text = "代售履约：当前每单 " + _opt.ConsignmentPrice + " 积分\n" +
                             "仅限充值/寄售付费积分，当前付费积分 " + _opt.PaidAvailable.ToString("0");
            else
                _mode.Text = "平台第一方：预估实扣 " + _opt.EstimatedPrice.ToString("0") +
                             " 分（按 " + _opt.BasePrice.ToString("0") + " 分预占）";
            Controls.Add(_mode);

            AddLabel(this, "频道（1~3）", 24, 118);
            _channel.SetBounds(126, 114, 80, 28);
            _channel.Items = new[] { "1", "2", "3" };
            _channel.SetSelected(0);
            Controls.Add(_channel);

            AddLabel(this, "房间号", 232, 118);
            StyleBox(_room, this, 292, 114, 108);

            _hasPass.Text = "房间有密码";
            _hasPass.ForeColor = Theme.TextMain;
            _hasPass.Font = new Font("Segoe UI", 9F);
            _hasPass.AutoSize = true;
            _hasPass.Location = new Point(24, 156);
            _hasPass.CheckedChanged += delegate { UpdatePassVisibility(); };
            Controls.Add(_hasPass);

            _passCap.Text = "房间密码";
            _passCap.ForeColor = Theme.TextDim;
            _passCap.Font = new Font("Segoe UI", 9F);
            _passCap.AutoSize = true;
            _passCap.Location = new Point(24, 184);
            Controls.Add(_passCap);
            StyleBox(_pass, this, 24, 204, 376);
            _pass.UseSystemPasswordChar = true;

            MakeBtn(_okBtn, _opt.ConsignmentMode ? "确认付费积分下单" : "提交订单", delegate { Submit(); });
            _okBtn.SetBounds(24, 246, 200, 44);
            _okBtn.BackColor = Theme.Accent;
            _okBtn.ForeColor = Color.White;
            _okBtn.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
            _okBtn.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            Controls.Add(_okBtn);
            AcceptButton = _okBtn;

            _tip.Text = "Boss 号进房后请在游戏内把房主移交给它";
            _tip.ForeColor = Theme.TextDim;
            _tip.Font = new Font("Segoe UI", 8.5F);
            _tip.AutoSize = true;
            _tip.Location = new Point(24, 300);
            Controls.Add(_tip);

            LoadPrefs();
            UpdatePassVisibility();
        }

        void UpdatePassVisibility()
        {
            bool has = _hasPass.Checked;
            _passCap.Visible = has;
            _pass.Visible = has;
            _okBtn.Top = has ? 246 : 188;
            _okBtn.Left = Math.Max(24, (ClientSize.Width - _okBtn.Width) / 2);   // 始终水平居中
            _tip.Top = _okBtn.Top + 54;
        }

        void LoadPrefs()
        {
            int channel, room;
            bool hasPass;
            string pass;
            BossOrderPrefs.Load(out channel, out room, out hasPass, out pass);
            _channel.SetSelected(Math.Max(0, Math.Min(2, channel - 1)));
            if (room > 0) _room.Text = room.ToString();
            _hasPass.Checked = hasPass;
            _pass.Text = pass ?? "";
        }

        void SavePrefs()
        {
            int room;
            int.TryParse(_room.Text.Trim(), out room);
            BossOrderPrefs.Save(_channel.SelectedIndex + 1, room, _hasPass.Checked, _pass.Text ?? "");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SavePrefs();
            base.OnFormClosing(e);
        }

        void Submit()
        {
            int channel = _channel.SelectedIndex + 1;
            int room;
            if (!int.TryParse(_room.Text.Trim(), out room) || room <= 0)
            {
                MessageBox.Show(this, "房间号要填正整数", "下单");
                return;
            }
            string pass = _hasPass.Checked ? (_pass.Text ?? "") : "";

            string modeText;
            if (_opt.ConsignmentMode)
            {
                if (_opt.PaidAvailable < _opt.ConsignmentPrice)
                {
                    MessageBox.Show(this,
                        "代售单只能使用充值/寄售付费积分。\n当前付费积分 " + _opt.PaidAvailable.ToString("0") +
                        "，代售最低 " + _opt.ConsignmentPrice + " 分。\n请先去充值或从其他区转入积分。",
                        "付费积分不足");
                    return;
                }
                modeText = "代售履约（" + _opt.ConsignmentPrice + " 分，仅付费积分）";
            }
            else
                modeText = "平台第一方（预估实扣 " + _opt.EstimatedPrice.ToString("0") + " 分）";

            if (!ConfirmDialog.Ask(this, "提交订单",
                "频道 " + channel + " · 房间 " + room + (pass.Length > 0 ? "（有密码）" : "") +
                "\n履约方式：" + modeText +
                "\n提交后会按当前单价预占积分，确定吗？"))
                return;

            SavePrefs();
            if (_submit != null) _submit(channel, room, pass, _opt.ConsignmentMode);
            Close();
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
            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString(_opt.ConsignmentMode ? "付费积分下单" : "下单",
                    new Font("Segoe UI", 11.5F, FontStyle.Bold), b, 22, 14);
            using (var b = new SolidBrush(Theme.Accent))
                g.FillRectangle(b, 0, 0, 4, Height);
            using (var pen = new Pen(Theme.Border, 1))
            {
                g.DrawLine(pen, 0, 44, Width, 44);
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1) m.Result = (IntPtr)2;
                return;
            }
            base.WndProc(ref m);
        }

        static void MakeBtn(Button b, string text, EventHandler click)
        {
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Theme.Card;
            b.ForeColor = Theme.TextMain;
            b.Font = new Font("Segoe UI", 9F);
            b.Cursor = Cursors.Hand;
            b.FlatAppearance.BorderSize = 0;
            b.Click += click;
        }

        static void AddLabel(Control parent, string text, int x, int y)
        {
            var l = new Label
            {
                Text = text,
                ForeColor = Theme.TextDim,
                Font = new Font("Segoe UI", 9F),
                AutoSize = true,
                Location = new Point(x, y),
            };
            parent.Controls.Add(l);
        }

        static void StyleBox(TextBox tb, Control parent, int x, int y, int w)
        {
            tb.Location = new Point(x, y);
            tb.Size = new Size(w, 28);
            tb.Font = new Font("Segoe UI", 9.5F);
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.BackColor = Theme.Card;
            tb.ForeColor = Theme.TextMain;
            parent.Controls.Add(tb);
        }
    }

    /// <summary>
    /// 积分不足 / 代售仅付费积分时的闭环引导：两个明确出口（官网充值、官网 0 手续费跨区转积分），
    /// 登录器内不做任何支付或转账表单。
    /// </summary>
    public class BossTopUpDialog : Form
    {
        public static void Ask(IWin32Window owner, string title, string message,
                               string rechargeUrl, string transferUrl)
        {
            using (var dlg = new BossTopUpDialog(title, message, rechargeUrl, transferUrl))
                dlg.ShowDialog(owner);
        }

        BossTopUpDialog(string title, string message, string rechargeUrl, string transferUrl)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(430, 230);
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            var msg = new Label
            {
                Text = message,
                ForeColor = Theme.TextMain,
                Font = new Font("Segoe UI", 9.5F),
                AutoSize = false,
                Location = new Point(24, 58),
                Size = new Size(382, 92),
            };
            Controls.Add(msg);

            MakeBtn(this, "去充值", 24, 162, 120, 38, Theme.Accent, Color.White,
                delegate { Open(rechargeUrl); Close(); });
            MakeBtn(this, "跨区转积分", 154, 162, 140, 38, Theme.Card, Theme.TextMain,
                delegate { Open(transferUrl); Close(); });

            var closeBtn = new Button
            {
                Text = "关闭",
                Size = new Size(80, 38),
                Location = new Point(310, 162),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                Font = new Font("Segoe UI", 9.5F),
                Cursor = Cursors.Hand,
            };
            closeBtn.FlatAppearance.BorderSize = 0;
            closeBtn.Click += delegate { Close(); };
            Controls.Add(closeBtn);
            CancelButton = closeBtn;
        }

        static void Open(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }

        static void MakeBtn(Control parent, string text, int x, int y, int w, int h,
                            Color back, Color fore, EventHandler click)
        {
            var b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = fore,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += click;
            parent.Controls.Add(b);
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
            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString(Text, new Font("Segoe UI", 11.5F, FontStyle.Bold), b, 22, 14);
            using (var b = new SolidBrush(Theme.Accent))
                g.FillRectangle(b, 0, 0, 4, Height);
            using (var pen = new Pen(Theme.Border, 1))
            {
                g.DrawLine(pen, 0, 44, Width, 44);
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1) m.Result = (IntPtr)2;
                return;
            }
            base.WndProc(ref m);
        }
    }

    /// <summary>历史订单：分页展示当前区服记录</summary>
    public class BossHistoryDialog : Form
    {
        readonly BossClient _api;
        readonly Panel _list = new Panel();
        readonly Label _empty = new Label(), _status = new Label();
        readonly Button _prev = new Button(), _next = new Button();
        int _offset;
        int _total;
        const int PageSize = 20;

        public BossHistoryDialog(BossClient api)
        {
            _api = api;
            Text = "历史订单";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(640, 480);
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            _list.SetBounds(16, 78, ClientSize.Width - 32, 330);
            _list.BackColor = Theme.Panel;
            _list.AutoScroll = true;
            Controls.Add(_list);

            _empty.Text = "还没有订单";
            _empty.ForeColor = Theme.TextDim;
            _empty.Font = new Font("Segoe UI", 9F);
            _empty.TextAlign = ContentAlignment.MiddleCenter;
            _empty.SetBounds(16, 78, ClientSize.Width - 32, 330);
            _empty.Visible = false;
            Controls.Add(_empty);

            _status.ForeColor = Theme.TextDim;
            _status.Font = new Font("Segoe UI", 8.5F);
            _status.SetBounds(16, 52, 500, 18);
            Controls.Add(_status);

            MakeBtn(_prev, "上一页", delegate { if (_offset > 0) { _offset = Math.Max(0, _offset - PageSize); Load(); } });
            _prev.SetBounds(ClientSize.Width - 268, 416, 76, 30);
            Controls.Add(_prev);

            MakeBtn(_next, "下一页", delegate { if (_offset + PageSize < _total) { _offset += PageSize; Load(); } });
            _next.SetBounds(ClientSize.Width - 184, 416, 76, 30);
            Controls.Add(_next);

            var close = new Button
            {
                Text = "关闭",
                Size = new Size(80, 30),
                Location = new Point(ClientSize.Width - 100, 416),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                Font = new Font("Segoe UI", 9.5F),
                Cursor = Cursors.Hand,
            };
            close.FlatAppearance.BorderSize = 0;
            close.Click += delegate { Close(); };
            Controls.Add(close);
            CancelButton = close;

            Load();
        }

        void Load()
        {
            _status.Text = "加载中…";
            int offset = _offset;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var d = _api.ListOrders(PageSize, offset);
                    Ui(delegate { Render(d, offset); });
                }
                catch (Exception ex)
                {
                    Ui(delegate { _status.Text = "加载失败：" + ex.Message; });
                }
            });
        }

        void Render(Dictionary<string, object> d, int offset)
        {
            foreach (Control c in _list.Controls) c.Dispose();
            _list.Controls.Clear();

            _total = (int)BossClient.Num(d, "total", 0);
            var arr = BossClient.Arr(d, "items") ?? new object[0];
            int y = 0;
            int w = Math.Max(160, _list.ClientSize.Width - 12);
            foreach (var o in arr)
            {
                var item = o as Dictionary<string, object>;
                if (item == null) continue;
                var row = new Label
                {
                    Text = Line(item),
                    ForeColor = StatusColor(BossClient.Str(item, "status")),
                    Font = new Font("Segoe UI", 9F),
                    AutoSize = false,
                    Location = new Point(4, y),
                    Size = new Size(w, 22),
                };
                _list.Controls.Add(row);
                y += 24;
            }
            _empty.Visible = arr.Length == 0;
            if (_empty.Visible) _empty.BringToFront();

            int from = _total == 0 ? 0 : offset + 1;
            int to = Math.Min(offset + PageSize, _total);
            _status.Text = "共 " + _total + " 条" + (_total > 0 ? "（" + from + "~" + to + "）" : "");
            _prev.Enabled = offset > 0;
            _next.Enabled = offset + PageSize < _total;
        }

        static string Line(Dictionary<string, object> o)
        {
            string time = BossClient.Str(o, "created_at") ?? "";
            if (time.Length >= 16) time = time.Substring(5, 11).Replace("T", " ");
            string dungeon = DungeonOf(o);
            double settled = BossClient.Num(o, "settled_points", 0);
            string failure = BossClient.Str(o, "failure_message") ?? "";
            return string.Format("{0}   {1}区-{2}   {3}{4}{5}   {6} · {7}",
                time,
                BossClient.Num(o, "channel", 0).ToString("0"),
                BossClient.Num(o, "room_no", 0).ToString("0"),
                StatusText(BossClient.Str(o, "status")),
                settled > 0 ? "  -" + settled.ToString("0") + "分" : "",
                string.IsNullOrEmpty(dungeon) ? "" : "  " + dungeon,
                SourceText(o),
                EntryText(BossClient.Str(o, "entry_channel")) +
                (failure.Length > 0 ? "（" + failure + "）" : ""));
        }

        /// <summary>履约来源：platform 平台 / consignment 代售（带单价）</summary>
        static string SourceText(Dictionary<string, object> o)
        {
            string src = BossClient.Str(o, "fulfillment_source") ?? "platform";
            if (src == "consignment")
            {
                double price = BossClient.Num(o, "consignment_price", 0);
                return price > 0 ? "代售 " + price.ToString("0") + "分" : "代售";
            }
            return "平台";
        }

        /// <summary>下单来源渠道</summary>
        static string EntryText(string ch)
        {
            switch (ch)
            {
                case "launcher": return "登录器";
                case "web": return "网页";
                case "qq_bot": return "QQ群";
                case "game_chat": return "游戏内";
                default: return string.IsNullOrEmpty(ch) ? "未知" : ch;
            }
        }

        static string DungeonOf(Dictionary<string, object> o)
        {
            string name = BossClient.Str(o, "dungeon_name");
            string diff = BossClient.Str(o, "difficulty");
            if (string.IsNullOrEmpty(name)) return "";
            return string.IsNullOrEmpty(diff) ? name : name + " " + diff;
        }

        static string StatusText(string s)
        {
            switch (s)
            {
                case "creating": return "处理中";
                case "pending": return "待分配";
                case "claimed": return "已接单";
                case "running": return "执行中";
                case "succeeded": return "已成功";
                case "failed": return "失败";
                case "cancelled": return "已取消";
                case "system_error": return "系统错误";
                case "manual_review": return "待确认";
                default: return string.IsNullOrEmpty(s) ? "未知" : s;
            }
        }

        static Color StatusColor(string s)
        {
            if (s == "succeeded") return Theme.Ok;
            if (s == "failed" || s == "system_error") return Theme.Err;
            if (s == "cancelled") return Theme.TextDim;
            return Theme.TextMain;
        }

        void Ui(Action a)
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired) BeginInvoke(a);
                else a();
            }
            catch { }
        }

        static void MakeBtn(Button b, string text, EventHandler click)
        {
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Theme.Card;
            b.ForeColor = Theme.TextMain;
            b.Font = new Font("Segoe UI", 9F);
            b.Cursor = Cursors.Hand;
            b.FlatAppearance.BorderSize = 0;
            b.Click += click;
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
            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString("历史订单", new Font("Segoe UI", 11.5F, FontStyle.Bold), b, 22, 14);
            using (var b = new SolidBrush(Theme.Accent))
                g.FillRectangle(b, 0, 0, 4, Height);
            using (var pen = new Pen(Theme.Border, 1))
            {
                g.DrawLine(pen, 0, 44, Width, 44);
                g.DrawLine(pen, 0, ClientSize.Height - 46, Width, ClientSize.Height - 46);
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1) m.Result = (IntPtr)2;
                return;
            }
            base.WndProc(ref m);
        }
    }

    /// <summary>下单框的 频道/房间号/密码 记忆（Data\boss_order.txt，明文）</summary>
    static class BossOrderPrefs
    {
        static string FilePath { get { return Paths.Data("boss_order.txt"); } }

        public static void Load(out int channel, out int room, out bool hasPass, out string pass)
        {
            channel = 1; room = 0; hasPass = false; pass = "";
            try
            {
                if (!System.IO.File.Exists(FilePath)) return;
                var lines = System.IO.File.ReadAllLines(FilePath);
                if (lines.Length > 0) int.TryParse(lines[0].Trim(), out channel);
                if (lines.Length > 1) int.TryParse(lines[1].Trim(), out room);
                if (lines.Length > 2) hasPass = lines[2].Trim() == "1";
                if (lines.Length > 3) pass = lines[3];
            }
            catch { }
            if (channel < 1 || channel > 3) channel = 1;
            if (room < 0) room = 0;
        }

        public static void Save(int channel, int room, bool hasPass, string pass)
        {
            try
            {
                System.IO.File.WriteAllLines(FilePath, new[]
                {
                    channel.ToString(),
                    room.ToString(),
                    hasPass ? "1" : "0",
                    pass ?? "",
                });
            }
            catch { }
        }
    }
}
