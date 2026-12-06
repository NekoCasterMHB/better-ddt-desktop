// 登录视图（v0.4 工作台）：双击账号方块直接登录 + 卡片右上角「⋯」菜单（编辑/删除），无底部登录框
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    // 区服解析：1-10 区 ↔ serverid 100001-100010
    public static class Servers
    {
        public static readonly string[] Names = { "1区", "2区", "3区", "4区", "5区", "6区", "7区", "8区", "9区", "10区" };

        public static string IdOf(int index)
        {
            return "1000" + (index + 1).ToString("00");
        }

        /// <summary>区服手动输入解析："1" / "1区" → 100001；"100001" 原样；其他原样</summary>
        public static string ParseId(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "100001";
            input = input.Trim();
            bool isZoneWord = input.EndsWith("区");
            string digits = "";
            foreach (char c in input)
                if (c >= '0' && c <= '9') digits += c;
            if (digits.Length > 0 && (isZoneWord || digits.Length <= 2))
            {
                int n = int.Parse(digits);
                if (n >= 1 && n <= 10) return IdOf(n - 1);
            }
            return input;
        }

        public static string NameOfId(string id)
        {
            int n;
            if (id != null && id.Length == 6 && id.StartsWith("1000") && int.TryParse(id.Substring(4), out n)
                && n >= 1 && n <= 10)
                return Names[n - 1];
            return id;
        }
    }

    // 账号卡片（双击直接登录；右上角「⋯」菜单）
    public class AccountCard : Control
    {
        public Account Data;
        public bool Selected;
        public bool Online;   // 该账号当前有游戏标签在线
        public bool Starting; // 登录请求中 / 标签尚未就绪（开关：设置 → 基础设置）
        bool _hover;
        bool _hoverMore;

        public event EventHandler MoreClicked;


        public AccountCard(Account a)
        {
            Data = a;
            Size = new Size(Dpi.S(182), Dpi.S(114));
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, Dpi.S(6), Dpi.S(6));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            MouseEnter += delegate { _hover = true; Invalidate(); };
            MouseLeave += delegate { _hover = false; _hoverMore = false; Invalidate(); };
        }

        Rectangle MoreRect
        {
            get { return new Rectangle(Width - Dpi.S(32), Dpi.S(6), Dpi.S(26), Dpi.S(24)); }
        }

        public void SetSelected(bool sel)
        {
            Selected = sel;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hm = MoreRect.Contains(e.Location);
            if (hm != _hoverMore) { _hoverMore = hm; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && MoreRect.Contains(e.Location))
            {
                if (MoreClicked != null) MoreClicked(this, EventArgs.Empty);
                return;
            }
            base.OnMouseClick(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (MoreRect.Contains(e.Location)) return; // 双击「⋯」不触发登录
            base.OnMouseDoubleClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var bg = _hover ? Theme.CardHover : Theme.Card;
            Theme.FillRounded(g, new RectangleF(0, 0, Width - 1, Height - 1), 10, bg);
            if (Selected)
                Theme.DrawRounded(g, new RectangleF(0, 0, Width - 1, Height - 1), 10, Theme.Accent, 2);

            var sfEllipsis = Theme.SfEllipsis;
            var fBold = Theme.GetFont("Segoe UI", 10F, FontStyle.Bold);
            var fSmall = Theme.GetFont("Segoe UI", 8.5F);
            var fSmallBold = Theme.GetFont("Segoe UI", 8.5F, FontStyle.Bold);

            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString(Data.User, fBold, b,
                    new RectangleF(Dpi.S(12), Dpi.S(10), Width - Dpi.S(44), Dpi.S(22)), sfEllipsis);
            // 渠道 / 区服：紧凑 pill 徽章，弱化为辅助信息
            float pillX = Pill(g, Dpi.S(12), Dpi.S(37), Data.Platform, fSmall);
            Pill(g, pillX + Dpi.S(4), Dpi.S(37), Servers.NameOfId(Data.ServerId), fSmall);
            if (!string.IsNullOrEmpty(Data.Note))
            {
                using (var b = new SolidBrush(Theme.Ok))
                    g.DrawString(Data.Note, fSmall, b,
                        new RectangleF(Dpi.S(12), Dpi.S(58), Width - Dpi.S(24), Dpi.S(20)), sfEllipsis);
            }
            if (Starting)
            {
                using (var b = new SolidBrush(Theme.AccentHover))
                    g.DrawString("启动中…", fSmallBold, b,
                        new RectangleF(Dpi.S(12), Dpi.S(84), Width - Dpi.S(24), Dpi.S(20)), sfEllipsis);
            }
            else if (Online)
            {
                using (var b = new SolidBrush(Theme.Ok))
                {
                    g.FillEllipse(b, Dpi.S(12), Dpi.S(90), Dpi.S(7), Dpi.S(7));
                    g.DrawString("在线中", fSmallBold, b,
                        new RectangleF(Dpi.S(25), Dpi.S(84), Width - Dpi.S(37), Dpi.S(20)), sfEllipsis);
                }
            }
            else
            {
                string last = Data.LastUsed == "" ? "未登录过" : "上次登录 " + Data.LastUsed;
                using (var b = new SolidBrush(Theme.TextDim))
                    g.DrawString(last, fSmall, b,
                        new RectangleF(Dpi.S(12), Dpi.S(84), Width - Dpi.S(24), Dpi.S(20)), sfEllipsis);
            }

            // 右上角「⋯」（矢量绘制）
            Icons.Draw(g, Icons.Kind.More, MoreRect,
                _hoverMore ? Theme.TextMain : Theme.TextDim, 1f);
        }

        /// <summary>画一个小 pill 徽章，返回右边缘 X</summary>
        float Pill(Graphics g, float x, float y, string text, Font f)
        {
            if (string.IsNullOrEmpty(text)) return x;
            var sz = g.MeasureString(text, f);
            float max = Width - x - Dpi.S(46);
            if (max < Dpi.S(14)) return x;
            float w = Math.Min(sz.Width + Dpi.S(10), max);
            var r = new RectangleF(x, y, w, Dpi.S(18));
            Theme.FillRounded(g, r, Dpi.SF(9f), Theme.CardHover);
            Theme.DrawRounded(g, r, Dpi.SF(9f), Theme.Border, 1f);
            using (var b = new SolidBrush(Theme.TextDim))
                g.DrawString(text, f, b, new RectangleF(x + Dpi.S(5), y, Math.Max(Dpi.S(4), w - Dpi.S(10)), Dpi.S(18)), Theme.SfEllipsisCenter);
            return x + w;
        }
    }

    // 渠道筛选按钮（自绘：无焦点虚线框、无边框）
    public class FilterButton : Control
    {
        bool _checked;
        bool _hover;

        public FilterButton(string text)
        {
            Text = text;
            Size = new Size(Dpi.S(88), Dpi.S(32));
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            MouseEnter += delegate { _hover = true; Invalidate(); };
            MouseLeave += delegate { _hover = false; Invalidate(); };
        }

        public bool Checked
        {
            get { return _checked; }
            set { _checked = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = _checked ? Theme.Accent : (_hover ? Theme.CardHover : Theme.Card);
            Theme.FillRounded(g, new RectangleF(0, 0, Width - 1, Height - 1), 5, bg);
            TextRenderer.DrawText(g, Text, Font,
                new Rectangle(0, 0, Width, Height),
                _checked ? Color.White : Theme.TextMain,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
        }
    }

    // "+" 添加卡片
    public class AddCard : Control
    {
        bool _hover;
        public event EventHandler AddClicked;

        public AddCard()
        {
            Size = new Size(Dpi.S(182), Dpi.S(114));
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, Dpi.S(6), Dpi.S(6));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            MouseEnter += delegate { _hover = true; Invalidate(); };
            MouseLeave += delegate { _hover = false; Invalidate(); };
            Click += delegate { if (AddClicked != null) AddClicked(this, EventArgs.Empty); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Theme.FillRounded(g, new RectangleF(0, 0, Width - 1, Height - 1), 10,
                _hover ? Theme.CardHover : Theme.Card);
            Theme.DrawRounded(g, new RectangleF(0, 0, Width - 1, Height - 1), 10, Theme.Border, 1);
            var plusFont = Theme.GetFont("Segoe UI", 22F);
            var textFont = Theme.GetFont("Segoe UI", 9F);
            Size plusSize = TextRenderer.MeasureText("+", plusFont);
            Size textSize = TextRenderer.MeasureText("添加账号", textFont);
            int gap = Dpi.S(6);
            int totalH = plusSize.Height + gap + textSize.Height;
            int top = (Height - totalH) / 2;
            Color fg = _hover ? Theme.TextMain : Theme.TextDim;
            TextRenderer.DrawText(g, "+", plusFont,
                new Rectangle(0, top, Width, plusSize.Height), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "添加账号", textFont,
                new Rectangle(0, top + plusSize.Height + gap, Width, textSize.Height), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    public class LoginPanel : Panel
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        public event EventHandler<LoginSuccessArgs> LoginSuccess;

        /// <summary>卡片菜单「清空缓存」（MainForm 注入：负责二次确认和删除）</summary>
        public event Action<Account> ClearCacheRequested;

        /// <summary>返回当前在线的账号键列表（"Platform|User"，MainForm 注入）</summary>
        public Func<System.Collections.Generic.IEnumerable<string>> OnlineProvider;

        /// <summary>双击一个已在线账号时请求 MainForm 切到对应标签</summary>
        public event Action<Account> SwitchToAccountRequested;

        static string AccountKey(Account a) { return a.Platform + "|" + a.User; }

        readonly List<Account> _accounts = new List<Account>();
        readonly List<AccountCard> _cards = new List<AccountCard>();
        Account _selected;
        int _selectedIdx = -1;
        string _channel = "全部";

        readonly IconView _wsIcon = new IconView { Kind = Icons.Kind.Home, ForeColor = Theme.TextMain };
        readonly Label _wsTitle = new Label();
        readonly Label _countLabel = new Label();
        readonly CheckBox _muteNew = new DarkCheckBox();
        readonly FlowLayoutPanel _chanFlow = new FlowLayoutPanel();
        readonly FilterButton[] _chanBtns;
        readonly FlowLayoutPanel _cardsFlow = new FlowLayoutPanel();
        readonly Label _status = new Label();
        readonly Label _hint = new Label();
        readonly AndroidPromoTag _androidTag = new AndroidPromoTag();
        readonly AddCard _addCard = new AddCard();
        readonly DarkTextBox _search = new DarkTextBox();
        readonly DarkField _searchFrame;

        public LoginPanel()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Bg;

            _wsIcon.Size = new Size(Dpi.S(22), Dpi.S(22));
            Controls.Add(_wsIcon);

            _wsTitle.Text = "账号列表";
            _wsTitle.Font = Theme.UiFont("Segoe UI", 14F, FontStyle.Bold);
            _wsTitle.ForeColor = Theme.TextMain;
            _wsTitle.AutoSize = true;
            Controls.Add(_wsTitle);

            _muteNew.Text = "关闭声音（新标签默认静音）";
            _muteNew.ForeColor = Theme.TextDim;
            _muteNew.Font = Theme.UiFont("Microsoft YaHei UI", 8.5F);
            _muteNew.AutoSize = true;
            _muteNew.Cursor = Cursors.Hand;
            _muteNew.Checked = Settings.Current.MuteNewTabs;
            _muteNew.CheckedChanged += delegate
            {
                Settings.Current.MuteNewTabs = _muteNew.Checked;
                try { Settings.Current.Save(); } catch { }
            };
            Controls.Add(_muteNew);

            _countLabel.ForeColor = Theme.TextDim;
            _countLabel.Font = Theme.UiFont("Segoe UI", 9F);
            _countLabel.AutoSize = true;
            Controls.Add(_countLabel);

            // 渠道筛选行
            _chanFlow.BackColor = Theme.Bg;
            var chans = new[] { "全部", "7road", "7road经典", "4399", "7k7k" };
            _chanBtns = new FilterButton[chans.Length];
            for (int i = 0; i < chans.Length; i++)
            {
                var b = new FilterButton(chans[i])
                {
                    Font = Theme.UiFont("Segoe UI", 9.5F),
                    Margin = new Padding(0, 0, 8, 0),
                    Checked = chans[i] == _channel,
                };
                b.Click += delegate
                {
                    _channel = b.Text;
                    foreach (var cb in _chanBtns)
                        cb.Checked = cb.Text == _channel;
                    RefreshCards();
                };
                _chanBtns[i] = b;
                _chanFlow.Controls.Add(b);
            }
            Controls.Add(_chanFlow);

            // 卡片区（自适应列数 + 滚动）
            _cardsFlow.BackColor = Theme.Bg;
            _cardsFlow.FlowDirection = FlowDirection.LeftToRight;
            _cardsFlow.WrapContents = true;
            _cardsFlow.AutoScroll = true;
            DarkControls.DarkenScrollbar(_cardsFlow);
            Controls.Add(_cardsFlow);

            // 账号搜索（按账号/备注过滤）：圆角容器 + 内边距
            _search.Font = Theme.UiFont("Segoe UI", 9.5F);
            _search.TextChanged += delegate { RefreshCards(); };
            var searchFrame = new DarkField(_search);
            _searchFrame = searchFrame;
            Controls.Add(_searchFrame);
            _searchFrame.BringToFront();
            try
            {
                // EM_SETCUEBANNER：输入框内灰色提示（不占用 Text）
                SendMessage(_search.Handle, 0x1501, (IntPtr)1, "搜索账号 / 备注 / 渠道");
            }
            catch { }

            _status.Font = Theme.UiFont("Segoe UI", 9.5F);
            _status.ForeColor = Theme.Ok;
            Controls.Add(_status);

            _hint.Text = "双击卡片登录 · ⋯ 或右键编辑/删除";
            _hint.ForeColor = Theme.TextDim;
            _hint.Font = Theme.UiFont("Segoe UI", 8.5F);
            _hint.TextAlign = ContentAlignment.MiddleLeft;
            _hint.AutoSize = true;
            Controls.Add(_hint);

            _addCard.AddClicked += delegate { ShowAddDialog(); };

            // 安卓版入口：账号列表左下角，点击弹海报
            _androidTag.Click += delegate
            {
                using (var dlg = new AndroidPromoDialog())
                    dlg.ShowDialog(this);
            };
            Controls.Add(_androidTag);

            LoadAccounts();
            LayoutAll();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutAll();
        }

        void LayoutAll()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            int footH = Dpi.S(34);

            _wsIcon.Location = new Point(Dpi.S(24), Dpi.S(12));
            _wsTitle.Location = new Point(Dpi.S(54), Dpi.S(11));
            _countLabel.Location = new Point(_wsTitle.Right + Dpi.S(12), Dpi.S(22));

            _muteNew.Location = new Point(Math.Max(Dpi.S(24), w - _muteNew.Width - Dpi.S(24)), Dpi.S(16));
            int searchW = Math.Min(Dpi.S(250), Math.Max(Dpi.S(130), w / 3));
            _searchFrame.SetBounds(Math.Max(Dpi.S(24), w - Dpi.S(24) - searchW), Dpi.S(54), searchW, Dpi.S(32));
            _chanFlow.SetBounds(Dpi.S(24), Dpi.S(52), Math.Max(Dpi.S(160), w - Dpi.S(48) - searchW - Dpi.S(16)), Dpi.S(38));

            // 「双击卡片登录」提示放在渠道标签行与账号卡片之间
            _hint.Location = new Point(Dpi.S(24), Dpi.S(94));
            int cardsTop = Dpi.S(118);
            _cardsFlow.SetBounds(Dpi.S(24), cardsTop, Math.Max(Dpi.S(200), w - Dpi.S(48)),
                Math.Max(Dpi.S(120), h - cardsTop - footH));

            // 左下角：安卓版入口；状态文字排在它右边
            _androidTag.Location = new Point(Dpi.S(24), h - footH + Dpi.S(2));
            int statusX = _androidTag.Right + Dpi.S(20);
            _status.SetBounds(statusX, h - footH + Dpi.S(4), Math.Max(Dpi.S(120), w - statusX - Dpi.S(24)), Dpi.S(24));
        }

        void LoadAccounts()
        {
            _accounts.Clear();
            _accounts.AddRange(AccountStore.Load());
            // 静默扫描官方登录器的 Data/UserList.xml，把没导入过的账号并进来
            try
            {
                int added = OfficialImport.Import(_accounts);
                if (added > 0)
                    _status.Text = "已从官方登录器导入 " + added + " 个账号";
            }
            catch { }
            RefreshCards();
        }

        void RefreshCards()
        {
            string selUser = _selected != null ? _selected.Platform + "|" + _selected.User : null;

            foreach (var c in _cards) { _cardsFlow.Controls.Remove(c); c.Dispose(); }
            _cards.Clear();
            _cardsFlow.Controls.Clear();

            string q = (_search.Text ?? "").Trim();
            var shown = _accounts.FindAll(delegate (Account a)
            {
                if (_channel != "全部" && a.Platform != _channel) return false;
                if (q.Length == 0) return true;
                bool hit = a.User != null && a.User.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!hit && a.Note != null) hit = a.Note.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!hit && a.Platform != null) hit = a.Platform.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                return hit;
            });
            // 在线的账号永远排最前（其余再按设置里的排序规则）
            System.Collections.Generic.HashSet<string> onlineSet = null;
            if (OnlineProvider != null)
            {
                try { onlineSet = new System.Collections.Generic.HashSet<string>(OnlineProvider()); }
                catch { }
            }
            bool byLastUsed = Settings.Current.SortByLastUsed;
            shown.Sort(delegate (Account x, Account y)
            {
                bool ox = onlineSet != null && onlineSet.Contains(AccountKey(x));
                bool oy = onlineSet != null && onlineSet.Contains(AccountKey(y));
                if (ox != oy) return ox ? -1 : 1;
                if (!byLastUsed) return string.CompareOrdinal(x.User, y.User);
                if (x.LastUsed == "" && y.LastUsed == "") return string.CompareOrdinal(x.User, y.User);
                if (x.LastUsed == "") return 1;
                if (y.LastUsed == "") return -1;
                return string.CompareOrdinal(y.LastUsed, x.LastUsed);
            });

            _countLabel.Text = "共 " + shown.Count + " 个账号" + (_channel == "全部" ? "" : "（" + _channel + "）");

            _selectedIdx = -1;

            foreach (var a in shown)
            {
                var card = new AccountCard(a);
                if (onlineSet != null) card.Online = onlineSet.Contains(AccountKey(a));
                card.Click += delegate { SelectCard(_cards.IndexOf(card)); };
                card.MouseDoubleClick += delegate (object s2, MouseEventArgs me)
                {
                    if (me.Button != MouseButtons.Left) return;
                    SelectCard(_cards.IndexOf(card));
                    DoLogin();
                };
                card.MoreClicked += delegate { ShowCardMenu(card); };
                var cardRef = card;
                card.MouseUp += delegate (object s3, MouseEventArgs me)
                {
                    if (me.Button != MouseButtons.Right) return;
                    SelectCard(_cards.IndexOf(cardRef));
                    ShowCardMenu(cardRef);
                };
                _cards.Add(card);
                _cardsFlow.Controls.Add(card);
                if (selUser != null && a.Platform + "|" + a.User == selUser)
                    SelectCard(_cards.Count - 1);
            }
            _cardsFlow.Controls.Add(_addCard);
        }

        void SelectCard(int idx)
        {
            if (idx < 0 || idx >= _cards.Count) return;
            _selectedIdx = idx;
            _selected = _cards[idx].Data;
            for (int i = 0; i < _cards.Count; i++) _cards[i].SetSelected(i == idx);
            try { _cardsFlow.ScrollControlIntoView(_cards[idx]); } catch { }
        }

        /// <summary>方向键移动选择：垂直方向按当前列数跳一行</summary>
        void MoveSelection(int step, bool vertical = false)
        {
            if (_cards.Count == 0) return;
            int idx = _selectedIdx < 0 ? 0 : _selectedIdx + step;
            if (vertical)
            {
                try
                {
                    int cardW = _cards[0].Width + _cards[0].Margin.Horizontal;
                    int cols = Math.Max(1, _cardsFlow.ClientSize.Width / Math.Max(1, cardW));
                    idx = _selectedIdx < 0 ? 0 : _selectedIdx + step * cols;
                }
                catch { }
            }
            idx = Math.Max(0, Math.Min(_cards.Count - 1, idx));
            SelectCard(idx);
        }

        void ShowCardMenu(AccountCard card)
        {
            var menu = new ContextMenuStrip();
            menu.BackColor = Theme.Panel;
            menu.ForeColor = Theme.TextMain;
            menu.ShowImageMargin = false;
            menu.Font = Theme.UiFont("Segoe UI", 10F);
            menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColorTable());

            var edit = new ToolStripMenuItem("编辑");
            edit.Click += delegate { EditAccount(card.Data); };
            var clear = new ToolStripMenuItem("清空缓存");
            clear.Click += delegate { if (ClearCacheRequested != null) ClearCacheRequested(card.Data); };
            var del = new ToolStripMenuItem("删除");
            del.ForeColor = Theme.Err;
            del.Click += delegate { DeleteAccount(card.Data); };

            menu.Items.Add(edit);
            menu.Items.Add(clear);
            menu.Items.Add(del);
            menu.Show(Cursor.Position);
        }

        /// <summary>供主窗体更新底部状态文字（如清空缓存结果）</summary>
        public void SetStatus(string text, bool error)
        {
            _status.ForeColor = error ? Theme.Err : Theme.Ok;
            _status.Text = text;
        }

        void EditAccount(Account a)
        {
            var r = AddAccountDialog.ShowEdit(this, a);
            if (r == null) return;
            var dup = _accounts.Find(x => x != a && x.Platform == r.Platform && x.User == r.User);
            if (dup != null)
            {
                _status.ForeColor = Theme.Err;
                _status.Text = "已存在同渠道同账号的记录（" + r.User + "），请先删除旧记录";
                return;
            }
            a.Platform = r.Platform;
            a.User = r.User;
            a.Pass = r.Pass;
            a.SecondPassEnc = r.SecondPassEnc;
            a.ServerId = r.ServerId;
            a.Note = r.Note;
            AccountStore.Save(_accounts);
            RefreshCards();
            _status.ForeColor = Theme.Ok;
            _status.Text = "已保存账号 " + a.User;
        }

        void DeleteAccount(Account a)
        {
            if (!ConfirmDialog.Ask(this, "删除账号", "确定删除账号 " + a.User + " 吗？删除后无法恢复。"))
                return;
            _accounts.Remove(a);
            if (_selected == a) { _selected = null; _selectedIdx = -1; }
            AccountStore.Save(_accounts);
            RefreshCards();
            _status.ForeColor = Theme.TextDim;
            _status.Text = "已删除账号 " + a.User;
        }

        void ShowAddDialog()
        {
            var acc = AddAccountDialog.Show(this, _channel == "全部" ? null : _channel);
            if (acc == null) return;
            var exist = _accounts.Find(a => a.Platform == acc.Platform && a.User == acc.User);
            if (exist != null)
            {
                exist.Pass = acc.Pass;
                exist.SecondPassEnc = acc.SecondPassEnc;
                exist.ServerId = acc.ServerId;
                exist.Note = acc.Note;
                _selected = exist;
            }
            else
            {
                _accounts.Add(acc);
                _selected = acc;
            }
            AccountStore.Save(_accounts);
            RefreshCards();
            if (_selected != null)
            {
                int idx = _cards.FindIndex(c => c.Data == _selected);
                if (idx >= 0) SelectCard(idx);
            }
        }

        // 键盘：回车登录 / 方向键选择
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter)
            {
                DoLogin();
                return true;
            }
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Left || keyData == Keys.Right)
            {
                if (_cards.Count == 0) return base.ProcessCmdKey(ref msg, keyData);
                bool vertical = (keyData == Keys.Up || keyData == Keys.Down);
                MoveSelection(vertical
                    ? ((keyData == Keys.Down) ? 1 : -1)
                    : ((keyData == Keys.Right) ? 1 : -1), vertical);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void DoLogin()
        {
            if (_selected != null && OnlineProvider != null)
            {
                string key = AccountKey(_selected);
                foreach (var k in OnlineProvider())
                {
                    if (k == key)
                    {
                        _status.ForeColor = Theme.Ok;
                        _status.Text = "账号 " + _selected.User + " 已经在线，已切换到对应标签";
                        // 真正切到该账号的标签（之前只提示、直接 return，属于"假切换"）
                        if (SwitchToAccountRequested != null) SwitchToAccountRequested(_selected);
                        return;
                    }
                }
            }
            if (_selected == null)
            {
                _status.ForeColor = Theme.Err;
                _status.Text = "请先双击一个账号卡片（或点 + 添加账号）";
                return;
            }
            string pass = _selected.Pass;
            if (pass == "")
            {
                _status.ForeColor = Theme.Err;
                _status.Text = "账号 " + _selected.User + " 没有保存密码，请用卡片右上角 ⋯ → 编辑 填写密码";
                return;
            }
            string sid = _selected.ServerId;
            string user = _selected.User;
            var accRef = _selected;

            _status.ForeColor = Theme.TextDim;
            _status.Text = "正在验证账号 " + user + " ...";

            // 卡片「启动中」：双击 → 标签真正就绪之间有明显延迟，先在卡片上给出反馈
            AccountCard startCard = _cards.Find(c => c.Data == accRef);
            if (startCard != null)
            {
                startCard.Starting = true;
                startCard.Invalidate();
            }

            Action work = delegate
            {
                var r = Protocol.Login(user, pass, sid, accRef.Platform);
                BeginInvoke((Action)delegate
                {
                    if (startCard != null) { startCard.Starting = false; startCard.Invalidate(); }
                    if (r.ServerEmptyResponse)
                    {
                        _status.ForeColor = Theme.Err;
                        _status.Text = "服务器对该账号返回空响应（账号可能状态异常），请稍后重试或使用其他账号";
                        return;
                    }
                    if (r.Ok && !string.IsNullOrEmpty(r.GameUrl))
                    {
                        accRef.LastUsed = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                        AccountStore.Save(_accounts);
                        RefreshCards();
                        _status.ForeColor = Theme.Ok;
                        _status.Text = "登录成功，已在上方标签页打开游戏";
                        if (LoginSuccess != null)
                            LoginSuccess(this, new LoginSuccessArgs { User = user, GameUrl = r.GameUrl, Note = accRef.Note, Platform = accRef.Platform });
                    }
                    else
                    {
                        _status.ForeColor = Theme.Err;
                        _status.Text = "登录失败: " + r.Message;
                    }
                });
            };
            // 必须后台执行：HTTP 登录会阻塞 UI（曾经表现为"点登录就卡死"）
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { work(); });
        }

        /// <summary>设置变更后刷新工作台（排序等）</summary>
        public void ApplySettings()
        {
            RefreshCards();
        }

        public void ResetToLogin()
        {
            _status.Text = "";
            Show();
            BringToFront();
        }
    }
}
