// Boss 面板用的小部件与模态框：余量仪表盘 / 下单对话框 / 历史订单对话框
// 风格与应用中心一致：无边框深色、可拖动、Esc 关闭
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
            g.SmoothingMode = SmoothingMode.AntiAlias;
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

    /// <summary>下单对话框：频道 / 房间 / 密码 → 回调给面板真正下单</summary>
    public class BossOrderDialog : Form
    {
        readonly SelectBox _channel = new SelectBox();
        readonly TextBox _room = new DarkTextBox(), _pass = new DarkTextBox();
        readonly CheckBox _hasPass = new DarkCheckBox();
        readonly Label _hint = new Label(), _passCap = new Label(), _tip = new Label();
        readonly Button _okBtn = new Button();
        readonly Action<int, int, string> _submit;

        public BossOrderDialog(BossClient api, Action<int, int, string> submit, double price, double balance)
        {
            _submit = submit;
            Text = "下单";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(440, 330);
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            var closeBtn = new IconGlyphButton
            {
                Kind = Icons.Kind.Close,
                Location = new Point(ClientSize.Width - 44, 8),
                Size = new Size(32, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Panel,
                ForeColor = Theme.TextDim,
                Cursor = Cursors.Hand,
            };
            closeBtn.FlatAppearance.BorderSize = 0;
            closeBtn.Click += delegate { Close(); };
            closeBtn.MouseEnter += delegate { closeBtn.ForeColor = Theme.Err; };
            closeBtn.MouseLeave += delegate { closeBtn.ForeColor = Theme.TextDim; };
            Controls.Add(closeBtn);

            _hint.Text = "单价 " + price.ToString("0") + " 积分 · 余额 " + balance.ToString("0");
            _hint.ForeColor = Theme.TextDim;
            _hint.Font = Theme.UiFont("Segoe UI", 9F);
            _hint.SetBounds(24, 52, 390, 20);
            Controls.Add(_hint);

            AddLabel(this, "频道", 24, 86);
            _channel.SetBounds(80, 82, 80, 28);
            var items = new string[8];
            for (int i = 0; i < 8; i++) items[i] = (i + 1).ToString();
            _channel.Items = items;
            _channel.SetSelected(0);
            Controls.Add(_channel);

            AddLabel(this, "房间号", 190, 86);
            StyleBox(_room, this, 250, 82, 150);

            _hasPass.Text = "房间有密码";
            _hasPass.ForeColor = Theme.TextMain;
            _hasPass.Font = Theme.UiFont("Segoe UI", 9F);
            _hasPass.AutoSize = true;
            _hasPass.Location = new Point(24, 126);
            _hasPass.CheckedChanged += delegate { UpdatePassVisibility(); };
            Controls.Add(_hasPass);

            _passCap.Text = "房间密码";
            _passCap.ForeColor = Theme.TextDim;
            _passCap.Font = Theme.UiFont("Segoe UI", 9F);
            _passCap.AutoSize = true;
            _passCap.Location = new Point(24, 154);
            Controls.Add(_passCap);
            StyleBox(_pass, this, 24, 174, 376);
            _pass.UseSystemPasswordChar = true;

            MakeBtn(_okBtn, "提交订单", delegate { Submit(); });
            _okBtn.SetBounds(24, 216, 180, 44);
            _okBtn.BackColor = Theme.Accent;
            _okBtn.ForeColor = Color.White;
            _okBtn.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
            _okBtn.Font = Theme.UiFont("Segoe UI", 10F, FontStyle.Bold);
            Controls.Add(_okBtn);
            AcceptButton = _okBtn;

            _tip.Text = "提交后会真实扣积分并派号进房";
            _tip.ForeColor = Theme.TextDim;
            _tip.Font = Theme.UiFont("Segoe UI", 8.5F);
            _tip.AutoSize = true;
            _tip.Location = new Point(24, 272);
            Controls.Add(_tip);

            LoadPrefs();
            UpdatePassVisibility();
            Dpi.Layout(this, true);
        }

        void UpdatePassVisibility()
        {
            bool has = _hasPass.Checked;
            _passCap.Visible = has;
            _pass.Visible = has;
            _okBtn.Top = Dpi.S(has ? 216 : 158);
            _tip.Top = _okBtn.Top + Dpi.S(54);
        }

        void LoadPrefs()
        {
            int channel;
            int room;
            bool hasPass;
            string pass;
            BossOrderPrefs.Load(out channel, out room, out hasPass, out pass);
            _channel.SetSelected(Math.Max(0, Math.Min(7, channel - 1)));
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
            if (!int.TryParse(_room.Text.Trim(), out room) || room < 1 || room > 9999)
            {
                MessageBox.Show(this, "房间号要填 1~9999 的整数", "下单");
                return;
            }
            string pass = _pass.Text ?? "";
            if (!ConfirmDialog.Ask(this, "提交订单",
                "频道 " + channel + " · 房间 " + room + (pass.Length > 0 ? "（有密码）" : "") +
                "\n提交后会真实扣积分并派号进房，确定吗？"))
                return;

            SavePrefs();
            if (_submit != null) _submit(channel, room, pass);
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
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString("下单", Theme.GetFont("Segoe UI", 11.5F, FontStyle.Bold), b, Dpi.S(22), Dpi.S(14));
            using (var b = new SolidBrush(Color.FromArgb(190, 62, 62)))
                g.FillRectangle(b, 0, 0, Dpi.S(4), Height);
            using (var pen = new Pen(Theme.Border, 1))
            {
                g.DrawLine(pen, 0, Dpi.S(44), Width, Dpi.S(44));
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84)   // 只有空白区域当标题栏拖，控件保持可点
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
            b.Font = Theme.UiFont("Segoe UI", 9F);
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
                Font = Theme.UiFont("Segoe UI", 9F),
                AutoSize = true,
                Location = new Point(x, y),
            };
            parent.Controls.Add(l);
        }

        static void StyleBox(TextBox tb, Control parent, int x, int y, int w)
        {
            tb.Location = new Point(x, y);
            tb.Size = new Size(w, 28);
            tb.Font = Theme.UiFont("Segoe UI", 9.5F);
            tb.BackColor = Theme.Card;
            tb.ForeColor = Theme.TextMain;
            parent.Controls.Add(tb);
        }
    }

    /// <summary>历史订单对话框：打开即拉最近 20 条，可刷新</summary>
    public class BossHistoryDialog : Form
    {
        readonly BossClient _api;
        readonly Panel _list = new Panel();
        readonly Label _empty = new Label();
        readonly Label _status = new Label();

        public BossHistoryDialog(BossClient api)
        {
            _api = api;
            Text = "历史订单";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(620, 460);
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            _list.SetBounds(16, 78, ClientSize.Width - 32, 320);
            _list.BackColor = Theme.Panel;
            _list.AutoScroll = true;
            DarkControls.DarkenScrollbar(_list);
            Controls.Add(_list);

            _empty.Text = "还没有订单";
            _empty.ForeColor = Theme.TextDim;
            _empty.Font = Theme.UiFont("Segoe UI", 9F);
            _empty.TextAlign = ContentAlignment.MiddleCenter;
            _empty.SetBounds(16, 78, ClientSize.Width - 32, 320);
            _empty.Visible = false;
            Controls.Add(_empty);

            _status.ForeColor = Theme.TextDim;
            _status.Font = Theme.UiFont("Segoe UI", 8.5F);
            _status.SetBounds(16, 52, 400, 18);
            Controls.Add(_status);

            var refresh = new Button
            {
                Text = "刷新",
                Size = new Size(80, 30),
                Location = new Point(ClientSize.Width - 188, 404),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 9.5F),
                Cursor = Cursors.Hand,
            };
            refresh.FlatAppearance.BorderSize = 0;
            refresh.Click += delegate { Load(); };
            Controls.Add(refresh);

            var close = new Button
            {
                Text = "关闭",
                Size = new Size(80, 30),
                Location = new Point(ClientSize.Width - 100, 404),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 9.5F),
                Cursor = Cursors.Hand,
            };
            close.FlatAppearance.BorderSize = 0;
            close.Click += delegate { Close(); };
            Controls.Add(close);
            CancelButton = close;
            Dpi.Layout(this, true);

            Load();
        }

        void Load()
        {
            _status.Text = "加载中…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var orders = _api.ListOrders();
                    Ui(delegate { Render(orders); });
                }
                catch (Exception ex)
                {
                    Ui(delegate { _status.Text = "加载失败：" + ex.Message; });
                }
            });
        }

        void Render(List<Dictionary<string, object>> orders)
        {
            foreach (Control c in _list.Controls) c.Dispose();
            _list.Controls.Clear();
            int y = 0;
            int w = Math.Max(Dpi.S(120), _list.ClientSize.Width - Dpi.S(12));
            foreach (var o in orders)
            {
                var row = new Label
                {
                    Text = Line(o),
                    ForeColor = StatusColor(BossClient.StrOf(o, "status")),
                    Font = Theme.UiFont("Segoe UI", 9F),
                    AutoSize = false,
                    Location = new Point(Dpi.S(4), y),
                    Size = new Size(w, Dpi.S(22)),
                };
                _list.Controls.Add(row);
                y += Dpi.S(24);
            }
            _empty.Visible = orders.Count == 0;
            if (_empty.Visible) _empty.BringToFront();
            _status.Text = "最近 " + orders.Count + " 条";
        }

        static string Line(Dictionary<string, object> o)
        {
            string time = BossClient.StrOf(o, "created_at") ?? "";
            if (time.Length >= 16) time = time.Substring(5, 11).Replace("T", " ");
            string dungeon = DungeonOf(o);
            return string.Format("{0}   {1}区-{2}   {3}{4}",
                time,
                BossClient.NumOf(o, "channel_no", 0).ToString("0"),
                BossClient.NumOf(o, "room_no", 0).ToString("0"),
                StatusText(BossClient.StrOf(o, "status")),
                string.IsNullOrEmpty(dungeon) ? "" : "   " + dungeon);
        }

        static string DungeonOf(Dictionary<string, object> o)
        {
            var pd = BossClient.ObjOf(o, "protocol_dungeon");
            if (pd != null)
            {
                string name = BossClient.StrOf(pd, "dungeon_name");
                string diff = BossClient.StrOf(pd, "difficulty");
                if (!string.IsNullOrEmpty(name)) return string.IsNullOrEmpty(diff) ? name : name + " " + diff;
            }
            string d1 = BossClient.StrOf(o, "dungeon_name");
            if (!string.IsNullOrEmpty(d1)) return d1;
            return BossClient.StrOf(o, "success_dungeon_name") ?? "";
        }

        static string StatusText(string s)
        {
            switch (s)
            {
                case "creating": return "处理中";
                case "pending": return "待执行";
                case "claimed": return "已领取";
                case "running": return "执行中";
                case "manual_review": return "待确认";
                case "succeeded": return "已成功";
                case "failed": return "失败";
                case "cancelled": return "已取消";
                case "system_error": return "系统错误";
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
                g.DrawString("历史订单", Theme.GetFont("Segoe UI", 11.5F, FontStyle.Bold), b, Dpi.S(22), Dpi.S(14));
            using (var b = new SolidBrush(Color.FromArgb(190, 62, 62)))
                g.FillRectangle(b, 0, 0, Dpi.S(4), Height);
            using (var pen = new Pen(Theme.Border, 1))
            {
                g.DrawLine(pen, 0, Dpi.S(44), Width, Dpi.S(44));
                g.DrawLine(pen, 0, ClientSize.Height - Dpi.S(46), Width, ClientSize.Height - Dpi.S(46));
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

    /// <summary>下单框的 频道/房间号/密码 记忆（Dataoss_order.txt，明文）</summary>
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
            if (channel < 1 || channel > 8) channel = 1;
            if (room < 0 || room > 9999) room = 0;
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
