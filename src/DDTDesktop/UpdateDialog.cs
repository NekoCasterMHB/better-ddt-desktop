// 发现新版本：暗色模态框，展示更新内容 + 「以后再说」/「立即更新」
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class UpdateDialog : Form
    {
        readonly string _url;

        UpdateDialog(string version, string url, string notes)
        {
            _url = url ?? "";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(520, 372);
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;

            var title = new Label
            {
                Text = "发现新版本" + (string.IsNullOrEmpty(version) ? "" : "  v" + version),
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Microsoft YaHei UI", 14F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(28, 24),
            };
            Controls.Add(title);

            var cap = new Label
            {
                Text = "更新内容",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Microsoft YaHei UI", 9F),
                AutoSize = true,
                Location = new Point(28, 64),
            };
            Controls.Add(cap);

            var notesBox = new DarkTextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Microsoft YaHei UI", 9.5F),
                Text = string.IsNullOrWhiteSpace(notes) ? "建议前往发布页查看本次更新说明。" : notes.Trim(),
                Height = 150,
                TabStop = false,
            };
            notesBox.GotFocus += delegate { notesBox.Select(0, 0); };
            DarkControls.DarkenScrollbar(notesBox);
            var notesField = new DarkField(notesBox) { PadX = 10 };
            notesField.SetBounds(28, 88, ClientSize.Width - 56, 168);
            Controls.Add(notesField);

            var later = new RoundedButton
            {
                Text = "以后再说",
                Radius = 8f,
                Size = new Size(150, 44),
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Microsoft YaHei UI", 10F),
                Cursor = Cursors.Hand,
            };
            later.FlatAppearance.MouseOverBackColor = Theme.CardHover;
            later.Click += delegate { Close(); };
            Controls.Add(later);

            var update = new RoundedButton
            {
                Text = "立即更新",
                Radius = 8f,
                Size = new Size(150, 44),
                BackColor = Color.FromArgb(46, 168, 94),
                ForeColor = Color.White,
                Font = Theme.UiFont("Microsoft YaHei UI", 10F, FontStyle.Bold),
                Cursor = Cursors.Hand,
            };
            update.FlatAppearance.MouseOverBackColor = Color.FromArgb(58, 190, 110);
            update.Click += delegate
            {
                if (_url.Length > 0)
                {
                    try { Process.Start(_url); } catch { }
                }
                Close();
            };
            Controls.Add(update);
            AcceptButton = update;

            int by = ClientSize.Height - 28 - 44;
            update.Location = new Point(ClientSize.Width - 28 - 150, by);
            later.Location = new Point(update.Left - 12 - 150, by);

            var closeBtn = new IconGlyphButton { Kind = Icons.Kind.Close };
            closeBtn.BackColor = Theme.Panel;
            closeBtn.ForeColor = Theme.TextDim;
            closeBtn.Cursor = Cursors.Hand;
            closeBtn.SetBounds(ClientSize.Width - 44, 10, 32, 28);
            closeBtn.Click += delegate { Close(); };
            closeBtn.MouseEnter += delegate { closeBtn.ForeColor = Theme.Err; };
            closeBtn.MouseLeave += delegate { closeBtn.ForeColor = Theme.TextDim; };
            Controls.Add(closeBtn);
            closeBtn.BringToFront();

            update.Focus();
            Dpi.Layout(this, true);
        }

        public static void Show(IWin32Window owner, string version, string url, string notes)
        {
            using (var dlg = new UpdateDialog(version, url, notes))
                dlg.ShowDialog(owner);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Border, 1))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
