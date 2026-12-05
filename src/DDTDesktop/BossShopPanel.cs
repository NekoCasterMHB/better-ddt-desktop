// Boss 战下单面板（右侧工具，280px；开放接口 v1）
//   顶部始终有区服选择（123 / 4 / 5），登录前先选区服（新 QQ 首登奖励发往该区）
//   登录后：账号卡（QQ/邀请码/切换账号）→ 余额/单价 → 库存与并发 → 下单/历史/充值/转区
using System;
using System.Collections.Generic;
using System.Diagnostics;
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
        readonly Label _footer = new Label();
        readonly Label _zoneCap = new Label();
        readonly SelectBox _zone = new SelectBox();
        readonly Button _btnRefresh = new Button();

        readonly Panel _intro = new Panel(), _auth = new Panel(), _order = new Panel();
        readonly Label _introTitle = new Label(), _introDesc = new Label(), _introGift = new Label();
        readonly Label _authTitle = new Label();
        readonly Button _btnRegEntry = new Button(), _btnLoginEntry = new Button();
        readonly TextBox _qq = new TextBox(), _code = new TextBox();
        readonly Button _btnSendCode = new Button(), _btnAction = new Button(), _btnAuthBack = new Button();
        bool _registerMode, _authBusy;

        readonly Panel _accountCard = new Panel();
        readonly Label _lblAccount = new Label(), _lblConc = new Label();
        readonly Button _btnSwitch = new Button();

        readonly Label _lblBalCap = new Label(), _lblBalanceBig = new Label(), _lblPrice = new Label();
        readonly Label _lblPaid = new Label(), _lblAvail = new Label(), _lblConsHint = new Label();
        readonly Label _gaugeCap = new Label(), _gaugeText = new Label();
        readonly SupplyGauge _gauge = new SupplyGauge();
        readonly Button _btnOrder = new Button(), _btnHistory = new Button(),
                       _btnRecharge = new Button(), _btnTransfer = new Button();
        readonly Label _ordersTitle = new Label();
        readonly Panel _ordersHost = new Panel();
        readonly List<Dictionary<string, object>> _activeOrders = new List<Dictionary<string, object>>();

        readonly System.Windows.Forms.Timer _poll = new System.Windows.Forms.Timer { Interval = 1600 };
        readonly System.Windows.Forms.Timer _clock = new System.Windows.Forms.Timer { Interval = 60000 };
        readonly System.Windows.Forms.Timer _cooldown = new System.Windows.Forms.Timer { Interval = 1000 };

        string _reqId = "", _reqKey = "";
        double _available, _basePrice;
        string _rechargeUrl = "", _transferUrl = "";
        int _cooldownLeft;
        string _zoneState = "";

        // /me 的库存与代售状态
        string _availText = "";
        bool _availCanOrder = true, _consCanOrder, _consignmentMode, _priceBusy, _consHintOn;
        double _readySlots, _paidAvailable, _giftRemaining, _consLowest = -1, _estimatedPrice;

        public BossShopPanel()
        {
            BackColor = Theme.Panel;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);

            BuildTop();
            BuildIntro();
            BuildAuth();
            BuildAccount();
            Controls.Add(_intro);
            Controls.Add(_auth);
            Controls.Add(_order);

            _poll.Tick += delegate { PollTick(); };
            _cooldown.Tick += delegate { CooldownTick(); };
            _clock.Tick += delegate
            {
                UpdateWindowCaption();
                if (!Visible || !_api.LoggedIn) return;
                RefreshAvailability();
                RefreshMe();   // 库存/代售行情每分钟刷新一次，避免展示过期的可下单状态
            };
            _clock.Start();

            ShowPage(_api.LoggedIn);
            if (_api.LoggedIn) { if (!string.IsNullOrEmpty(_api.QQ)) _qq.Text = _api.QQ; LoadAccount(); }
            else ShowIntro();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible)
            {
                // 面板关闭时停止轮询，避免后台空转；再次打开会重新拉取在途订单
                _poll.Stop();
                return;
            }
            if (_api.LoggedIn) LoadAccount();
        }

        protected override void Dispose(bool disposing)
        {
            try { _poll.Stop(); _poll.Dispose(); } catch { }
            try { _cooldown.Stop(); _cooldown.Dispose(); } catch { }
            try { _clock.Stop(); _clock.Dispose(); } catch { }
            base.Dispose(disposing);
        }

        // ---------------- 顶部：区服 + 状态 ----------------

        void BuildTop()
        {
            _zoneCap.Text = "区服";
            _zoneCap.ForeColor = Theme.TextDim;
            _zoneCap.Font = new Font("Segoe UI", 8.5F);
            _zoneCap.AutoSize = true;
            Controls.Add(_zoneCap);

            _zone.Items = new[] { "1-3 合区", "4 区", "5 区" };
            _zone.SetSelected(BossClient.ZoneIndex(_api.Zone));
            _zone.Changed += delegate
            {
                _api.SelectZone(BossClient.Zones[_zone.SelectedIndex]);
                _activeOrders.Clear();
                RebuildOrderCards();
                if (_api.LoggedIn) LoadAccount();
                else Status("已选择区服：" + BossClient.ZoneLabel(_api.Zone), false);
            };
            Controls.Add(_zone);

            MakeBtn(_btnRefresh, "刷新", delegate { if (_api.LoggedIn) LoadAccount(); });
            _btnRefresh.Font = new Font("Segoe UI", 8F);
            Controls.Add(_btnRefresh);

            _msg.ForeColor = Theme.TextDim;
            _msg.Font = new Font("Segoe UI", 8F);
            Controls.Add(_msg);

            _footer.Text = "boss123区 群号：1081436195" + Environment.NewLine +
                           "boss4区 群号：1063546388" + Environment.NewLine +
                           "boss5区 群号：1049370543" + Environment.NewLine +
                           "充值问题联系QQ：1092377056";
            _footer.ForeColor = Theme.TextDim;
            _footer.Font = new Font("Segoe UI", 9F);
            _footer.AutoSize = false;
            Controls.Add(_footer);
        }

        // ---------------- 登录 ----------------

        void BuildIntro()
        {
            _intro.BackColor = Theme.Panel;
            _introTitle.Text = "仅支持第七大道怀旧服 1-3 / 4 / 5 区";
            _introTitle.ForeColor = Theme.TextDim;
            _introTitle.Font = new Font("Segoe UI", 8F);
            _introTitle.AutoSize = false;
            _intro.Controls.Add(_introTitle);

            _introDesc.Text = "快捷开 Boss、自动等待、按进度提示移交房主";
            _introDesc.ForeColor = Theme.TextMain;
            _introDesc.Font = new Font("Segoe UI", 9F);
            _intro.Controls.Add(_introDesc);

            _introGift.Text = "新 QQ 首次登录赠送体验积分";
            _introGift.ForeColor = Theme.AccentHover;
            _introGift.Font = new Font("Segoe UI", 8.5F);
            _intro.Controls.Add(_introGift);

            MakeBtn(_btnRegEntry, "注册新账户", delegate { ShowAuth(true); });
            _btnRegEntry.BackColor = Theme.Accent;
            _btnRegEntry.ForeColor = Color.White;
            _btnRegEntry.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            _intro.Controls.Add(_btnRegEntry);

            MakeBtn(_btnLoginEntry, "已有账号登录", delegate { ShowAuth(false); });
            _btnLoginEntry.Font = new Font("Segoe UI", 9.5F);
            _intro.Controls.Add(_btnLoginEntry);
        }

        void BuildAuth()
        {
            _auth.BackColor = Theme.Panel;
            _auth.Visible = false;

            _authTitle.ForeColor = Theme.TextMain;
            _authTitle.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            _auth.Controls.Add(_authTitle);

            AddLabel(_auth, "QQ 号", 14, 36);
            StyleBox(_qq, _auth, 14, 54, 252);
            _qq.MaxLength = 12;

            AddLabel(_auth, "邮箱验证码", 14, 88);
            StyleBox(_code, _auth, 14, 106, 252);
            _code.MaxLength = 6;
            _code.TextChanged += delegate
            {
                if (!_registerMode && !_authBusy && _code.Text.Trim().Length == 6) DoSubmit();
            };

            MakeBtn(_btnSendCode, "发送验证码", delegate { SendCode(); });
            _auth.Controls.Add(_btnSendCode);

            MakeBtn(_btnAction, "登录", delegate { DoSubmit(); });
            _btnAction.BackColor = Theme.Accent;
            _btnAction.ForeColor = Color.White;
            _btnAction.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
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
            _footer.BringToFront();
        }

        void ShowAuth(bool register)
        {
            _registerMode = register;
            _intro.Visible = false;
            _order.Visible = false;
            _auth.Visible = true;
            _auth.BringToFront();
            _footer.BringToFront();
            _code.Text = "";
            _authTitle.Text = register ? "注册新账号" : "登录已有账号";
            _btnAction.Text = register ? "注册并登录" : "登录";
            if (!string.IsNullOrEmpty(_api.QQ)) _qq.Text = _api.QQ;
            Status(register
                ? "先「发送验证码」，收到邮件验证码后点「注册并登录」"
                : "先「发送验证码」，填满 6 位自动登录", false);
        }

        void ShowPage(bool account)
        {
            _order.Visible = account;
            _auth.Visible = false;
            _intro.Visible = !account;
            _btnRefresh.Visible = account;
            if (account) _order.BringToFront();
            _footer.BringToFront();
        }

        // ---------------- 账户页 ----------------

        void BuildAccount()
        {
            _order.BackColor = Theme.Panel;
            _order.Visible = false;

            _accountCard.BackColor = Theme.Card;
            _accountCard.Paint += delegate (object s2, PaintEventArgs e2)
            {
                var r = new RectangleF(0.5f, 0.5f, _accountCard.Width - 1, _accountCard.Height - 1);
                Theme.DrawRounded(e2.Graphics, r, 6, Theme.Border, 1f);
            };
            _order.Controls.Add(_accountCard);

            _lblAccount.ForeColor = Theme.TextMain;
            _lblAccount.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            _accountCard.Controls.Add(_lblAccount);

            MakeBtn(_btnSwitch, "切换账号", delegate { DoLogout(); });
            _btnSwitch.Font = new Font("Segoe UI", 8F);
            _btnSwitch.ForeColor = Theme.AccentHover;
            _accountCard.Controls.Add(_btnSwitch);

            _lblBalCap.Text = "可用积分";
            _lblBalCap.ForeColor = Theme.TextDim;
            _lblBalCap.Font = new Font("Segoe UI", 8F);
            _accountCard.Controls.Add(_lblBalCap);

            _lblBalanceBig.Text = "—";
            _lblBalanceBig.ForeColor = Theme.TextMain;
            _lblBalanceBig.Font = new Font("Segoe UI", 18F, FontStyle.Bold);
            _lblBalanceBig.AutoSize = false;
            _accountCard.Controls.Add(_lblBalanceBig);

            MakeBtn(_btnRecharge, "充值", delegate { OpenLink(_rechargeUrl, "充值"); });
            _btnRecharge.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            _btnRecharge.BackColor = Color.FromArgb(190, 62, 62);
            _btnRecharge.ForeColor = Color.White;
            _btnRecharge.FlatAppearance.MouseOverBackColor = Color.FromArgb(216, 84, 84);
            _accountCard.Controls.Add(_btnRecharge);

            // 付费积分 / 赠金：代售单只能用付费积分，下单前让玩家一眼看清
            _lblPaid.ForeColor = Theme.TextDim;
            _lblPaid.Font = new Font("Segoe UI", 8.5F);
            _lblPaid.AutoSize = false;
            _accountCard.Controls.Add(_lblPaid);

            _lblConc.ForeColor = Theme.TextDim;
            _lblConc.Font = new Font("Segoe UI", 8F);
            _order.Controls.Add(_lblConc);

            _lblPrice.ForeColor = Theme.TextDim;
            _lblPrice.Font = new Font("Segoe UI", 8F);
            _order.Controls.Add(_lblPrice);

            _gaugeCap.ForeColor = Theme.TextDim;
            _gaugeCap.Font = new Font("Segoe UI", 8F);
            _order.Controls.Add(_gaugeCap);

            _order.Controls.Add(_gauge);

            _gaugeText.ForeColor = Theme.TextDim;
            _gaugeText.Font = new Font("Segoe UI", 8F);
            _order.Controls.Add(_gaugeText);
            UpdateWindowCaption();

            // 平台第一方实时状态（availability）——售罄时这里会变红
            _lblAvail.ForeColor = Theme.TextDim;
            _lblAvail.Font = new Font("Segoe UI", 8F);
            _order.Controls.Add(_lblAvail);

            // 平台售罄、第三方代售可下单时的提示（仅在代售模式下显示）
            _lblConsHint.ForeColor = Theme.AccentHover;
            _lblConsHint.Font = new Font("Segoe UI", 8F);
            _lblConsHint.Visible = false;
            _order.Controls.Add(_lblConsHint);

            MakeBtn(_btnOrder, "下单", delegate { OpenOrderDialog(); });
            _btnOrder.BackColor = Theme.Accent;
            _btnOrder.ForeColor = Color.White;
            _btnOrder.FlatAppearance.MouseOverBackColor = Theme.AccentHover;
            _btnOrder.Font = new Font("Segoe UI", 10.5F, FontStyle.Bold);
            _order.Controls.Add(_btnOrder);

            MakeBtn(_btnHistory, "历史订单", delegate { OpenHistoryDialog(); });
            _btnHistory.Font = new Font("Segoe UI", 8.5F);
            _order.Controls.Add(_btnHistory);

            MakeBtn(_btnTransfer, "转积分", delegate { OpenLink(_transferUrl, "转积分"); });
            _btnTransfer.Font = new Font("Segoe UI", 8.5F);
            _order.Controls.Add(_btnTransfer);

            _ordersTitle.Text = "进行中的订单";
            _ordersTitle.ForeColor = Theme.TextDim;
            _ordersTitle.Font = new Font("Segoe UI", 8.5F);
            _ordersTitle.Visible = false;
            _order.Controls.Add(_ordersTitle);

            _ordersHost.BackColor = Theme.Panel;
            _ordersHost.AutoScroll = true;
            _order.Controls.Add(_ordersHost);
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
            _zoneCap.Location = new Point(Dpi.S(14), Dpi.S(10));
            _zone.SetBounds(Dpi.S(48), Dpi.S(6), Dpi.S(110), Dpi.S(26));
            _btnRefresh.SetBounds(Math.Max(Dpi.S(14), w - Dpi.S(60)), Dpi.S(7), Dpi.S(46), Dpi.S(24));
            _msg.SetBounds(Dpi.S(14), Dpi.S(38), Math.Max(Dpi.S(60), w - Dpi.S(28)), Dpi.S(16));

            int top = Dpi.S(60);
            int pageH = Math.Max(Dpi.S(120), h - top);
            _intro.SetBounds(0, top, w, pageH);
            _auth.SetBounds(0, top, w, pageH);
            _order.SetBounds(0, top, w, pageH);

            _introTitle.SetBounds(Dpi.S(14), Dpi.S(4), w - Dpi.S(28), Dpi.S(16));
            _introDesc.SetBounds(Dpi.S(14), Dpi.S(24), w - Dpi.S(28), Dpi.S(20));
            _introGift.SetBounds(Dpi.S(14), Dpi.S(48), w - Dpi.S(28), Dpi.S(18));
            _btnRegEntry.SetBounds(Dpi.S(14), Dpi.S(80), w - Dpi.S(28), Dpi.S(42));
            _btnLoginEntry.SetBounds(Dpi.S(14), Dpi.S(130), w - Dpi.S(28), Dpi.S(42));

            _authTitle.SetBounds(Dpi.S(14), Dpi.S(4), w - Dpi.S(28), Dpi.S(22));
            _btnSendCode.SetBounds(Dpi.S(14), Dpi.S(142), w - Dpi.S(28), Dpi.S(30));
            _btnAction.SetBounds(Dpi.S(14), Dpi.S(178), w - Dpi.S(28), Dpi.S(40));
            _btnAuthBack.SetBounds(Dpi.S(14), Dpi.S(226), Dpi.S(80), Dpi.S(24));

            // 账号卡（账号 / 可用积分 / 付费+赠金）
            _accountCard.SetBounds(Dpi.S(14), Dpi.S(2), w - Dpi.S(28), Dpi.S(88));
            _lblAccount.SetBounds(Dpi.S(10), Dpi.S(6), Math.Max(Dpi.S(60), _accountCard.Width - Dpi.S(92)), Dpi.S(18));
            _btnSwitch.SetBounds(_accountCard.Width - Dpi.S(82), Dpi.S(4), Dpi.S(72), Dpi.S(22));
            _lblBalCap.SetBounds(Dpi.S(10), Dpi.S(28), Dpi.S(80), Dpi.S(14));
            _lblBalanceBig.SetBounds(Dpi.S(10), Dpi.S(40), Math.Max(Dpi.S(50), _accountCard.Width - Dpi.S(96)), Dpi.S(28));
            _btnRecharge.SetBounds(_accountCard.Width - Dpi.S(78), Dpi.S(34), Dpi.S(64), Dpi.S(26));
            _lblPaid.SetBounds(Dpi.S(10), Dpi.S(70), Math.Max(Dpi.S(80), _accountCard.Width - Dpi.S(20)), Dpi.S(16));

            _lblConc.SetBounds(Dpi.S(14), Dpi.S(104), Dpi.S(150), Dpi.S(16));
            _lblPrice.SetBounds(Math.Max(Dpi.S(14), w - Dpi.S(116)), Dpi.S(104), Dpi.S(102), Dpi.S(16));

            _gaugeCap.SetBounds(Dpi.S(14), Dpi.S(122), Math.Max(Dpi.S(120), w - Dpi.S(28)), Dpi.S(16));
            _gauge.SetBounds(Dpi.S(14), Dpi.S(140), Math.Max(Dpi.S(60), w - Dpi.S(28)), Dpi.S(10));
            _gaugeText.SetBounds(Dpi.S(14), Dpi.S(154), Math.Max(Dpi.S(60), w - Dpi.S(28)), Dpi.S(16));
            _lblAvail.SetBounds(Dpi.S(14), Dpi.S(170), Math.Max(Dpi.S(60), w - Dpi.S(28)), Dpi.S(16));
            _lblConsHint.SetBounds(Dpi.S(14), Dpi.S(186), Math.Max(Dpi.S(60), w - Dpi.S(28)), Dpi.S(16));

            int y = Dpi.S(190);
            if (_consignmentMode) y += Dpi.S(18);
            _btnOrder.SetBounds(Dpi.S(14), y, w - Dpi.S(28), Dpi.S(40));
            y += Dpi.S(48);
            int bw = Math.Max(Dpi.S(60), (w - Dpi.S(28) - Dpi.S(8)) / 2);
            _btnHistory.SetBounds(Dpi.S(14), y, bw, Dpi.S(30));
            _btnTransfer.SetBounds(Dpi.S(20) + bw, y, bw, Dpi.S(30));
            y += Dpi.S(36);

            _ordersTitle.SetBounds(Dpi.S(14), y, w - Dpi.S(28), Dpi.S(16));
            int listTop = y + Dpi.S(18);
            int footerH = Dpi.S(76);
            _footer.SetBounds(Dpi.S(14), Math.Max(Dpi.S(60), h - footerH - Dpi.S(6)),
                              Math.Max(Dpi.S(80), w - Dpi.S(28)), footerH);
            _footer.BringToFront();
            int hostBottom = Math.Max(listTop + Dpi.S(60), (h - footerH - Dpi.S(6)) - top);
            _ordersHost.SetBounds(Dpi.S(6), listTop, w - Dpi.S(12), Math.Max(Dpi.S(60), hostBottom - listTop - Dpi.S(4)));

            LayoutOrderCards();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Border, 1))
                e.Graphics.DrawLine(pen, 0, Dpi.S(56), Width, Dpi.S(56));
        }

        // ---------------- 登录 / 注册 ----------------

        void SendCode()
        {
            string qq = _qq.Text.Trim();
            if (qq.Length < 5) { Status("请先填 QQ 号", true); return; }
            if (_cooldownLeft > 0) return;
            _btnSendCode.Enabled = false;
            Status("正在发送邮箱验证码…（区服 " + BossClient.ZoneLabel(_api.Zone) + "）", false);
            RunBg(delegate
            {
                _api.SendCode(qq);
                Ui(delegate
                {
                    Status("验证码已发送到 " + qq + "@qq.com", false);
                    StartCooldown();
                });
            }, delegate (Exception ex)
            {
                Ui(delegate
                {
                    _btnSendCode.Enabled = true;
                    Status("发送失败：" + ex.Message, true);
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
                _api.Login(qq, code, _api.ReferralCode);
                Ui(delegate
                {
                    _authBusy = false;
                    _btnAction.Enabled = true;
                    if (reg)
                    {
                        MessageBox.Show(this,
                            "首次登录的新 QQ 会自动创建账号，赠送积分可能延迟 1~3 分钟到账。",
                            "注册成功");
                    }
                    Status(reg ? "注册成功，已登录" : "登录成功", false);
                    ShowPage(true);
                    LoadAccount();
                });
            }, delegate (Exception ex)
            {
                Ui(delegate
                {
                    _authBusy = false;
                    _btnAction.Enabled = true;
                    Status((reg ? "注册失败：" : "登录失败：") + ex.Message, true);
                });
            });
        }

        void DoLogout()
        {
            if (_activeOrders.Count > 0 && !ConfirmDialog.Ask(this, "切换账号", "当前还有进行中的订单，确定切换账号吗？")) return;
            _poll.Stop();
            // 先在本机清 Token，再把旧 Token 交给后台吊销（失败不影响切账号）
            string oldToken = _api.Token;
            _api.Logout();
            RunBg(delegate { _api.RevokeToken(oldToken); });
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

        // ---------------- 账户数据 ----------------

        void LoadAccount()
        {
            if (!_api.LoggedIn) return;
            string zone = _api.Zone;
            RunBg(delegate
            {
                var me = _api.Me();
                var orders = _api.ListOrders(20, 0);
                Dictionary<string, object> pub = null;
                try { pub = _api.GetPublicAvailability(); } catch { }
                Ui(delegate
                {
                    if (zone != _api.Zone) return;   // 期间切了区服，丢弃旧结果
                    RenderMe(me);
                    if (pub != null) RenderPublicAvailability(pub);
                    _activeOrders.Clear();
                    var arr = BossClient.Arr(orders, "items") ?? new object[0];
                    foreach (var o in arr)
                    {
                        var item = o as Dictionary<string, object>;
                        if (item != null && !BossClient.Bool(item, "is_terminal") && IsActiveStatus(BossClient.Str(item, "status")))
                            _activeOrders.Add(item);
                    }
                    RebuildOrderCards();
                    if (_activeOrders.Count > 0) _poll.Start();
                    else _poll.Stop();
                });
            }, delegate (Exception ex) { Ui(delegate { HandleAuthError(ex); }); });
        }

        /// <summary>只刷新账户（余额/单价/在途），不动订单列表与轮询</summary>
        void RefreshMe()
        {
            if (!_api.LoggedIn) return;
            string zone = _api.Zone;
            RunBg(delegate
            {
                var me = _api.Me();
                Ui(delegate { if (zone == _api.Zone) RenderMe(me); });
            }, delegate (Exception ex) { Ui(delegate { HandleAuthError(ex); }); });
        }

        void RenderMe(Dictionary<string, object> me)
        {
            var pts = BossClient.Obj(me, "points");
            var pricing = BossClient.Obj(me, "pricing");
            var conc = BossClient.Obj(me, "concurrency");
            var links = BossClient.Obj(me, "links");
            var avail = BossClient.Obj(me, "availability");
            var cons = BossClient.Obj(me, "consignment");

            _available = pts == null ? 0 : BossClient.Num(pts, "available", 0);
            _paidAvailable = pts == null ? 0 : BossClient.Num(pts, "paid_available", _available);
            _giftRemaining = pts == null ? 0 : BossClient.Num(pts, "gift_remaining", 0);
            _basePrice = pricing == null ? 0 : BossClient.Num(pricing, "base_price", 0);
            _estimatedPrice = pricing == null ? _basePrice : BossClient.Num(pricing, "estimated_price", _basePrice);

            // 第一方库存与代售行情
            _availCanOrder = avail == null || BossClient.Bool(avail, "can_order");
            _availText = avail == null ? "" : (BossClient.Str(avail, "status_text") ?? "");
            _readySlots = avail == null ? 0 : BossClient.Num(avail, "ready_slots", 0);
            _consCanOrder = cons != null && BossClient.Bool(cons, "can_order");
            _consLowest = cons == null ? -1 : BossClient.Num(cons, "lowest_price", -1);
            _consignmentMode = !_availCanOrder && _consCanOrder && _consLowest > 0;

            UpdateOrderEnabled();

            // 平台售罄走代售时，大数字显示真正可用于代售的付费积分
            _lblBalCap.Text = _consignmentMode ? "付费积分" : "可用积分";
            _lblAccount.Text = "账号 " + (BossClient.Str(me, "qq_id") ?? _api.QQ ?? "—");
            _lblBalanceBig.Text = (_consignmentMode ? _paidAvailable : _available).ToString("0");
            _lblPaid.Text = _consignmentMode
                ? "赠金 " + _giftRemaining.ToString("0") + "（不可用于第三方）"
                : "付费积分 " + _paidAvailable.ToString("0") + " · 赠金 " + _giftRemaining.ToString("0");

            string price = "单价 " + _estimatedPrice.ToString("0");
            if (_estimatedPrice < _basePrice) price += "\n原价 " + _basePrice.ToString("0");
            if (pricing != null && BossClient.Bool(pricing, "is_mogold")) price += "（摸金）";
            _lblPrice.Text = price;

            if (conc != null)
                _lblConc.Text = "在途订单 " + BossClient.Num(conc, "active_launcher_orders", 0).ToString("0") +
                                " / " + BossClient.Num(conc, "max_launcher_orders", 0).ToString("0");
            else _lblConc.Text = "";

            if (!_consignmentMode && _basePrice > 0 && _available < _basePrice)
                Status("积分不足：需要 " + _basePrice.ToString("0") + "，当前 " + _available.ToString("0") + "（可点充值）", true);
            else if (_msg.Text != null && _msg.Text.StartsWith("积分不足"))
                Status("", false);   // 余额够了就清掉旧的余额不足提示

            _rechargeUrl = links == null ? "" : BossClient.Str(links, "recharge_url") ?? "";
            _transferUrl = links == null ? "" : BossClient.Str(links, "transfer_url") ?? "";
            _btnRecharge.Enabled = _rechargeUrl.Length > 0;
            _btnTransfer.Enabled = _transferUrl.Length > 0;

            bool activated = BossClient.Bool(me, "zone_activated");
            _zoneState = activated ? "" : "（该区未开通，首次下单自动开通）";
            _lblConc.Text += _zoneState;

            RenderSupplyStatus();
        }

        /// <summary>平台第一方库存状态（售罄时红色；代售模式由下方按钮体现）</summary>
        void RenderSupplyStatus()
        {
            _lblAvail.ForeColor = _availCanOrder ? Theme.Ok : Theme.Err;
            string t = _availText;
            if (string.IsNullOrEmpty(t))
                t = _availCanOrder ? "可立即接单" : (_consignmentMode ? "平台已售罄" : "当前不可接单");
            if (_availCanOrder && _readySlots > 0) t += "（余量 " + _readySlots.ToString("0") + "）";
            _lblAvail.Text = "平台：" + t;

            if (_consignmentMode) _lblConsHint.Text = "付费积分下单已开启";
            if (_consHintOn != _consignmentMode)
            {
                _consHintOn = _consignmentMode;
                _lblConsHint.Visible = _consHintOn;
                ApplyLayout();
            }
        }

        /// <summary>下单按钮：平台单按 available>=base_price，代售单按 paid_available>=lowest_price</summary>
        void UpdateOrderEnabled()
        {
            bool ready;
            string text;
            if (_consignmentMode)
            {
                ready = _consLowest > 0 && _paidAvailable >= _consLowest;
                text = ready ? "付费积分下单" : "付费积分不足（去充值）";
            }
            else
            {
                ready = _availCanOrder && _basePrice > 0 && _available >= _basePrice;
                text = !_availCanOrder ? "暂不可下单" : (ready ? "立即下单" : "积分不足（去充值）");
            }
            _btnOrder.Text = text;
            _btnOrder.Enabled = _api.LoggedIn;
            _btnOrder.BackColor = ready ? Theme.Accent : Color.FromArgb(64, 70, 86);
            _btnOrder.ForeColor = ready ? Color.White : Theme.TextDim;
            _btnOrder.Cursor = Cursors.Hand;
        }

        void RefreshAvailability()
        {
            string zone = _api.Zone;
            RunBg(delegate
            {
                var pub = _api.GetPublicAvailability();
                Ui(delegate { if (zone == _api.Zone) RenderPublicAvailability(pub); });
            }, delegate { });
        }

        void UpdateWindowCaption()
        {
            int hour = DateTime.UtcNow.AddHours(8).Hour;
            string range = hour < 8 ? "00:00~08:00" : hour < 18 ? "08:00~18:00" : "18:00~24:00";
            _gaugeCap.Text = "当前时段平台余量（" + range + "）";
        }

        void RenderPublicAvailability(Dictionary<string, object> d)
        {
            if (d == null) return;
            string state = BossClient.Str(d, "supply_state");
            if (string.IsNullOrEmpty(state))
            {
                string adm = BossClient.Str(d, "admission_status");
                double avail = BossClient.Num(d, "available_orders", 0);
                if (adm == "AVAILABLE" && avail > 0) state = "READY";
                else if (adm == "EXHAUSTED") state = "SOLD_OUT";
                else state = BossClient.Str(d, "service_health") == "offline" ? "FAULT" : "WAITING";
            }

            var quota = BossClient.Obj(d, "timed_release_quota");
            double limit = quota == null ? -1 : BossClient.Num(quota, "current_limit", -1);
            double occupied = quota == null ? -1 : BossClient.Num(quota, "occupied", -1);
            bool quotaOn = quota != null && BossClient.Num(quota, "enabled", 0) > 0 && limit >= 0 && occupied >= 0;
            bool quotaFull = quotaOn && BossClient.Num(quota, "current_full", 0) > 0;

            double total = quotaOn ? limit : BossClient.Num(d, "daily_total", -1);
            double dailyRemain = BossClient.Num(d, "daily_remaining", -1);
            double remaining;
            if (state == "SOLD_OUT" && total > 0) remaining = 0;
            else if (quotaOn && total > 0 && dailyRemain >= 0) remaining = Math.Min(dailyRemain, total - occupied);
            else remaining = dailyRemain >= 0 ? dailyRemain : BossClient.Num(d, "system_remaining", -1);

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

        void HandleAuthError(Exception ex)
        {
            var be = ex as BossApiException;
            if (be != null && (be.Status == 401))
            {
                _api.Logout();
                _activeOrders.Clear();
                RebuildOrderCards();
                ShowPage(false);
                ShowIntro();
                Status(be.Code == "SESSION_REPLACED"
                    ? "该账号登录器在线设备已达上限（最多 3 台），本设备已下线"
                    : "登录已过期，请重新登录", true);
                return;
            }
            Status((be != null ? be.Message : ex.Message), true);
        }

        void OpenLink(string url, string what)
        {
            if (string.IsNullOrEmpty(url)) { Status(what + "链接不可用", true); return; }
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { Status("无法打开浏览器：" + url, true); }
        }

        // ---------------- 下单 / 轮询 / 取消 ----------------

        static bool IsActiveStatus(string st)
        {
            return st == "creating" || st == "pending" || st == "claimed" || st == "running";
        }

        void OpenOrderDialog()
        {
            if (!_api.LoggedIn) { Status("请先登录", true); return; }
            if (!_consignmentMode) { ShowOrderDialog(); return; }
            if (_priceBusy) return;

            // 代售：点击后先向服务端询价，模态框里展示的是刚刚查询到的每单价格
            // 主界面不显示询价过程，也不主动查代售价格，避免售罄后残留查询提示
            _priceBusy = true;
            string zone = _api.Zone;
            RunBg(delegate
            {
                var me = _api.Me();
                Ui(delegate
                {
                    _priceBusy = false;
                    if (zone != _api.Zone) return;
                    RenderMe(me);
                    ShowOrderDialog();
                });
            }, delegate (Exception ex)
            {
                Ui(delegate { _priceBusy = false; HandleAuthError(ex); });
            });
        }

        void ShowOrderDialog()
        {
            if (!_api.LoggedIn) { Status("请先登录", true); return; }

            if (_consignmentMode)
            {
                if (_consLowest <= 0) { Status("代售暂不可下单，请刷新", true); return; }
                if (_paidAvailable < _consLowest)
                {
                    Status("付费积分不足：代售需要 " + _consLowest.ToString("0") +
                           "，当前付费 " + _paidAvailable.ToString("0"), true);
                    OfferTopUp("代售仅支持付费积分",
                        "活动赠金不能用于代售单。\n当前付费积分 " + _paidAvailable.ToString("0") +
                        "，当前每单 " + _consLowest.ToString("0") + " 积分。\n可以去官网充值，或从其他区 0 手续费转入。");
                    return;
                }
            }
            else
            {
                if (!_availCanOrder)
                {
                    Status(_availText.Length > 0 ? _availText : "当前平台不可下单", true);
                    RefreshMe();
                    return;
                }
                if (_basePrice > 0 && _available < _basePrice)
                {
                    Status("积分不足：需要 " + _basePrice.ToString("0") + "，当前 " + _available.ToString("0"), true);
                    OfferTopUp("可用积分不足",
                        "平台下单需要 " + _basePrice.ToString("0") + " 分（当前可用 " + _available.ToString("0") +
                        "）。\n可以去官网充值，或从其他区 0 手续费转入。");
                    return;
                }
            }

            var opt = new BossOrderOptions
            {
                ConsignmentMode = _consignmentMode,
                ConsignmentPrice = (long)_consLowest,
                AvailablePoints = _available,
                PaidAvailable = _paidAvailable,
                BasePrice = _basePrice,
                EstimatedPrice = _estimatedPrice,
            };
            using (var dlg = new BossOrderDialog(_api, BossClient.ZoneLabel(_api.Zone), opt, SubmitFromDialog))
                dlg.ShowDialog(this);
        }

        void OpenHistoryDialog()
        {
            if (!_api.LoggedIn) { Status("请先登录", true); return; }
            using (var dlg = new BossHistoryDialog(_api))
                dlg.ShowDialog(this);
        }

        /// <summary>下单框回调：提交一笔新单（consignment=true 时显式走代售履约）</summary>
        internal void SubmitFromDialog(int channel, int room, string pass, bool consignment)
        {
            if (!_api.LoggedIn) { Status("请先登录", true); return; }
            if (channel < 1 || channel > 3 || room <= 0)
            {
                Status("频道 1~3、房间号为正整数", true);
                return;
            }
            long expected = consignment ? (long)_consLowest : 0;
            if (consignment && expected <= 0) { Status("代售价格无效，请刷新后重试", true); return; }
            DoCreateOrder(channel, room, pass, consignment, expected);
        }

        /// <summary>
        /// 真正下单。request_id 只在「同一房间/同一模式/同一价格」的网络超时重试时复用；
        /// 换房间、换模式、价变确认后重下都会生成新的 UUID。
        /// </summary>
        void DoCreateOrder(int channel, int room, string pass, bool consignment, long expected)
        {
            if (!_api.LoggedIn) { Status("请先登录", true); return; }
            pass = pass ?? "";
            string key = _api.Zone + "|" + channel + "|" + room + "|" + pass + "|" +
                         (consignment ? "c" + expected : "p");
            if (key != _reqKey) { _reqKey = key; _reqId = Guid.NewGuid().ToString(); }

            string zone = _api.Zone;
            string reqId = _reqId;
            Status(consignment ? "正在提交代售单…" : "正在下单…", false);
            RunBg(delegate
            {
                var o = _api.CreateOrder(channel, room, pass, reqId,
                                         consignment ? "consignment" : null, expected);
                Ui(delegate
                {
                    if (zone != _api.Zone) return;
                    _reqKey = "";
                    _reqId = "";
                    _activeOrders.Add(o);
                    RebuildOrderCards();
                    Status(consignment ? "代售订单已受理，等待 Boss 号进房…" : "订单已受理，等待 Boss 号进房…", false);
                    _poll.Start();
                    RefreshMe();   // 下单会预占积分，立刻刷新一次余额
                });
            }, delegate (Exception ex)
            {
                Ui(delegate { HandleSubmitError(ex, channel, room, pass, consignment); });
            });
        }

        /// <summary>下单失败分类处理：价变二次确认 / 模式互斥 / 积分不足闭环 / 顶号 / 超时幂等</summary>
        void HandleSubmitError(Exception ex, int channel, int room, string pass, bool consignment)
        {
            var be = ex as BossApiException;
            if (be == null) { _reqKey = ""; Status("下单失败：" + ex.Message, true); return; }

            if (be.Status == 401)
            {
                _reqKey = "";
                HandleAuthError(be);
                return;
            }
            if (be.Status == 0)
            {
                // 没有收到 HTTP 响应：保留 request_id，原样重试不会重复扣费/下单
                Status("下单请求超时，可原样重试", true);
                return;
            }

            switch (be.Code)
            {
                case "CONSIGNMENT_PRICE_CHANGED":
                    {
                        long cur = be.CurrentPrice;
                        _reqKey = "";
                        _reqId = "";
                        RefreshMe();
                        bool go = ConfirmDialog.Ask(this, "代售价格已变动",
                            "代售最低价已变为 " + cur + " 积分，是否按新价继续下单？");
                        if (go && cur > 0) DoCreateOrder(channel, room, pass, true, cur);
                        else Status("已放弃按新价下单", false);
                        return;
                    }
                case "CONSIGNMENT_FIRST_PARTY_AVAILABLE":
                    _reqKey = "";
                    Status("平台已恢复接单，已切回平台下单模式", false);
                    LoadAccount();
                    return;
                case "INSUFFICIENT_POINTS":
                    _reqKey = "";
                    Status("积分不足：平台单需要 " + _basePrice.ToString("0") + " 分", true);
                    OfferTopUp("可用积分不足",
                        "平台下单需要 " + _basePrice.ToString("0") + " 分。\n可以去官网充值，或从其他区 0 手续费转入。");
                    return;
                case "CONSIGNMENT_PAID_ONLY":
                    _reqKey = "";
                    Status("代售单仅支持付费积分（活动赠金不可用）", true);
                    OfferTopUp("付费积分不足",
                        "代售单只能使用充值/寄售付费积分。\n当前付费积分 " + _paidAvailable.ToString("0") +
                        (_consLowest > 0 ? "，当前每单 " + _consLowest.ToString("0") + " 积分。" : "。") +
                        "\n可以去官网充值，或从其他区 0 手续费转入。");
                    return;
                case "BOSS_CAPACITY_EXHAUSTED":
                case "CONSIGNMENT_FULFILLMENT_UNAVAILABLE":
                case "CONSIGNMENT_UNAVAILABLE":
                case "CONSIGNMENT_CLOSED":
                case "CONSIGNMENT_SUBSCRIPTION_ENABLED":
                case "LAUNCHER_CONCURRENCY_EXCEEDED":
                    _reqKey = "";
                    Status(be.Message, true);
                    RefreshMe();
                    return;
                case "DUPLICATE_ROOM_ORDER":
                    _reqKey = "";
                    Status("该频道房间已有进行中的订单，请勿重复下单", true);
                    LoadAccount();
                    return;
                case "IDEMPOTENCY_CONFLICT":
                    _reqKey = "";
                    _reqId = "";
                    Status(be.Message, true);
                    return;
            }

            _reqKey = "";
            Status("下单失败：" + be.Message, true);
        }

        void OfferTopUp(string title, string message)
        {
            BossTopUpDialog.Ask(this, title, message, _rechargeUrl, _transferUrl);
        }

        void PollTick()
        {
            if (_activeOrders.Count == 0) { _poll.Stop(); return; }
            var orders = new List<Dictionary<string, object>>(_activeOrders);
            string zone = _api.Zone;
            RunBg(delegate
            {
                bool needMe = false;
                foreach (var o in orders)
                {
                    long id = (long)BossClient.Num(o, "order_id", 0);
                    if (id <= 0) continue;
                    try
                    {
                        var fresh = _api.GetOrder(id);
                        bool terminal = BossClient.Bool(fresh, "is_terminal");
                        if (terminal) needMe = true;   // 必须在后台判定：Ui 是异步投递，写在里面会赶不上后面的判断
                        Ui(delegate
                        {
                            if (zone != _api.Zone) return;
                            if (terminal)
                            {
                                RemoveOrder(id);
                                string st = BossClient.Str(fresh, "status");
                                string msg = BossClient.Str(fresh, "failure_message");
                                Status(st == "succeeded" ? "开 Boss 成功" :
                                       (!string.IsNullOrEmpty(msg) ? msg : "订单结束：" + StatusText(st)),
                                       st != "succeeded");
                            }
                            else
                            {
                                ReplaceOrder(id, fresh);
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
                if (needMe) Ui(delegate { LoadAccount(); });
                Ui(delegate { if (_activeOrders.Count == 0) _poll.Stop(); });
            });
        }

        void RemoveOrder(long id)
        {
            for (int i = _activeOrders.Count - 1; i >= 0; i--)
                if ((long)BossClient.Num(_activeOrders[i], "order_id", 0) == id) _activeOrders.RemoveAt(i);
        }

        void ReplaceOrder(long id, Dictionary<string, object> fresh)
        {
            for (int i = 0; i < _activeOrders.Count; i++)
                if ((long)BossClient.Num(_activeOrders[i], "order_id", 0) == id) { _activeOrders[i] = fresh; return; }
            _activeOrders.Add(fresh);
        }

        void CancelOrder(long id)
        {
            if (id <= 0) return;
            if (!ConfirmDialog.Ask(this, "取消订单", "确定取消这单吗？预占积分会立即释放。")) return;
            long orderId = id;
            Status("正在取消…", false);
            RunBg(delegate
            {
                try
                {
                    var o = _api.CancelOrder(orderId);
                    Ui(delegate
                    {
                        bool changed = BossClient.Bool(o, "changed");
                        Status(changed ? "订单已取消，积分已释放" : "订单已不可取消，正在刷新状态…", false);
                        if (!BossClient.Bool(o, "is_terminal")) LoadAccount();
                    });
                }
                catch (BossApiException be)
                {
                    Ui(delegate
                    {
                        if (be.Code == "ORDER_NOT_CANCELLABLE")
                        {
                            Status("Boss 号已拿到房主，不能再取消", true);
                            LoadAccount();
                        }
                        else { Status("取消失败：" + be.Message, true); HandleAuthError(be); }
                    });
                }
            });
        }

        // ---------------- 订单卡片 ----------------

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
            long id = (long)BossClient.Num(o, "order_id", 0);
            string status = BossClient.Str(o, "status") ?? "";
            bool canCancel = BossClient.Bool(o, "can_cancel");
            string stage = BossClient.Str(o, "stage_text");
            if (string.IsNullOrEmpty(stage)) stage = StatusText(status);
            string dungeon = BossClient.Str(o, "dungeon_name");
            string failure = BossClient.Str(o, "failure_message") ?? "";   // 进行中订单没有该字段，Str 返回 null

            var card = new Panel
            {
                BackColor = Theme.Card,
                // 先按宿主宽度建卡，右上角状态/右下角取消按钮才能右对齐（布局时还会再设一次）
                Width = Math.Max(Dpi.S(80), _ordersHost.ClientSize.Width - Dpi.S(8)),
                Height = Dpi.S(90),
            };
            card.Paint += delegate (object s2, PaintEventArgs e2)
            {
                var r = new RectangleF(0.5f, 0.5f, card.Width - 1, card.Height - 1);
                Theme.DrawRounded(e2.Graphics, r, 6, Theme.Border, 1f);
            };

            var title = new Label
            {
                Text = "订单 #" + id,
                ForeColor = Theme.TextMain,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                AutoSize = false,
                Location = new Point(Dpi.S(8), Dpi.S(5)),
                Size = new Size(Dpi.S(90), Dpi.S(16)),
            };
            card.Controls.Add(title);

            var st = new Label
            {
                Text = StatusText(status),
                ForeColor = StatusColor(status),
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(card.Width - Dpi.S(76), Dpi.S(5)),
                Size = new Size(Dpi.S(68), Dpi.S(16)),
            };
            card.Controls.Add(st);

            string detail = BossClient.Num(o, "channel", 0).ToString("0") + "区-" +
                            BossClient.Num(o, "room_no", 0).ToString("0") + "房";
            string src = BossClient.Str(o, "fulfillment_source") ?? "platform";
            double cprice = BossClient.Num(o, "consignment_price", 0);
            detail += src == "consignment"
                ? (cprice > 0 ? " · 代售 " + cprice.ToString("0") + "分" : " · 代售")
                : " · 平台";
            if (!string.IsNullOrEmpty(dungeon)) detail += " · " + dungeon;
            var d = new Label
            {
                Text = detail,
                ForeColor = Theme.TextDim,
                Font = new Font("Segoe UI", 7.5F),
                AutoSize = false,
                Location = new Point(Dpi.S(8), Dpi.S(23)),
                Size = new Size(card.Width - Dpi.S(16), Dpi.S(15)),
            };
            card.Controls.Add(d);

            // can_cancel 阶段（Boss 号已进房、等玩家移交房主）用琥珀色加粗提醒
            bool handover = failure.Length == 0 && canCancel;
            var stg = new Label
            {
                Text = failure.Length > 0 ? failure : stage,
                ForeColor = failure.Length > 0 ? Theme.Err
                          : handover ? Color.FromArgb(240, 190, 100) : Theme.TextMain,
                Font = new Font("Segoe UI", 7.5F, handover ? FontStyle.Bold : FontStyle.Regular),
                AutoSize = false,
                Location = new Point(Dpi.S(8), Dpi.S(40)),
                Size = new Size(card.Width - Dpi.S(16), Dpi.S(26)),
            };
            card.Controls.Add(stg);

            var cancel = new Button
            {
                Text = "取消订单",
                Size = new Size(Dpi.S(64), Dpi.S(21)),
                Location = new Point(card.Width - Dpi.S(72), Dpi.S(62)),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Card,
                ForeColor = canCancel ? Theme.Err : Theme.TextDim,
                Enabled = canCancel,
                Font = new Font("Segoe UI", 8F),
                Cursor = Cursors.Hand,
                Tag = id,
            };
            cancel.FlatAppearance.BorderSize = 0;
            cancel.Click += delegate { CancelOrder((long)cancel.Tag); };
            card.Controls.Add(cancel);

            // 卡片宽度由布局统一设置，这里跟随重排右侧对齐的控件
            card.SizeChanged += delegate
            {
                st.Left = Math.Max(Dpi.S(80), card.Width - Dpi.S(76));
                cancel.Left = Math.Max(Dpi.S(90), card.Width - Dpi.S(72));
                d.Width = Math.Max(Dpi.S(40), card.Width - Dpi.S(16));
                stg.Width = Math.Max(Dpi.S(40), card.Width - Dpi.S(16));
            };

            return card;
        }

        void LayoutOrderCards()
        {
            int w = Math.Max(Dpi.S(80), _ordersHost.ClientSize.Width - Dpi.S(8));
            int y = 0;
            foreach (Control c in _ordersHost.Controls)
            {
                c.SetBounds(Dpi.S(2), y, w, Dpi.S(90));
                y += Dpi.S(96);
            }
        }

        // ---------------- 文案 ----------------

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

        // ---------------- 线程 / 控件工具 ----------------

        void RunBg(Action work)
        {
            RunBg(work, null);
        }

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

        static void MakeBtn(Button b, string text, EventHandler click)
        {
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Theme.Card;
            b.ForeColor = Theme.TextMain;
            b.Font = new Font("Segoe UI", 8.5F);
            b.Cursor = Cursors.Hand;
            b.FlatAppearance.BorderSize = 0;
            b.Click += click;
        }

        static void StyleBox(TextBox tb, Control parent, int x, int y, int w)
        {
            tb.Location = new Point(x, y);
            tb.Size = new Size(w, 26);
            tb.Font = new Font("Segoe UI", 9F);
            tb.BorderStyle = BorderStyle.FixedSingle;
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
                Font = new Font("Segoe UI", 8.5F),
                AutoSize = true,
                Location = new Point(x, y),
            };
            parent.Controls.Add(l);
        }
    }
}
