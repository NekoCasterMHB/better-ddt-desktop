// 深色风格自定义确认框（替代系统 MessageBox / 页面原生 JS 弹窗）
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class ConfirmDialog : Form
    {
        readonly string _message;

        ConfirmDialog(string title, string message)
        {
            _message = message;
            AutoScaleMode = AutoScaleMode.None;
            Text = title;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            // 按内容自动加高：长提示（多行）不再被截断
            int msgH = 52;
            try
            {
                using (var f = new Font("Segoe UI", 9.5F))
                {
                    var sz = TextRenderer.MeasureText(message ?? "", f, new Size(360, 4000),
                        TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                    msgH = Math.Max(40, sz.Height);
                }
            }
            catch { }
            ClientSize = new Size(400, Math.Max(176, msgH + 148));
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;

            var ok = new Button
            {
                Text = "确定",
                Size = new Size(120, 40),
                Location = new Point(ClientSize.Width - 140, ClientSize.Height - 58),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Accent,
                ForeColor = Color.White,
                Font = Theme.UiFont("Segoe UI", 10F, FontStyle.Bold),
                Cursor = Cursors.Hand,
            };
            ok.FlatAppearance.BorderSize = 0;
            ok.Click += delegate { DialogResult = DialogResult.OK; Close(); };

            var cancel = new Button
            {
                Text = "取消",
                Size = new Size(120, 40),
                Location = new Point(ClientSize.Width - 272, ClientSize.Height - 58),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 10F),
                Cursor = Cursors.Hand,
            };
            cancel.FlatAppearance.BorderSize = 0;
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            Dpi.Layout(this, true);
        }

        /// <summary>弹出确认框：确定=true，取消=false</summary>
        public static bool Ask(IWin32Window owner, string title, string message)
        {
            using (var dlg = new ConfirmDialog(title, message))
                return dlg.ShowDialog(owner) == DialogResult.OK;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Theme.Border, 1))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString(Text, Theme.GetFont("Segoe UI", 11F, FontStyle.Bold), b, Dpi.S(20), Dpi.S(18));
            using (var b = new SolidBrush(Theme.TextDim))
            {
                float mh = Math.Max(Dpi.S(40), Height - Dpi.S(126));
                var rect = new RectangleF(Dpi.S(20), Dpi.S(56), Width - Dpi.S(40), mh);
                g.DrawString(_message, Theme.GetFont("Segoe UI", 9.5F), b, rect);
            }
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
