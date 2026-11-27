// 添加/编辑账号模态框：原生控件 + DPI 感知布局（渠道 / 账号 / 密码 / 区服 / 备注）
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class AddAccountDialog : Form
    {
        // 与原版登录器一致的渠道列表
        static readonly string[] Platforms = { "7road", "7road经典", "4399", "7k7k" };

        readonly ComboBox _platBox = new ComboBox();
        readonly TextBox _userBox = new TextBox();
        readonly TextBox _passBox = new TextBox();
        readonly TextBox _serverBox = new TextBox();
        readonly TextBox _noteBox = new TextBox();
        readonly Button _passEye = new Button();
        readonly Label _errLabel = new Label();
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
            AutoScaleMode = AutoScaleMode.None; // 布局全手动，按真实像素计算
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;

            // 统一字体（DPI 感知下高度由字体决定，布局据此计算）
            var fieldFont = new Font("Segoe UI", 11F);
            foreach (var c in new Control[] { _platBox, _userBox, _passBox, _serverBox, _noteBox })
                c.Font = fieldFont;

            // 行高 = 控件实际高度 + 上下留白
            _fieldH = Math.Max(_platBox.Height,
                        Math.Max(_userBox.Height, Math.Max(_passBox.Height, _noteBox.Height))) + 12;

            int step = _fieldH + 10;
            int footerH = 70;
            int errH = 26;
            ClientSize = new Size(488, FirstRowY + 5 * step + errH + footerH);

            int y = FirstRowY;

            AddLabel("渠道", y);
            _platBox.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (var p in Platforms) _platBox.Items.Add(p);
            PlaceField(_platBox, y);
            y += step;

            AddLabel("账号", y);
            PlaceField(_userBox, y);
            y += step;

            AddLabel("密码", y);
            _passBox.UseSystemPasswordChar = true;
            PlaceField(_passBox, y);
            // 小眼睛：位于输入框内部右端
            _passEye.SetBounds(FieldX + FieldW - 30, _passBox.Top + (_passBox.Height - 22) / 2, 24, 22);
            _passEye.FlatStyle = FlatStyle.Flat;
            _passEye.FlatAppearance.BorderSize = 0;
            _passEye.FlatAppearance.MouseOverBackColor = Color.FromArgb(232, 236, 244);
            _passEye.BackColor = Color.White;
            _passEye.ForeColor = Color.FromArgb(120, 124, 140);
            _passEye.Font = new Font("Segoe MDL2 Assets", 10F);
            _passEye.Text = "\uE7B3";
            _passEye.Cursor = Cursors.Hand;
            _passEye.Click += delegate { TogglePassword(); };
            Controls.Add(_passEye);
            _passEye.BringToFront();
            y += step;

            AddLabel("区服", y);
            _serverBox.MaxLength = 20;
            PlaceField(_serverBox, y);
            y += step;

            AddLabel("备注", y);
            _noteBox.MaxLength = 30;
            PlaceField(_noteBox, y);

            _errLabel.SetBounds(LabelX, y + _fieldH + 12, FieldX + FieldW - LabelX, errH);
            _errLabel.ForeColor = Theme.Err;
            _errLabel.Font = new Font("Segoe UI", 10F);
            Controls.Add(_errLabel);

            var save = new Button
            {
                Text = "保存",
                Size = new Size(150, 42),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Accent,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                Cursor = Cursors.Hand,
            };
            save.FlatAppearance.BorderSize = 0;
            save.Location = new Point(ClientSize.Width - 178, ClientSize.Height - 56);
            save.Click += delegate { Save(); };

            var cancel = new Button
            {
                Text = "取消",
                Size = new Size(150, 42),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                Font = new Font("Segoe UI", 11F),
                Cursor = Cursors.Hand,
            };
            cancel.FlatAppearance.BorderSize = 0;
            cancel.Location = new Point(ClientSize.Width - 344, ClientSize.Height - 56);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

            Controls.Add(save);
            Controls.Add(cancel);
            AcceptButton = save;

            if (existing != null)
            {
                int pi = Array.IndexOf(Platforms, existing.Platform);
                _platBox.SelectedIndex = pi >= 0 ? pi : 0;
                _userBox.Text = existing.User;
                _passBox.Text = existing.Pass;
                _serverBox.Text = existing.ServerId;
                _noteBox.Text = existing.Note;
            }
            else
            {
                int di = defaultPlatform != null ? Array.IndexOf(Platforms, defaultPlatform) : -1;
                _platBox.SelectedIndex = di >= 0 ? di : 0;
                _serverBox.Text = "100001";
            }
        }

        void AddLabel(string text, int y)
        {
            var l = new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = Theme.TextDim,
                Font = new Font("Segoe UI", 11F),
            };
            l.Location = new Point(LabelX, y + Math.Max(0, (_fieldH - l.Height) / 2));
            Controls.Add(l);
        }

        /// <summary>控件按自身实际高度在行内垂直居中（DPI 感知下高度由字体决定）</summary>
        void PlaceField(Control c, int y)
        {
            int top = y + Math.Max(0, (_fieldH - c.Height) / 2);
            c.SetBounds(FieldX, top, FieldW, c.Height);
            Controls.Add(c);
        }

        void TogglePassword()
        {
            _passwordVisible = !_passwordVisible;
            _passBox.UseSystemPasswordChar = !_passwordVisible;
            _passEye.Text = _passwordVisible ? "\uED1A" : "\uE7B3";
        }

        void Save()
        {
            string user = _userBox.Text.Trim();
            string pass = _passBox.Text;
            if (user == "") { _errLabel.Text = "账号不能为空"; return; }
            if (pass == "") { _errLabel.Text = "密码不能为空"; return; }
            var a = new Account
            {
                Platform = (string)_platBox.SelectedItem,
                User = user,
                ServerId = Servers.ParseId(_serverBox.Text),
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

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Theme.Border, 1))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString(_title, new Font("Segoe UI", 13F, FontStyle.Bold), b, 28, 20);
            using (var b = new SolidBrush(Theme.TextDim))
                g.DrawString("区服可填 1-10 区，或直接填服务器 ID（如 100001）",
                    new Font("Segoe UI", 9F), b, 28, ClientSize.Height - 96);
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
