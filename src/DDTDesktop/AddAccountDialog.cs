// 添加/编辑账号：两步向导
//   第一步：选渠道 + 账号 + 密码 →「检测账号有效性」（后台走真实登录协议校验）
//   第二步：选区服 + 填备注 → 保存
// 编辑已有账号时直接进第二步，可点「上一步」回去改账号密码并重新检测。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class AddAccountDialog : Form
    {
        // 与原版登录器一致的渠道列表
        static readonly string[] Platforms = { "7road", "7road经典", "4399", "7k7k" };

        readonly ComboBox _platBox = new DarkComboBox();
        readonly TextBox _userBox = new DarkTextBox();
        readonly TextBox _passBox = new DarkTextBox();
        readonly ComboBox _serverBox = new DarkComboBox();
        readonly TextBox _noteBox = new DarkTextBox();
        readonly IconGlyphButton _passEye = new IconGlyphButton { Kind = Icons.Kind.Eye };
        readonly Button _checkBtn = new Button();
        readonly Label _status = new Label();      // 第一步：检测结果
        readonly Label _errLabel = new Label();    // 第二步：保存校验
        readonly Panel _step1 = new Panel();
        readonly Panel _step2 = new Panel();
        readonly Button _nextBtn = new Button();   // 第二步：上一步
        readonly Button _saveBtn = new Button();
        readonly Label _stepTip = new Label();

        readonly string _title;
        Account _result;
        bool _passwordVisible;
        int _fieldH;

        // 统一排版：标签列 + 输入列严格对齐
        const int LabelX = 28;
        const int FieldX = 124;
        const int FieldW = 336;
        const int FirstRowY = 66;

        AddAccountDialog(string title, Account existing, string defaultPlatform)
        {
            _title = title;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;

            var fieldFont = new Font("Segoe UI", 11F);
            foreach (var c in new Control[] { _platBox, _userBox, _passBox, _serverBox, _noteBox })
                c.Font = fieldFont;

            _fieldH = Math.Max(_platBox.Height,
                        Math.Max(_userBox.Height, Math.Max(_passBox.Height, _noteBox.Height))) + 12;

            int step = _fieldH + 10;
            int footerH = 70;
            int errH = 26;
            ClientSize = new Size(488, FirstRowY + 5 * step + errH + footerH);

            // ---------- 第一步：账号 ----------
            _step1.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
            _step1.BackColor = Theme.Panel;
            _step1.Paint += delegate (object s1, PaintEventArgs pe) { PaintHeader(pe, "第 1 步 / 2 · 填写账号并验证"); };
            Controls.Add(_step1);

            int y = FirstRowY;

            AddLabel(_step1, "渠道", y);
            _platBox.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (var p in Platforms) _platBox.Items.Add(p);
            PlaceField(_step1, _platBox, y);
            y += step;

            AddLabel(_step1, "账号", y);
            PlaceField(_step1, _userBox, y);
            y += step;

            AddLabel(_step1, "密码", y);
            _passBox.UseSystemPasswordChar = true;
            PlaceField(_step1, _passBox, y);
            _passEye.SetBounds(FieldX + FieldW - 30, _passBox.Top + (_passBox.Height - 22) / 2, 24, 22);
            _passEye.FlatStyle = FlatStyle.Flat;
            _passEye.FlatAppearance.BorderSize = 0;
            _passEye.FlatAppearance.MouseOverBackColor = Theme.CardHover;
            _passEye.BackColor = Theme.Card;
            _passEye.ForeColor = Theme.TextDim;
            _passEye.Cursor = Cursors.Hand;
            _passEye.Click += delegate { TogglePassword(); };
            _step1.Controls.Add(_passEye);
            _passEye.BringToFront();
            y += step;

            _checkBtn.Text = "检测账号有效性";
            _checkBtn.Size = new Size(160, 38);
            _checkBtn.Location = new Point(FieldX, y - 2);
            _checkBtn.FlatStyle = FlatStyle.Flat;
            _checkBtn.FlatAppearance.BorderSize = 0;
            _checkBtn.BackColor = Theme.Accent;
            _checkBtn.ForeColor = Color.White;
            _checkBtn.Font = new Font("Segoe UI", 10.5F, FontStyle.Bold);
            _checkBtn.Cursor = Cursors.Hand;
            _checkBtn.Click += delegate { CheckAccount(); };
            _step1.Controls.Add(_checkBtn);

            _status.SetBounds(LabelX, y + 42, FieldX + FieldW - LabelX, 48);
            _status.ForeColor = Theme.TextDim;
            _status.Font = new Font("Segoe UI", 9.5F);
            _status.Text = "填好账号密码后点左侧按钮，向该渠道真实登录验证一次。";
            _step1.Controls.Add(_status);

            var cancel = MakeButton("取消", Theme.Card, Theme.TextMain, 11F, false);
            cancel.Location = new Point(ClientSize.Width - 344, ClientSize.Height - 56);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            _step1.Controls.Add(cancel);

            // ---------- 第二步：区服 + 备注 ----------
            _step2.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
            _step2.BackColor = Theme.Panel;
            _step2.Visible = false;
            _step2.Paint += delegate (object s2, PaintEventArgs pe) { PaintHeader(pe, "第 2 步 / 2 · 选择区服与备注"); };
            Controls.Add(_step2);

            y = FirstRowY;

            AddLabel(_step2, "区服", y);
            _serverBox.DropDownStyle = ComboBoxStyle.DropDown;   // 可下拉选 1-10 区，也可直接填 ID
            _serverBox.MaxLength = 20;
            foreach (var n in Servers.Names) _serverBox.Items.Add(n);
            PlaceField(_step2, _serverBox, y);
            y += step;

            AddLabel(_step2, "备注", y);
            _noteBox.MaxLength = 30;
            PlaceField(_step2, _noteBox, y);

            _stepTip.SetBounds(LabelX, y + _fieldH + 14, FieldX + FieldW - LabelX, 44);
            _stepTip.ForeColor = Theme.TextDim;
            _stepTip.Font = new Font("Segoe UI", 9F);
            _stepTip.Text = "区服可选下拉里的 1-10 区，也可直接填服务器 ID（如 100001）。";
            _step2.Controls.Add(_stepTip);

            _errLabel.SetBounds(LabelX, y + _fieldH + 56, FieldX + FieldW - LabelX, errH);
            _errLabel.ForeColor = Theme.Err;
            _errLabel.Font = new Font("Segoe UI", 10F);
            _step2.Controls.Add(_errLabel);

            _nextBtn.Text = "上一步";
            _nextBtn.Size = new Size(120, 42);
            _nextBtn.Location = new Point(ClientSize.Width - 316, ClientSize.Height - 56);
            _nextBtn.FlatStyle = FlatStyle.Flat;
            _nextBtn.FlatAppearance.BorderSize = 0;
            _nextBtn.BackColor = Theme.Card;
            _nextBtn.ForeColor = Theme.TextMain;
            _nextBtn.Font = new Font("Segoe UI", 11F);
            _nextBtn.Cursor = Cursors.Hand;
            _nextBtn.Click += delegate { ShowStep(1); };
            _step2.Controls.Add(_nextBtn);

            _saveBtn.Text = "保存";
            _saveBtn.Size = new Size(150, 42);
            _saveBtn.Location = new Point(ClientSize.Width - 178, ClientSize.Height - 56);
            _saveBtn.FlatStyle = FlatStyle.Flat;
            _saveBtn.FlatAppearance.BorderSize = 0;
            _saveBtn.BackColor = Theme.Accent;
            _saveBtn.ForeColor = Color.White;
            _saveBtn.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
            _saveBtn.Cursor = Cursors.Hand;
            _saveBtn.Click += delegate { Save(); };
            _step2.Controls.Add(_saveBtn);
            AcceptButton = _saveBtn;

            // ---------- 初始值 ----------
            if (existing != null)
            {
                int pi = Array.IndexOf(Platforms, existing.Platform);
                _platBox.SelectedIndex = pi >= 0 ? pi : 0;
                _userBox.Text = existing.User;
                _passBox.Text = existing.Pass;
                _serverBox.Text = Servers.NameOfId(existing.ServerId);
                _noteBox.Text = existing.Note;
                ShowStep(2);                 // 编辑：直接进第二步
            }
            else
            {
                int di = defaultPlatform != null ? Array.IndexOf(Platforms, defaultPlatform) : -1;
                _platBox.SelectedIndex = di >= 0 ? di : 0;
                _serverBox.Text = "1区";
                ShowStep(1);
            }
            Dpi.Layout(this, true);   // 非游戏区按系统 DPI 整体放大
        }

        void ShowStep(int n)
        {
            _step1.Visible = n == 1;
            _step2.Visible = n == 2;
            if (n == 2)
            {
                _step2.BringToFront();
                if (string.IsNullOrWhiteSpace(_serverBox.Text)) _serverBox.Text = "1区";
            }
            else
            {
                _step1.BringToFront();
            }
            Invalidate();
        }

        /// <summary>后台走一次真实登录协议：校验账号密码，成功才放行到第二步</summary>
        void CheckAccount()
        {
            string platform = _platBox.SelectedItem as string;
            string user = _userBox.Text.Trim();
            string pass = _passBox.Text;
            if (user == "") { SetStatus("账号不能为空", Theme.Err); return; }
            if (pass == "") { SetStatus("密码不能为空", Theme.Err); return; }

            _checkBtn.Enabled = false;
            _checkBtn.Text = "检测中…";
            SetStatus("正在连接 " + platform + " 验证账号…", Theme.TextDim);

            ThreadPool.QueueUserWorkItem(delegate
            {
                Protocol.LoginResult r;
                try { r = Protocol.Login(user, pass, Servers.IdOf(0), platform); }
                catch (Exception ex)
                {
                    r = new Protocol.LoginResult { Ok = false, Message = "网络错误：" + ex.Message };
                }
                System.Collections.Generic.List<ServerEntry> servers = null;
                if (r.Ok)
                {
                    try { servers = ServerList.Get(platform); }
                    catch { servers = null; }
                }
                try
                {
                    BeginInvoke((Action)delegate { OnChecked(r, servers); });
                }
                catch { }
            });
        }

        void OnChecked(Protocol.LoginResult r, System.Collections.Generic.List<ServerEntry> servers)
        {
            _checkBtn.Enabled = true;
            _checkBtn.Text = "检测账号有效性";
            if (r.Ok)
            {
                bool real = servers != null && servers.Count > 0;
                FillServers(servers);
                SetStatus(real
                    ? "账号有效，已获取 " + servers.Count + " 个区服，请选择要进入的服务器。"
                    : "账号有效，但服务器列表获取失败：" + ServerList.LastError + "。可手动填写区服 ID。",
                    real ? Theme.AccentHover : Theme.Err);
                _errLabel.Text = "";
                ShowStep(2);
                if (real) _serverBox.Focus(); else _serverBox.Focus();
            }
            else
            {
                SetStatus(string.IsNullOrEmpty(r.Message) ? "账号验证失败" : r.Message, Theme.Err);
            }
        }

        /// <summary>把真实列表填进下拉框；获取失败就留空，让用户手填 ID（不放假列表）</summary>
        void FillServers(System.Collections.Generic.List<ServerEntry> servers)
        {
            _serverBox.Items.Clear();
            if (servers != null && servers.Count > 0)
            {
                foreach (var s in servers) _serverBox.Items.Add(s);
                _stepTip.Text = "列表来自官方服列表页（ddt.wan.com），默认选最新服；也可直接填服务器 ID。";
                _serverBox.SelectedIndex = 0;
            }
            else
            {
                _serverBox.Text = "";
                _stepTip.Text = "获取服务器列表失败（" + ServerList.LastError +
                                "）。仍可手动填写服务器 ID，例如 100001。";
            }
        }

        void SetStatus(string text, Color color)
        {
            _status.Text = text;
            _status.ForeColor = color;
        }

        Button MakeButton(string text, Color back, Color fore, float size, bool bold)
        {
            var b = new Button
            {
                Text = text,
                Size = new Size(150, 42),
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = fore,
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        void AddLabel(Control parent, string text, int y)
        {
            var l = new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = Theme.TextDim,
                Font = new Font("Segoe UI", 11F),
            };
            l.Location = new Point(LabelX, y + Math.Max(0, (_fieldH - l.Height) / 2));
            parent.Controls.Add(l);
        }

        /// <summary>控件按自身实际高度在行内垂直居中（DPI 感知下高度由字体决定）</summary>
        void PlaceField(Control parent, Control c, int y)
        {
            int top = y + Math.Max(0, (_fieldH - c.Height) / 2);
            c.SetBounds(FieldX, top, FieldW, c.Height);
            parent.Controls.Add(c);
        }

        void TogglePassword()
        {
            _passwordVisible = !_passwordVisible;
            _passBox.UseSystemPasswordChar = !_passwordVisible;
            _passEye.Kind = _passwordVisible ? Icons.Kind.EyeOff : Icons.Kind.Eye;
            _passEye.Invalidate();
        }

        void Save()
        {
            string user = _userBox.Text.Trim();
            string pass = _passBox.Text;
            if (user == "") { _errLabel.Text = "账号不能为空"; return; }
            if (pass == "") { _errLabel.Text = "密码不能为空"; return; }
            if (string.IsNullOrWhiteSpace(_serverBox.Text)) { _errLabel.Text = "请选择或填写区服"; return; }

            var picked = _serverBox.SelectedItem as ServerEntry;
            string serverId = picked != null ? picked.Id : Servers.ParseId(_serverBox.Text);

            var a = new Account
            {
                Platform = (string)_platBox.SelectedItem,
                User = user,
                ServerId = serverId,
                Note = _noteBox.Text.Trim(),
            };
            a.Pass = pass;
            _result = a;
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>弹出添加账号框；返回 null 表示取消</summary>
        public static Account Show(IWin32Window owner)
        {
            return Show(owner, null);
        }

        /// <summary>弹出添加账号框（可指定默认渠道，跟随当前筛选）</summary>
        public static Account Show(IWin32Window owner, string defaultPlatform)
        {
            using (var dlg = new AddAccountDialog("添加账号", null, defaultPlatform))
                return dlg.ShowDialog(owner) == DialogResult.OK ? dlg._result : null;
        }

        /// <summary>弹出编辑账号框；返回 null 表示取消</summary>
        public static Account ShowEdit(IWin32Window owner, Account existing)
        {
            using (var dlg = new AddAccountDialog("编辑账号", existing, null))
                return dlg.ShowDialog(owner) == DialogResult.OK ? dlg._result : null;
        }

        /// <summary>标题与步骤提示：画在步骤面板上（面板铺满窗口，会盖住窗体的自绘）</summary>
        void PaintHeader(PaintEventArgs e, string stepText)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString(_title, Theme.GetFont("Segoe UI", 13F, FontStyle.Bold), b, Dpi.S(28), Dpi.S(20));
            using (var b = new SolidBrush(Theme.TextDim))
                g.DrawString(stepText, Theme.GetFont("Segoe UI", 9F), b, Dpi.S(28), Dpi.S(42));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Theme.Border, 1))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

        }

        // 空白区可拖动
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
