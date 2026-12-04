// 安卓版推广：账号列表左下角「获取安卓版手机端」入口 + 海报模态框
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

namespace DDTDesktop
{
    /// <summary>账号列表左下角的安卓版入口：标签「获取安卓版手机端」+ 描述「随时畅玩弹弹堂」</summary>
    public class AndroidPromoTag : Control
    {
        const string TagText = "获取安卓版手机端";
        const string DescText = "随时畅玩弹弹堂";
        bool _hover;

        public AndroidPromoTag()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            Size = new Size(Dpi.S(320), Dpi.S(28));
            MouseEnter += delegate { _hover = true; Invalidate(); };
            MouseLeave += delegate { _hover = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var fTag = Theme.GetFont("Segoe UI", 9F, FontStyle.Bold);
            var fDesc = Theme.GetFont("Segoe UI", 9F);
            var tagSize = TextRenderer.MeasureText(TagText, fTag);

            float tagH = Height - Dpi.S(4);
            float padX = Dpi.S(9);
            float iconW = Dpi.S(9), iconH = Dpi.S(13);
            float tagW = padX + iconW + Dpi.S(5) + tagSize.Width + padX;
            var tagRect = new RectangleF(0, Dpi.S(2), tagW, tagH);

            Color fg = _hover ? Color.White : Theme.AccentHover;
            Theme.FillRounded(g, tagRect, tagH / 2f,
                _hover ? Theme.Accent : Color.FromArgb(26, Theme.Accent));
            if (!_hover) Theme.DrawRounded(g, tagRect, tagH / 2f, Color.FromArgb(120, Theme.Accent), 1f);

            // 小手机图标（矢量）
            var ph = new RectangleF(tagRect.X + padX, tagRect.Y + (tagH - iconH) / 2f, iconW, iconH);
            Theme.DrawRounded(g, ph, Dpi.SF(2f), fg, 1f);
            using (var b = new SolidBrush(fg))
                g.FillEllipse(b, ph.X + iconW / 2f - Dpi.SF(0.9f), ph.Bottom - Dpi.SF(3.2f),
                    Dpi.SF(1.8f), Dpi.SF(1.8f));

            using (var b = new SolidBrush(fg))
                g.DrawString(TagText, fTag, b,
                    new RectangleF(ph.Right + Dpi.S(5), tagRect.Y, tagSize.Width + Dpi.S(2), tagH),
                    Theme.SfEllipsisCenter);

            using (var b = new SolidBrush(Theme.TextDim))
                g.DrawString(DescText, fDesc, b,
                    new RectangleF(tagW + Dpi.S(10), tagRect.Y, Width - tagW - Dpi.S(10), tagH),
                    Theme.SfEllipsisCenter);
        }
    }

    /// <summary>安卓版海报弹窗：展示内嵌海报 + 下载链接</summary>
    public class AndroidPromoDialog : Form
    {
        public const string DownloadUrl = "https://ddt-update.orange-trees.com/android/download/latest";

        Bitmap _poster;
        Rectangle _imgRect;

        public AndroidPromoDialog()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;

            int pad = Dpi.S(16);
            int titleH = Dpi.S(40);
            int hintH = Dpi.S(22);
            int linkH = Dpi.S(26);
            int bottom = Dpi.S(16);

            var scr = Screen.PrimaryScreen.WorkingArea;
            int maxW = Math.Min(Dpi.S(520), Math.Max(Dpi.S(240), scr.Width - Dpi.S(160)));
            int maxH = Math.Max(Dpi.S(240), scr.Height - titleH - hintH - linkH - bottom - Dpi.S(60));

            _poster = LoadPoster();
            int iw, ih;
            if (_poster == null)
            {
                iw = maxW;
                ih = Dpi.S(200);
            }
            else
            {
                double k = Math.Min((double)maxW / _poster.Width, (double)maxH / _poster.Height);
                if (k > 1.0) k = 1.0;   // 小图不放大
                iw = Math.Max(1, (int)Math.Round(_poster.Width * k));
                ih = Math.Max(1, (int)Math.Round(_poster.Height * k));
            }

            ClientSize = new Size(iw + pad * 2, titleH + ih + Dpi.S(8) + hintH + linkH + bottom);
            _imgRect = new Rectangle(pad, titleH, iw, ih);

            var title = new Label
            {
                Text = "获取安卓版手机端",
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 12F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(pad, Dpi.S(10)),
            };
            Controls.Add(title);

            var close = new IconGlyphButton
            {
                Kind = Icons.Kind.Close,
                Size = new Size(Dpi.S(30), Dpi.S(28)),
                Location = new Point(ClientSize.Width - Dpi.S(38), Dpi.S(8)),
                BackColor = Theme.Panel,
                ForeColor = Theme.TextDim,
                Cursor = Cursors.Hand,
            };
            close.FlatAppearance.MouseOverBackColor = Theme.CardHover;
            close.Click += delegate { Close(); };
            Controls.Add(close);

            var pic = new PictureBox
            {
                Location = _imgRect.Location,
                Size = _imgRect.Size,
                BackColor = Theme.Bg,
                SizeMode = PictureBoxSizeMode.Normal,
            };
            if (_poster != null)
            {
                pic.Image = ScaleTo(_poster, iw, ih);
                _poster.Dispose();
                _poster = null;
            }
            Controls.Add(pic);

            int y = titleH + ih + Dpi.S(8);
            var hint = new Label
            {
                Text = "手机扫码体验，或点击链接下载安装包：",
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                AutoSize = false,
                Location = new Point(pad, y),
                Size = new Size(iw, hintH),
                TextAlign = ContentAlignment.MiddleLeft,
            };
            Controls.Add(hint);

            var link = new Label
            {
                Text = DownloadUrl,
                ForeColor = Theme.AccentHover,
                Font = Theme.UiFont("Segoe UI", 9.5F, FontStyle.Underline),
                AutoSize = false,
                Location = new Point(pad, y + hintH),
                Size = new Size(iw, linkH),
                TextAlign = ContentAlignment.MiddleLeft,
                Cursor = Cursors.Hand,
            };
            link.Click += delegate
            {
                try { Process.Start(DownloadUrl); }
                catch { try { Clipboard.SetText(DownloadUrl); } catch { } }
            };
            Controls.Add(link);
        }

        /// <summary>读取内嵌海报（build\sources.rsp 里的 -resource:assets\android_promo.png）</summary>
        static Bitmap LoadPoster()
        {
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("android_promo.png"))
                {
                    if (s == null) return null;
                    using (var tmp = Image.FromStream(s))
                        return new Bitmap(tmp);
                }
            }
            catch { return null; }
        }

        /// <summary>高质量缩放（避免 PictureBox 运行时插值的锯齿）</summary>
        static Bitmap ScaleTo(Bitmap src, int w, int h)
        {
            var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(dst))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, w, h));
            }
            return dst;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // 海报边框
            if (_imgRect.Width > 0)
                Theme.DrawRounded(g, new RectangleF(_imgRect.X - 1, _imgRect.Y - 1,
                    _imgRect.Width + 1, _imgRect.Height + 1), Dpi.SF(3f), Theme.Border, 1f);
        }
    }
}
