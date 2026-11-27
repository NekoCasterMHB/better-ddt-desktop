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
    }

    public class AutoPassPanel : Panel
    {
        public event EventHandler CloseRequested;

        /// <summary>由主窗体提供当前在线标签列表</summary>
        public Func<List<PassEntry>> Provider;

        readonly IconButton _closeBtn = new IconButton();
        readonly Panel _list = new Panel();
        readonly Label _empty = new Label();

        public AutoPassPanel()
        {
            BackColor = Theme.Panel;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            _closeBtn.Text = "\uE8BB";
            _closeBtn.Font = new Font("Segoe MDL2 Assets", 10F);
            _closeBtn.Size = new Size(30, 26);
            _closeBtn.ForeColor = Theme.TextDim;
            _closeBtn.BackColor = Theme.Panel;
            _closeBtn.FlatStyle = FlatStyle.Flat;
            _closeBtn.FlatAppearance.BorderSize = 0;
            _closeBtn.Cursor = Cursors.Hand;
            _closeBtn.Click += delegate { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); };
            _closeBtn.MouseEnter += delegate { _closeBtn.ForeColor = Theme.Err; };
            _closeBtn.MouseLeave += delegate { _closeBtn.ForeColor = Theme.TextDim; };
            Controls.Add(_closeBtn);

            _list.BackColor = Theme.Panel;
            _list.AutoScroll = true;
            _list.Location = new Point(0, 44);
            Controls.Add(_list);

            _empty.Text = "没有在线的账号";
            _empty.ForeColor = Theme.TextDim;
            _empty.Font = new Font("Segoe UI", 9F);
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

            // Dock=Top 是后加的在上，所以倒序添加
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var row = new PassRow(list[i]) { Dock = DockStyle.Top };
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
            _closeBtn.Location = new Point(Width - 38, 7);
            _list.Bounds = new Rectangle(0, 44, Width, Math.Max(0, h - 44));
            _empty.Bounds = new Rectangle(0, 44, Width, Math.Max(0, h - 44));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString("自动过回合", new Font("Segoe UI", 9.5F, FontStyle.Bold), b, 12, 8);
            using (var b = new SolidBrush(Theme.TextDim))
                g.DrawString("开启后轮到该账号出手自动按 P，不切屏", new Font("Segoe UI", 8F), b, 12, 26);
            using (var pen = new Pen(Theme.Border))
                g.DrawLine(pen, 0, 43, Width, 43);
        }
    }

    /// <summary>一行账号卡片：名字 + 备注/账号 + 开关（整行可点）</summary>
    class PassRow : Control
    {
        public readonly PassEntry Entry;
        public event EventHandler Toggled;

        bool _on;
        bool _hot;

        public bool On { get { return _on; } }

        public PassRow(PassEntry e)
        {
            Entry = e;
            _on = e.Panel != null && e.Panel.AutoPass;
            Height = 58;
            BackColor = Theme.Panel;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Theme.Panel))
                g.FillRectangle(b, ClientRectangle);

            var card = new RectangleF(6, 4, Width - 12, Height - 9);
            Theme.FillRounded(g, card, 6, _hot ? Theme.CardHover : Theme.Card);

            // 开关
            var sw = new RectangleF(Width - 58, 18, 38, 20);
            Theme.FillRounded(g, sw, 10, _on ? Theme.AccentHover : Color.FromArgb(96, 104, 122));
            using (var b = new SolidBrush(Color.White))
            using (var path = new GraphicsPath())
            {
                float cx = _on ? sw.Right - 10 : sw.Left + 10;
                path.AddEllipse(cx - 7, sw.Top + 3, 14, 14);
                g.FillPath(b, path);
            }

            // 文案
            float textW = sw.Left - 22 - 12;
            var sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString(Entry.Title ?? "", new Font("Segoe UI", 10F, FontStyle.Bold), b,
                    new RectangleF(18, 9, textW, 20), sf);
            if (!string.IsNullOrEmpty(Entry.Sub) && Entry.Sub != Entry.Title)
            {
                using (var b = new SolidBrush(Theme.TextDim))
                    g.DrawString(Entry.Sub, new Font("Segoe UI", 8.5F), b,
                        new RectangleF(18, 29, textW, 18), sf);
            }
            else
            {
                using (var b = new SolidBrush(_on ? Theme.AccentHover : Theme.TextDim))
                    g.DrawString(_on ? "轮到时自动按 P" : "轮到时正常切屏", new Font("Segoe UI", 8.5F), b,
                        new RectangleF(18, 29, textW, 18), sf);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hot = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hot = false;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            _on = !_on;
            if (Entry != null && Entry.Panel != null) Entry.Panel.AutoPass = _on;
            Invalidate();
            if (Toggled != null) Toggled(this, EventArgs.Empty);
        }
    }
}
