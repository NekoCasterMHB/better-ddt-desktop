// Boss 战下单面板（右侧工具，宽度 280）：登录/注册 → 余额/单价/余量 → 下单 → 轮询 → 取消 → 历史
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class BossShopPanel : Panel
    {
        public event EventHandler CloseRequested;

        readonly BossClient _api = BossClient.Current;

        readonly Label _msg = new Label();

        readonly Panel _intro = new Panel(), _auth = new Panel(), _order = new Panel();
        readonly Label _introTitle = new Label(), _introDesc = new Label(), _introGift = new Label();
        readonly Label _authTitle = new Label();
        readonly Button _btnRegEntry = new Button(), _btnLoginEntry = new Button();
        readonly TextBox _qq = new DarkTextBox(), _code = new DarkTextBox();
        readonly Button _btnSendCode = new Button(), _btnAction = new Button(), _btnAuthBack = new Button();
        bool _registerMode, _authBusy;

        // 账户页：账号卡 + 余额 + 余量仪表盘 + 下单/历史/充值 + 进行中订单卡片
        readonly Panel _accountCard = new Panel();
        readonly Label _lblAccount = new Label();
        readonly Button _btnSwitch = new Button();
        readonly Label _lblBalanceCap = new Label(), _lblBalanceBig = new Label();
        readonly Label _gaugeCap = new Label(), _gaugeText = new Label();
        readonly SupplyGauge _gauge = new SupplyGauge();
        readonly Button _btnOrder = new Button(), _btnHistory = new Button(), _btnRecharge = new Button();
        readonly Label _ordersTitle = new Label();
        readonly Panel _ordersHost = new Panel();
        readonly List<Dictionary<string, object>> _activeOrders = new List<Dictionary<string, object>>();

        readonly System.Windows.Forms.Timer _poll = new System.Windows.Forms.Timer { Interval = 3000 };
        readonly System.Windows.Forms.Timer _clock = new System.Windows.Forms.Timer { Interval = 60000 };
        readonly System.Windows.Forms.Timer _cooldown = new System.Windows.Forms.Timer { Interval = 1000 };

        string _reqId = "", _reqKey = "";
        double _price, _balance;
        int _cooldownLeft;

        public BossShopPanel()
        {
            BackColor = Theme.Panel;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);

            BuildTop();
            BuildIntro();
            BuildAuth();
            BuildOrder();

            Controls.Add(_intro);
            Controls.Add(_auth);
            Controls.Add(_order);

            _poll.Tick += delegate { PollTick(); };
            _cooldown.Tick += delegate { CooldownTick(); };
            _clock.Tick += delegate { UpdateWindowLabel(); };
            _clock.Start();

            ShowPage(_api.LoggedIn);
            if (_api.LoggedIn) { if (!string.IsNullOrEmpty(_api.QQ)) _qq.Text = _api.QQ; LoadAccount(); }
            else ShowIntro();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) return;
            if (_api.LoggedIn) { RefreshAvailability(); LoadAccount(); }
        }

        protected override void Dispose(bool disposing)
        {
            try { _poll.Stop(); _poll.Dispose(); } catch { }
            try { _cooldown.Stop(); _cooldown.Dispose(); } catch { }
            try { _clock.Stop(); _clock.Dispose(); } catch { }
            base.Dispose(disposing);
        }

        // ---------------- 顶部状态 ----------------

        void BuildTop()
        {
            _msg.ForeColor = Theme.TextDim;
            _msg.Font = Theme.UiFont("Segoe UI", 8F);
            Controls.Add(_msg);
        }

        // ---------------- 介绍 / 认证 ----------------

        void BuildIntro()
        {
            _intro.BackColor = Theme.Panel;
            _introTitle.Text = "仅支持第七大道怀旧服 1~3 区";
            _introTitle.ForeColor = Theme.TextDim;
            _introTitle.Font = Theme.UiFont("Segoe UI", 8F);
            _introTitle.AutoSize = false;
            _intro.Controls.Add(_introTitle);

            _introDesc.Text = "快捷购买 Boss 战、加速推本";
            _introDesc.ForeColor = Theme.TextMain;
            _introDesc.Font = Theme.UiFont("Segoe UI", 9F);
            _intro.Controls.Add(_introDesc);

            _introGift.Text = "注册免费体验";
            _introGift.ForeColor = Theme.AccentHover;
            _introGift.Font = Theme.UiFont("Segoe UI", 8.5F);
            _intro.Controls.Add(_introGift);

            MakeBtn(_btnRegEntry, "注册新账户", delegate { ShowAuth(true); });
            _btnRegEntry.BackColor = Color.FromArgb(190, 62, 62);
            _btnRegEntry.ForeColor = Color.White;
            _btnRegEntry.Font = Theme.UiFont("Segoe UI", 9.5F, FontStyle.Bold);
            _intro.Controls.Add(_btnRegEntry);

            MakeBtn(_btnLoginEntry, "已有账号登录", delegate { ShowAuth(false); });
            _btnLoginEntry.Font = Theme.UiFont("Segoe UI", 9.5F);
            _intro.Controls.Add(_btnLoginEntry);
        }

        void BuildAuth()
        {
            _auth.BackColor = Theme.Panel;
            _auth.Visible = false;

            _authTitle.ForeColor = Theme.TextMain;
            _authTitle.Font = Theme.UiFont("Segoe UI", 9.5F, FontStyle.Bold);
            _auth.Controls.Add(_authTitle);

            AddLabel(_auth, "QQ 号", 14, 36);
            StyleBox(_qq, _auth, 14, 54, 252);
            _qq.MaxLength = 12;

            AddLabel(_auth, "验证码", 14, 88);
            StyleBox(_code, _auth, 14, 106, 252);
            _code.MaxLength = 6;
            _code.TextChanged += delegate
            {
                if (!_registerMode && !_authBusy && _code.Text.Trim().Length == 6) DoSubmit();
            };

            MakeBtn(_btnSendCode, "发送验证码", delegate { SendCode(); });
            _auth.Controls.Add(_btnSendCode);

            MakeBtn(_btnAction, "登录", delegate { DoSubmit(); });
            _btnAction.BackColor = Color.FromArgb(190, 62, 62);
            _btnAction.ForeColor = Color.White;
            _btnAction.Font = Theme.UiFont("Segoe UI", 9.5F, FontStyle.Bold);
            _auth.Controls.Add(_btnAction);

            MakeBtn(_btnAuthBack, "返回", delegate { ShowIntro(); });
            _btnAuthBack.ForeColor = Theme.TextDim;
            _auth.Controls.Add(_btnAuthBack);
        }

        void ShowIntro()
        {
            _intro.Visible = true;
            _auth.Visible = false;
            _order.Visible = false;
            _intro.BringToFront();
        }

        void ShowAuth(bool register)
        {
            _registerMode = register;
            _intro.Visible = false;
            _order.Visible = false;
            _auth.Visible = true;
            _auth.BringToFront();
            _code.Text = "";
            _authTitle.Text = register ? "注册新账号" : "登录已有账号";
            _btnAction.Text = register ? "注册" : "登录";
            if (!string.IsNullOrEmpty(_api.QQ)) _qq.Text = _api.QQ;
            Status(register
                ? "先「发送验证码」，收到后点「注册」"
                : "先「发送验证码」，填满 6 位自动登录", false);
        }

        void ShowPage(bool orderPage)
        {
            _order.Visible = orderPage;
            _auth.Visible = false;
            _intro.Visible = !orderPage;
            if (orderPage) _order.BringToFront();
        }

        // ---------------- 下单页 ----------------

        void BuildOrder()
        {
            _order.BackColor = Theme.Panel;
            _order.Visible = false;

            // 账号卡：QQ 号 + 切换账号
            _accountCard.BackColor = Theme.Card;
            _accountCard.Paint += delegate (object s2, PaintEventArgs e2)
            {
                var r = new RectangleF(0.5f, 0.5f, _accountCard.Width - 1, _accountCard.Height - 1);
                Theme.DrawRounded(e2.Graphics, r, 6, Theme.Border, 1f);
            };
            _order.Controls.Add(_accountCard);

            _lblAccount.ForeColor = Theme.TextMain;
            _lblAccount.Font = Theme.UiFont("Segoe UI", 8.5F, FontStyle.Bold);
            _lblAccount.AutoSize = false;
            _accountCard.Controls.Add(_lblAccount);

            MakeBtn(_btnSwitch, "切换账号", delegate { DoLogout(); });
            _btnSwitch.Font = Theme.UiFont("Segoe UI", 8F);
            _btnSwitch.ForeColor = Theme.AccentHover;   // 蓝色文字
            _accountCard.Controls.Add(_btnSwitch);

            MakeBtn(_btnRecharge, "充值", delegate { OpenRechargeDialog(); });
            _btnRecharge.Font = Theme.UiFont("Segoe UI", 8.5F, FontStyle.Bold);
            _btnRecharge.BackColor = Color.FromArgb(190, 62, 62);   // 醒目红色
            _btnRecharge.ForeColor = Color.White;
            _btnRecharge.FlatAppearance.MouseOverBackColor = Color.FromArgb(216, 84, 84);
            _accountCard.Controls.Add(_btnRecharge);

            _lblBalanceCap.Text = "可用积分";
            _lblBalanceCap.ForeColor = Theme.TextDim;
            _lblBalanceCap.Font = Theme.UiFont("Segoe UI", 8F);
            _accountCard.Controls.Add(_lblBalanceCap);

            _lblBalanceBig.Text = "—";
            _lblBalanceBig.ForeColor = Theme.TextMain;
            _lblBalanceBig.Font = Theme.UiFont("Segoe UI", 16F, FontStyle.Bold);
            _lblBalanceBig.AutoSize = false;
            _accountCard.Controls.Add(_lblBalanceBig);

            _gaugeCap.ForeColor = Theme.TextDim;
            _gaugeCap.Font = Theme.UiFont("Segoe UI", 8F);
            _order.Controls.Add(_gaugeCap);

            _order.Controls.Add(_gauge);

            _gaugeText.Text = "余量 —";
            _gaugeText.ForeColor = Theme.TextDim;
            _gaugeText.Font = Theme.UiFont("Segoe UI", 8F);
            _order.Controls.Add(_gaugeText);
            UpdateWindowLabel();

            MakeBtn(_btnOrder, "下单", delegate { OpenOrderDialog(); });
            _btnOrder.BackColor = Theme.Accent;                 // 蓝色主按钮
            _btnOrder.ForeColor = Color.White;
            _btnOrder.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
            _btnOrder.Font = Theme.UiFont("Segoe UI", 11F, FontStyle.Bold);
            _order.Controls.Add(_btnOrder);

            MakeBtn(_btnHistory, "历史订单", delegate { OpenHistoryDialog(); });
            _btnHistory.Font = Theme.UiFont("Segoe UI", 9.5F);
            _order.Controls.Add(_btnHistory);

            _ordersTitle.Text = "进行中的订单";
            _ordersTitle.ForeColor = Theme.TextDim;
            _ordersTitle.Font = Theme.UiFont("Segoe UI", 8.5F);
            _ordersTitle.Visible = false;
            _order.Controls.Add(_ordersTitle);

            _ordersHost.BackColor = Theme.Panel;
            _ordersHost.AutoScroll = true;
            DarkControls.DarkenScrollbar(_ordersHost);
            _order.Controls.Add(_ordersHost);
        }

        void OpenOrderDialog()
        {
            if (!_api.LoggedIn) { Status("请先登录", true); return; }
            using (var dlg = new BossOrderDialog(_api, SubmitFromDialog, _price, _balance))
                dlg.ShowDialog(this);
        }

        void OpenHistoryDialog()
        {
            if (!_api.LoggedIn) { Status("请先登录", true); return; }
            using (var dlg = new BossHistoryDialog(_api))
                dlg.ShowDialog(this);
        }

        void OpenRechargeDialog()
        {
            if (!_api.LoggedIn) { Status("请先登录", true); return; }
            using (var dlg = new BossRechargeDialog(_api, delegate
            {
                Ui(delegate
                {
                    LoadAccount();
                    RefreshAvailability();
                    Status("充值已到账", false);
                });
            }))
                dlg.ShowDialog(this);
        }

        // ---------------- 布局 ----------------

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ApplyLayout();
        }

        void ApplyLayout()
        {
            int w = Width, h = Height;
            _msg.SetBounds(Dpi.S(14), Dpi.S(8), Math.Max(Dpi.S(60), w - Dpi.S(28)), Dpi.S(16));

            int top = Dpi.S(32);
            int pageH = Math.Max(Dpi.S(120), h - top);
            _intro.SetBounds(0, top, w, pageH);
            _auth.SetBounds(0, top, w, pageH);
            _order.SetBounds(0, top, w, pageH);

            // 介绍
            _introTitle.SetBounds(Dpi.S(14), Dpi.S(4), w - Dpi.S(28), Dpi.S(16));
            _introDesc.SetBounds(Dpi.S(14), Dpi.S(24), w - Dpi.S(28), Dpi.S(20));
            _introGift.SetBounds(Dpi.S(14), Dpi.S(48), w - Dpi.S(28), Dpi.S(18));
            _btnRegEntry.SetBounds(Dpi.S(14), Dpi.S(78), w - Dpi.S(28), Dpi.S(42));
            _btnLoginEntry.SetBounds(Dpi.S(14), Dpi.S(128), w - Dpi.S(28), Dpi.S(42));

            // 认证
            _authTitle.SetBounds(Dpi.S(14), Dpi.S(4), w - Dpi.S(28), Dpi.S(22));
            _btnSendCode.SetBounds(Dpi.S(14), Dpi.S(142), w - Dpi.S(28), Dpi.S(30));
            _btnAction.SetBounds(Dpi.S(14), Dpi.S(178), w - Dpi.S(28), Dpi.S(40));
            _btnAuthBack.SetBounds(Dpi.S(14), Dpi.S(226), Dpi.S(80), Dpi.S(24));

            // 账户页：账号卡（账号 / 可用积分 / 充值 / 切换账号）
            _accountCard.SetBounds(Dpi.S(14), Dpi.S(2), w - Dpi.S(28), Dpi.S(84));
            _lblAccount.SetBounds(Dpi.S(10), Dpi.S(6), Math.Max(Dpi.S(60), _accountCard.Width - Dpi.S(92)), Dpi.S(18));
            _btnSwitch.SetBounds(_accountCard.Width - Dpi.S(82), Dpi.S(4), Dpi.S(72), Dpi.S(22));
            _lblBalanceCap.SetBounds(Dpi.S(10), Dpi.S(32), Dpi.S(80), Dpi.S(14));
            _lblBalanceBig.SetBounds(Dpi.S(10), Dpi.S(46), Math.Max(Dpi.S(50), _accountCard.Width - Dpi.S(88)), Dpi.S(28));
            _btnRecharge.SetBounds(_accountCard.Width - Dpi.S(78), Dpi.S(38), Dpi.S(64), Dpi.S(26));

            _gaugeCap.SetBounds(Dpi.S(14), Dpi.S(94), Math.Max(Dpi.S(120), w - Dpi.S(28)), Dpi.S(16));
            _gauge.SetBounds(Dpi.S(14), Dpi.S(112), Math.Max(Dpi.S(60), w - Dpi.S(28)), Dpi.S(10));
            _gaugeText.SetBounds(Dpi.S(14), Dpi.S(126), Math.Max(Dpi.S(60), w - Dpi.S(28)), Dpi.S(16));
            _btnOrder.SetBounds(Dpi.S(14), Dpi.S(152), w - Dpi.S(28), Dpi.S(40));
            _btnHistory.SetBounds(Dpi.S(14), Dpi.S(200), w - Dpi.S(28), Dpi.S(32));
            _ordersTitle.SetBounds(Dpi.S(14), Dpi.S(244), w - Dpi.S(28), Dpi.S(16));
            int listTop = Dpi.S(264);
            _ordersHost.SetBounds(Dpi.S(6), listTop, w - Dpi.S(12), Math.Max(Dpi.S(60), pageH - listTop - Dpi.S(4)));

            LayoutOrderCards();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Border, 1))
                e.Graphics.DrawLine(pen, 0, Dpi.S(28), Width, Dpi.S(28));
        }

        // ---------------- 登录 / 注册 ----------------

        void SendCode()
        {
            string qq = _qq.Text.Trim();
            if (qq.Length < 5) { Status("请先填 QQ 号", true); return; }
            if (_cooldownLeft > 0) return;
            string purpose = _registerMode ? "register" : "login";
            _btnSendCode.Enabled = false;
            Status("正在发送验证码…", false);
            RunBg(delegate
            {
                _api.SendCode(qq, purpose);
                Ui(delegate
                {
                    Status((_registerMode ? "注册" : "登录") + "验证码已发到 QQ", false);
                    StartCooldown();
                });
            }, delegate (Exception ex)
            {
                Ui(delegate
                {
                    _btnSendCode.Enabled = true;
                    Status("发送失败：" + AuthErrorText(ex, _registerMode), true);
                });
            });
        }

        void DoSubmit()
        {
            if (_authBusy) return;
            string qq = _qq.Text.Trim(), code = _code.Text.Trim();
            if (qq.Length < 5 || code.Length < 4) { Status("请填写 QQ 号和验证码", true); return; }

            bool reg = _registerMode;
            _authBusy = true;
            _btnAction.Enabled = false;
            Status(reg ? "注册中…" : "登录中…", false);
            RunBg(delegate
            {
                if (reg) _api.Register(qq, code);
                else _api.Login(qq, code);
                Ui(delegate
                {
                    _authBusy = false;
                    _btnAction.Enabled = true;
                    if (reg)
                    {
                        MessageBox.Show(this,
                            "新账号注册成功，赠送积分有 1~3 分钟延迟，到账后会自动显示在余额里。",
                            "注册成功");
                    }
                    Status(reg ? "注册成功，已自动登录" : "登录成功", false);
                    ShowPage(true);
                    LoadAccount();
                    RefreshAvailability();
                });
            }, delegate (Exception ex)
            {
                Ui(delegate
                {
                    _authBusy = false;
                    _btnAction.Enabled = true;
                    Status((reg ? "注册失败：" : "登录失败：") + AuthErrorText(ex, reg), true);
                });
            });
        }

        static string AuthErrorText(Exception ex, bool register)
        {
            string msg = ex == null ? "" : ex.Message;
            if (string.IsNullOrEmpty(msg)) msg = "网络错误";
            var be = ex as BossApiException;
            string code = be == null ? null : be.Code;
            if (register)
            {
                if (msg.Contains("已注册") || code == "ACCOUNT_ALREADY_REGISTERED") return "该 QQ 已注册，请直接登录";
                if (msg.Contains("邀请码") || code == "REFERRAL_BIND_CONFLICT") return "邀请码无效";
                if (msg.Contains("活动") || msg.Contains("暂不")) return "注册活动暂不可用";
                if (code == "AUTH_QQ_INVALID") return "QQ 号格式不正确";
                if (code == "VERIFICATION_PURPOSE_MISMATCH") return "请重新获取注册验证码";
            }
            return msg;
        }

        void DoLogout()
        {
            if (_activeOrders.Count > 0 && !ConfirmDialog.Ask(this, "切换账号", "当前还有进行中的订单，确定切换账号吗？")) return;
            _poll.Stop();
            _api.Logout();
            _activeOrders.Clear();
            RebuildOrderCards();
            ShowPage(false);
            ShowIntro();
            Status("已退出登录", false);
        }

        void StartCooldown()
        {
            _cooldownLeft = 60;
            _btnSendCode.Enabled = false;
            _btnSendCode.Text = _cooldownLeft + "s";
            _cooldown.Start();
        }

        void CooldownTick()
        {
            _cooldownLeft--;
            if (_cooldownLeft <= 0)
            {
                _cooldown.Stop();
                _cooldownLeft = 0;
                _btnSendCode.Text = "发送验证码";
                _btnSendCode.Enabled = true;
            }
            else _btnSendCode.Text = _cooldownLeft + "s";
        }

        // ---------------- 查询 ----------------

        void RefreshAll()
        {
            RefreshAvailability();
            if (_api.LoggedIn) LoadAccount();
        }

        void RefreshAvailability()
        {
            RunBg(delegate
            {
                var d = _api.GetAvailability();
                Ui(delegate { RenderAvailability(d); });
            }, delegate { });
        }

        void RenderAvailability(Dictionary<string, object> d)
        {
            if (d == null) return;
            string state = BossClient.StrOf(d, "supply_state");
            if (string.IsNullOrEmpty(state))
            {
                string adm = BossClient.StrOf(d, "admission_status");
                double avail = BossClient.NumOf(d, "available_orders", 0);
                if (adm == "AVAILABLE" && avail > 0) state = "READY";
                else if (adm == "EXHAUSTED") state = "SOLD_OUT";
                else state = BossClient.StrOf(d, "service_health") == "offline" ? "FAULT" : "WAITING";
            }

            var quota = BossClient.ObjOf(d, "timed_release_quota");
            double limit = quota == null ? -1 : BossClient.NumOf(quota, "current_limit", -1);
            double occupied = quota == null ? -1 : BossClient.NumOf(quota, "occupied", -1);
            bool quotaOn = quota != null && BossClient.NumOf(quota, "enabled", 0) > 0 && limit >= 0 && occupied >= 0;
            bool quotaFull = quotaOn && BossClient.NumOf(quota, "current_full", 0) > 0;

            double total = quotaOn ? limit : BossClient.NumOf(d, "daily_total", -1);
            double dailyRemain = BossClient.NumOf(d, "daily_remaining", -1);
            double remaining;
            if (state == "SOLD_OUT" && total > 0) remaining = 0;
            else if (quotaOn && total > 0 && dailyRemain >= 0) remaining = Math.Min(dailyRemain, total - occupied);
            else remaining = dailyRemain >= 0 ? dailyRemain : BossClient.NumOf(d, "system_remaining", -1);

            double ratio = 0;
            Color color = Theme.TextDim;
            string text = "余量 —";
            if (remaining >= 0 && total > 0)
            {
                double pct = Math.Max(0, Math.Min(100, remaining / total * 100));
                ratio = pct / 100.0;
                color = pct > 30 ? Theme.Ok : pct > 10 ? Color.FromArgb(230, 170, 80) : Theme.Err;
                text = string.Format("{0:0} / {1:0} · {2:0}%  {3}", remaining, total, pct,
                    quotaFull ? "本时段已满" : StateText(state));
            }
            if (state == "SOLD_OUT" || state == "FAULT") color = Theme.Err;
            _gauge.Set(ratio, color);
            _gaugeText.ForeColor = color;
            _gaugeText.Text = text;
        }

        void LoadAccount()
        {
            RunBg(delegate
            {
                var pts = _api.GetPoints();
                var balance = BossClient.ObjOf(pts, "balance");
                double available = balance == null
                    ? BossClient.NumOf(pts, "available", 0)
                    : BossClient.NumOf(balance, "available",
                        BossClient.NumOf(balance, "settled", 0) - BossClient.NumOf(balance, "held", 0));
                double price = _api.GetPrice();
                var orders = _api.ListOrders();
                Ui(delegate
                {
                    _balance = available;
                    _price = price;
                    _lblBalanceBig.Text = available.ToString("0");
                    _lblAccount.Text = "账号 " + (_api.QQ ?? "—");
                    foreach (var o in orders)
                    {
                        string st = BossClient.StrOf(o, "status");
                        if (IsActiveStatus(st)) UpsertOrder(o);
                    }
                    RebuildOrderCards();
                    if (_activeOrders.Count > 0) _poll.Start();
                });
            }, delegate (Exception ex)
            {
                Ui(delegate
                {
                    var be = ex as BossApiException;
                    if (be != null && be.Status == 401)
                    {
                        _api.Logout();
                        ShowPage(false);
                        ShowIntro();
                        Status("登录已失效，请重新登录", true);
                    }
                    else Status("加载失败：" + ex.Message, true);
                });
            });
        }

        string DungeonOf(Dictionary<string, object> o)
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

        // ---------------- 下单 / 轮询 / 取消 ----------------

        static bool IsActiveStatus(string st)
        {
            return st == "creating" || st == "pending" || st == "claimed" ||
                   st == "running" || st == "manual_review";
        }

        void UpsertOrder(Dictionary<string, object> o)
        {
            long id = (long)BossClient.NumOf(o, "id", 0);
            if (id <= 0) return;
            for (int i = 0; i < _activeOrders.Count; i++)
            {
                if ((long)BossClient.NumOf(_activeOrders[i], "id", 0) == id)
                {
                    _activeOrders[i] = o;
                    return;
                }
            }
            _activeOrders.Add(o);
        }

        void RemoveOrder(long id)
        {
            for (int i = _activeOrders.Count - 1; i >= 0; i--)
                if ((long)BossClient.NumOf(_activeOrders[i], "id", 0) == id) _activeOrders.RemoveAt(i);
        }

        internal void SubmitFromDialog(int channel, int room, string pass)
        {
            if (!_api.LoggedIn) { Status("请先登录", true); return; }
            if (_activeOrders.Count > 0) { Status("还有进行中的订单，先等它结束或取消", true); return; }
            if (channel < 1 || channel > 8 || room < 1 || room > 9999)
            {
                Status("频道 1~8、房间 1~9999", true);
                return;
            }
            pass = pass ?? "";
            string key = channel + "|" + room + "|" + pass;
            if (key != _reqKey) { _reqKey = key; _reqId = Guid.NewGuid().ToString(); }

            Status("正在下单…", false);
            string reqId = _reqId;
            RunBg(delegate
            {
                var o = _api.CreateOrder(channel, room, pass, reqId);
                Ui(delegate
                {
                    _reqKey = "";
                    UpsertOrder(o);
                    RebuildOrderCards();
                    Status("已受理，轮询状态中…", false);
                    _poll.Start();
                    RefreshAvailability();
                });
            }, delegate (Exception ex)
            {
                Ui(delegate { Status("下单失败：" + ex.Message, true); });
            });
        }

        void PollTick()
        {
            if (_activeOrders.Count == 0) { _poll.Stop(); return; }
            var ids = new List<long>();
            foreach (var o in _activeOrders)
            {
                long id = (long)BossClient.NumOf(o, "id", 0);
                if (id > 0) ids.Add(id);
            }
            if (ids.Count == 0) { _poll.Stop(); return; }

            RunBg(delegate
            {
                foreach (long id in ids)
                {
                    try
                    {
                        var o = _api.GetOrder(id);
                        Ui(delegate
                        {
                            string st = BossClient.StrOf(o, "status");
                            if (IsActiveStatus(st)) UpsertOrder(o);
                            else
                            {
                                RemoveOrder(id);
                                Status(st == "succeeded" ? "订单已完成" : "订单结束：" + StatusText(st), st != "succeeded");
                                LoadAccount();
                            }
                            RebuildOrderCards();
                        });
                    }
                    catch (BossApiException be)
                    {
                        if (be.Status == 404)
                            Ui(delegate { RemoveOrder(id); RebuildOrderCards(); });
                    }
                    catch { }
                }
                Ui(delegate { if (_activeOrders.Count == 0) _poll.Stop(); });
            });
        }

        void CancelOrder(long id)
        {
            if (id <= 0) return;
            if (!ConfirmDialog.Ask(this, "取消订单", "确定取消这单进行中的订单吗？")) return;
            Status("正在取消…", false);
            RunBg(delegate
            {
                var o = _api.CancelOrder(id);
                Ui(delegate
                {
                    string st = BossClient.StrOf(o, "status");
                    Status(st == "cancelled" ? "订单已取消，积分已释放" : "取消已受理，继续查询…", false);
                });
            }, delegate (Exception ex) { Ui(delegate { Status("取消失败：" + ex.Message, true); }); });
        }

        // ---------------- 进行中订单卡片 ----------------

        void RebuildOrderCards()
        {
            foreach (Control c in _ordersHost.Controls) c.Dispose();
            _ordersHost.Controls.Clear();
            _ordersTitle.Visible = _activeOrders.Count > 0;
            foreach (var o in _activeOrders)
                _ordersHost.Controls.Add(BuildOrderCard(o));
            LayoutOrderCards();
        }

        Panel BuildOrderCard(Dictionary<string, object> o)
        {
            long id = (long)BossClient.NumOf(o, "id", 0);
            string status = BossClient.StrOf(o, "status") ?? "";
            string dungeon = DungeonOf(o);
            string failure = BossClient.StrOf(o, "failure_reason");
            if (string.IsNullOrEmpty(failure)) failure = FailureText(BossClient.StrOf(o, "failure_code"));

            var card = new Panel { BackColor = Theme.Card };
            card.Paint += delegate (object s2, PaintEventArgs e2)
            {
                var r = new RectangleF(0.5f, 0.5f, card.Width - 1, card.Height - 1);
                Theme.DrawRounded(e2.Graphics, r, 6, Theme.Border, 1f);
            };

            var title = new Label
            {
                Text = "订单 " + (BossClient.StrOf(o, "order_no") ?? "-"),
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 8F, FontStyle.Bold),
                AutoSize = false,
                Location = new Point(Dpi.S(8), Dpi.S(6)),
                Size = new Size(Dpi.S(150), Dpi.S(16)),
            };
            card.Controls.Add(title);

            var st = new Label
            {
                Text = StatusText(status),
                ForeColor = StatusColor(status),
                Font = Theme.UiFont("Segoe UI", 8F, FontStyle.Bold),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(card.Width - Dpi.S(76), Dpi.S(6)),
                Size = new Size(Dpi.S(68), Dpi.S(16)),
            };
            card.Controls.Add(st);

            string detail = BossClient.NumOf(o, "channel_no", 0).ToString("0") + "区-" +
                            BossClient.NumOf(o, "room_no", 0).ToString("0") + "房";
            if (!string.IsNullOrEmpty(dungeon)) detail += " · " + dungeon;
            var d = new Label
            {
                Text = detail,
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 8F),
                AutoSize = false,
                Location = new Point(Dpi.S(8), Dpi.S(24)),
                Size = new Size(card.Width - Dpi.S(16), Dpi.S(16)),
            };
            card.Controls.Add(d);

            if (!string.IsNullOrEmpty(failure))
            {
                var fl = new Label
                {
                    Text = failure,
                    ForeColor = Theme.Err,
                    Font = Theme.UiFont("Segoe UI", 8F),
                    AutoSize = false,
                    Location = new Point(Dpi.S(8), Dpi.S(40)),
                    Size = new Size(card.Width - Dpi.S(16), Dpi.S(16)),
                };
                card.Controls.Add(fl);
            }

            var cancel = new Button
            {
                Text = "取消订单",
                Size = new Size(Dpi.S(64), Dpi.S(22)),
                Location = new Point(card.Width - Dpi.S(72), Dpi.S(50)),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = Theme.Err,
                Font = Theme.UiFont("Segoe UI", 8F),
                Cursor = Cursors.Hand,
                Tag = id,
            };
            cancel.FlatAppearance.BorderSize = 0;
            cancel.Click += delegate { CancelOrder((long)cancel.Tag); };
            card.Controls.Add(cancel);

            card.Tag = id;
            return card;
        }

        void LayoutOrderCards()
        {
            int w = Math.Max(Dpi.S(80), _ordersHost.ClientSize.Width - Dpi.S(8));
            int y = 0;
            foreach (Control c in _ordersHost.Controls)
            {
                c.SetBounds(Dpi.S(2), y, w, Dpi.S(78));
                y += Dpi.S(84);
            }
        }

        // ---------------- 文案 ----------------

        /// <summary>平台供应状态 → 中文（READY 显示为「可下单」）</summary>
        static string StateText(string state)
        {
            switch (state)
            {
                case "READY": return "可下单";
                case "SOLD_OUT": return "已售罄";
                case "WAITING": return "等待放量";
                case "FAULT": return "服务异常";
                case "WINDOW_FULL": return "本时段已满";
                default: return string.IsNullOrEmpty(state) ? "" : state;
            }
        }

        /// <summary>北京时间（UTC+8）决定当前 Boss 号时段：00-08 / 08-18 / 18-24</summary>
        void UpdateWindowLabel()
        {
            int hour = DateTime.UtcNow.AddHours(8).Hour;
            string range = hour < 8 ? "00:00~08:00" : hour < 18 ? "08:00~18:00" : "18:00~24:00";
            _gaugeCap.Text = "当前时段平台余量（" + range + "）";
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

        static string FailureText(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            switch (code)
            {
                case "ROOM_NOT_FOUND": return "没找到房间";
                case "ROOM_PASSWORD_INVALID": return "房间密码错误";
                case "NO_PLAY_SEAT": return "没有游戏位";
                case "WATCHER_TIMEOUT": return "观战超时";
                case "WAIT_OWNER_TIMEOUT": return "等房主超时";
                case "DUNGEON_NOT_SELECTED": return "房主未选副本";
                case "WAIT_DUNGEON_TIMEOUT": return "等副本超时";
                case "ARRIVAL_TIMEOUT": return "Boss 号未进房（不扣次数）";
                case "BOSS_QUOTA_EXHAUSTED":
                case "NO_BOSS_QUOTA": return "Boss 次数耗尽";
                case "VIP_EXPIRED": return "账号 VIP 过期";
                case "LOGIN_FAILED": return "平台账号登录失败";
                case "ACCOUNT_ABNORMAL": return "平台账号异常";
                default: return code;
            }
        }

        // ---------------- 线程 ----------------

        void RunBg(Action work) { RunBg(work, null); }

        void RunBg(Action work, Action<Exception> fail)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { work(); }
                catch (Exception ex)
                {
                    if (fail != null) fail(ex);
                    else Ui(delegate { Status(ex.Message, true); });
                }
            });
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

        void Status(string text, bool error)
        {
            _msg.ForeColor = error ? Theme.Err : Theme.TextDim;
            _msg.Text = text;
        }

        // ---------------- 控件工具 ----------------

        static void MakeBtn(Button b, string text, EventHandler click)
        {
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Theme.Card;
            b.ForeColor = Theme.TextMain;
            b.Font = Theme.UiFont("Segoe UI", 8.5F);
            b.Cursor = Cursors.Hand;
            b.FlatAppearance.BorderSize = 0;
            b.Click += click;
        }

        static void StyleBox(TextBox tb, Control parent, int x, int y, int w)
        {
            tb.Location = new Point(x, y);
            tb.Size = new Size(w, Dpi.S(26));
            tb.Font = Theme.UiFont("Segoe UI", 9F);
            tb.BackColor = Theme.Card;
            tb.ForeColor = Theme.TextMain;
            parent.Controls.Add(tb);
        }

        static void AddLabel(Control parent, string text, int x, int y)
        {
            var l = new Label
            {
                Text = text,
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 8.5F),
                AutoSize = true,
                Location = new Point(x, y),
            };
            parent.Controls.Add(l);
        }
    }
}
