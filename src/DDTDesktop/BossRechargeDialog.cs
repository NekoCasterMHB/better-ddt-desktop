// 积分充值（仅支付宝，postpay 流程，对齐站点 /redeem 与安卓端实现）
//   GET /recharge/products → 云猫通道/报价 → 云猫下单 → 本地登记 unpaid → 打开默认浏览器付款
//   → 轮询云猫付款状态 → /recharge/paid 确认 → 轮询 /recharge/intents 到账
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class BossRechargeDialog : Form
    {
        readonly BossClient _api;
        readonly Action _onCredited;

        readonly Label _desc = new Label(), _price = new Label(), _status = new Label(), _tip = new Label();
        readonly FlowLayoutPanel _products = new FlowLayoutPanel();
        readonly Button _pay = new Button();
        readonly System.Windows.Forms.Timer _poll = new System.Windows.Forms.Timer { Interval = 3000 };

        Dictionary<string, object> _catalog, _selected;
        string _shopToken = "", _contact = "", _permit = "";
        string _tradeNo = "", _payUrl = "", _intentId = "", _productId = "";
        int _channelId;
        long _totalCents;
        bool _busy, _created, _paidNotified, _dismissed;
        long _pollStarted;

        public BossRechargeDialog(BossClient api, Action onCredited)
        {
            _api = api;
            _onCredited = onCredited;

            Text = "积分充值";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(560, 380);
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

            _desc.Text = "仅支持支付宝。付款后系统自动核验并到账，只充值到当前登录账号。";
            _desc.ForeColor = Theme.TextDim;
            _desc.Font = Theme.UiFont("Segoe UI", 9F);
            _desc.SetBounds(20, 50, ClientSize.Width - 40, 20);
            Controls.Add(_desc);

            _products.SetBounds(16, 80, ClientSize.Width - 32, 64);
            _products.BackColor = Theme.Panel;
            _products.WrapContents = true;      // 金额多行展示
            _products.AutoScroll = false;       // 不用滚动条
            Controls.Add(_products);

            _price.Text = "应付金额：—";
            _price.ForeColor = Theme.TextMain;
            _price.Font = Theme.UiFont("Segoe UI", 10F, FontStyle.Bold);
            _price.SetBounds(20, 164, 300, 22);
            Controls.Add(_price);

            _status.Text = "正在读取充值商品…";
            _status.ForeColor = Theme.TextDim;
            _status.Font = Theme.UiFont("Segoe UI", 8.5F);
            _status.SetBounds(20, 192, ClientSize.Width - 40, 18);
            Controls.Add(_status);

            _pay.Text = "去支付宝付款";
            _pay.SetBounds(20, 220, 200, 44);
            _pay.FlatStyle = FlatStyle.Flat;
            _pay.BackColor = Color.FromArgb(190, 62, 62);
            _pay.ForeColor = Color.White;
            _pay.Font = Theme.UiFont("Segoe UI", 10F, FontStyle.Bold);
            _pay.Cursor = Cursors.Hand;
            _pay.FlatAppearance.BorderSize = 0;
            _pay.Enabled = false;
            _pay.Click += delegate { Pay(); };
            Controls.Add(_pay);

            _tip.Text = "付款完成后会自动到账；也可以关掉本窗口稍后看余额。";
            _tip.ForeColor = Theme.TextDim;
            _tip.Font = Theme.UiFont("Segoe UI", 8.5F);
            _tip.SetBounds(20, 276, ClientSize.Width - 40, 18);
            Controls.Add(_tip);

            _poll.Tick += delegate { PollOnce(); };
            LoadCatalog();
        }

        // ---------------- 加载 ----------------

        void LoadCatalog()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var catalog = _api.GetRechargeCatalog();
                    Ui(delegate
                    {
                        _catalog = catalog;
                        _shopToken = BossClient.StrOf(catalog, "shop_token") ?? "";
                        _contact = BossClient.StrOf(catalog, "user_contact") ?? "";
                        _permit = BossClient.StrOf(catalog, "postpay_permit") ?? "";
                        if (BossClient.NumOf(catalog, "enabled", 0) <= 0 ||
                            BossClient.NumOf(catalog, "postpay_checkout_enabled", 0) <= 0)
                        {
                            Status("充值入口暂未开放", true);
                            return;
                        }
                        if (_permit.Length == 0)
                        {
                            Status("充值服务暂不可用，请稍后再试", true);
                            return;
                        }
                        LoadChannels();
                    });
                }
                catch (Exception ex)
                {
                    Ui(delegate { Status("读取充值商品失败：" + ex.Message, true); });
                }
            });
        }

        void LoadChannels()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var channels = _api.GetShopChannels(_shopToken);
                    Ui(delegate
                    {
                        _channelId = 0;
                        foreach (var c in channels)
                        {
                            string name = (BossClient.StrOf(c, "name") ?? "") + (BossClient.StrOf(c, "show_name") ?? "");
                            if (name.Contains("支付宝") &&
                                BossClient.NumOf(c, "status", 0) == 1 &&
                                BossClient.NumOf(c, "custom_status", 0) == 1)
                            {
                                _channelId = (int)BossClient.NumOf(c, "id", 0);
                                break;
                            }
                        }
                        RenderProducts();
                        if (_channelId <= 0)
                        {
                            Status("暂无支付宝支付通道，请稍后再试", true);
                            _pay.Enabled = false;
                        }
                        else Status("选择面额后点击下方按钮付款", false);
                    });
                }
                catch (Exception ex)
                {
                    Ui(delegate
                    {
                        RenderProducts();
                        Status("读取支付通道失败：" + ex.Message, true);
                    });
                }
            });
        }

        void RenderProducts()
        {
            _products.Controls.Clear();
            var arr = BossClient.RawOf(_catalog, "products") as object[];
            if (arr == null) return;

            Dictionary<string, object> pick = null;
            foreach (var o in arr)
            {
                var p = o as Dictionary<string, object>;
                if (p == null) continue;
                long cents = (long)BossClient.NumOf(p, "unit_price_cents", 0);
                long face = (long)BossClient.NumOf(p, "face_value", 0);
                var b = new Button
                {
                    Text = "¥" + Money(cents) + "\n" + face + " 积分",
                    Size = new Size(104, 56),
                    Margin = new Padding(0, 0, 8, 8),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Theme.Card,
                    ForeColor = Theme.TextMain,
                    Font = Theme.UiFont("Segoe UI", 9F),
                    Cursor = Cursors.Hand,
                    Tag = p,
                };
                b.FlatAppearance.BorderSize = 0;
                b.Click += delegate { Select(p); };
                _products.Controls.Add(b);
                if (cents == 100) pick = p;
            }
            if (pick == null && arr.Length > 0) pick = arr[0] as Dictionary<string, object>;
            if (pick != null) Select(pick);
            LayoutContent();
        }

        /// <summary>按商品行数自适应高度（多行不滚动）</summary>
        void LayoutContent()
        {
            int width = Math.Max(Dpi.S(200), ClientSize.Width - Dpi.S(32));
            int perRow = Math.Max(1, (width + Dpi.S(8)) / Dpi.S(112));
            int rows = Math.Max(1, (_products.Controls.Count + perRow - 1) / perRow);
            int h = rows * Dpi.S(64);
            _products.SetBounds(Dpi.S(16), Dpi.S(80), width, h);

            int y = Dpi.S(80) + h + Dpi.S(6);
            _price.Top = y; y += Dpi.S(28);
            _status.Top = y; y += Dpi.S(26);
            _pay.Top = y; y += Dpi.S(52);
            _tip.Top = y;
            int bottom = y + Dpi.S(36);
            if (ClientSize.Height != bottom)
                ClientSize = new Size(ClientSize.Width, bottom);
        }

        void Select(Dictionary<string, object> p)
        {
            _selected = p;
            _productId = BossClient.StrOf(p, "id") ?? "";
            foreach (Control c in _products.Controls)
            {
                var b = c as Button;
                if (b == null) continue;
                bool on = b.Tag == p;
                b.BackColor = on ? Theme.Accent : Theme.Card;
                b.ForeColor = on ? Color.White : Theme.TextMain;
            }
            _totalCents = (long)BossClient.NumOf(p, "unit_price_cents", 0);
            _price.Text = "应付金额：¥" + Money(_totalCents);
            _pay.Enabled = _channelId > 0 && _totalCents > 0 && !_created;
            if (_channelId > 0) Quote();
        }

        void Quote()
        {
            if (_selected == null || _channelId <= 0) return;
            string goodsKey = BossClient.StrOf(_selected, "goods_key") ?? "";
            string id = _productId;
            if (goodsKey.Length == 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var v = _api.GetShopPrice(_shopToken, goodsKey, _channelId);
                    long total = Cents(BossClient.RawOf(v, "total_amount"));
                    Ui(delegate
                    {
                        if (_selected == null || _productId != id || total <= 0) return;
                        _totalCents = total;
                        _price.Text = "应付金额：¥" + Money(total);
                        if (!_created) _pay.Enabled = true;
                    });
                }
                catch (Exception ex)
                {
                    Ui(delegate { Status("报价失败：" + ex.Message, true); });
                }
            });
        }

        // ---------------- 下单 / 打开浏览器 ----------------

        void Pay()
        {
            if (_busy || _selected == null || _channelId <= 0 || _totalCents <= 0) return;
            _busy = true;
            _pay.Enabled = false;
            Status("正在创建支付订单…", false);

            string goodsKey = BossClient.StrOf(_selected, "goods_key") ?? "";
            string pid = _productId;
            long cents = _totalCents;
            string queryPassword = Guid.NewGuid().ToString("N");

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var order = _api.CreateShopOrder(_shopToken, goodsKey, _contact, queryPassword, _channelId);
                    string tradeNo = BossClient.StrOf(order, "trade_no") ?? "";
                    string payUrl = BossClient.StrOf(order, "payurl") ?? "";
                    if (tradeNo.Length == 0 || !payUrl.StartsWith("https://catfk.com/"))
                    {
                        Ui(delegate
                        {
                            _busy = false;
                            _pay.Enabled = true;
                            Status("下单结果无法确认，请稍后重试", true);
                        });
                        return;
                    }

                    Ui(delegate
                    {
                        _tradeNo = tradeNo;
                        _payUrl = payUrl;
                        _created = true;
                        _pay.Text = "重新打开付款页";
                        _busy = false;
                        _pay.Enabled = true;
                        Status("已创建订单，正在打开支付宝收银台…", false);
                    });

                    // 本地登记未付款订单（拿到 intent id）
                    try
                    {
                        var intent = _api.NotifyRechargePaid(tradeNo, pid, _channelId, cents, _permit, true);
                        string iid = BossClient.StrOf(intent, "id") ?? "";
                        Ui(delegate { _intentId = iid; });
                    }
                    catch { }

                    OpenPayPage(payUrl);
                    Ui(delegate
                    {
                        Status("已打开浏览器付款，完成后会自动到账", false);
                        StartPolling();
                    });
                }
                catch (Exception ex)
                {
                    Ui(delegate
                    {
                        _busy = false;
                        _pay.Enabled = true;
                        Status("下单失败：" + ex.Message, true);
                    });
                }
            });
        }

        void OpenPayPage(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch
            {
                Ui(delegate { Status("无法打开浏览器，请手动打开：" + url, true); });
            }
        }

        // ---------------- 轮询 ----------------

        void StartPolling()
        {
            _pollStarted = Environment.TickCount;
            _poll.Start();
        }

        void PollOnce()
        {
            if (_dismissed) { _poll.Stop(); return; }
            if (Environment.TickCount - _pollStarted > 12 * 60 * 1000)
            {
                _poll.Stop();
                Status("等待超时，可稍后到充值记录查看", false);
                return;
            }

            if (!_paidNotified)
            {
                if (_tradeNo.Length == 0) return;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        string state = _api.GetShopPayState(_tradeNo);
                        Ui(delegate
                        {
                            if (state == "paid") ConfirmPaid();
                            else if (state == "pending") Status("等待付款…（付款后自动到账）", false);
                        });
                    }
                    catch { }
                });
                return;
            }

            if (_intentId.Length == 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var v = _api.GetRechargeIntent(_intentId);
                    Ui(delegate { RenderIntent(v); });
                }
                catch { }
            });
        }

        void ConfirmPaid()
        {
            if (_paidNotified) return;
            string pid = _productId;
            long cents = _totalCents;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var intent = _api.NotifyRechargePaid(_tradeNo, pid, _channelId, cents, _permit, false);
                    string iid = BossClient.StrOf(intent, "id") ?? "";
                    Ui(delegate
                    {
                        _paidNotified = true;
                        if (iid.Length > 0) _intentId = iid;
                        Status("已付款，正在充值…", false);
                    });
                }
                catch (Exception ex)
                {
                    Ui(delegate { Status("付款已确认，正在重试到账确认…（" + ex.Message + "）", false); });
                }
            });
        }

        void RenderIntent(Dictionary<string, object> v)
        {
            if (v == null) return;
            string state = BossClient.StrOf(v, "state") ?? "";
            long granted = (long)BossClient.NumOf(v, "granted_points", 0);
            long expected = (long)BossClient.NumOf(v, "expected_points", 0);
            if (state == "succeeded")
            {
                _poll.Stop();
                _pay.Text = "已到账";
                _pay.Enabled = false;
                Status("充值成功，已到账 " + (granted > 0 ? granted : expected) + " 积分", false);
                if (_onCredited != null) _onCredited();
                return;
            }
            if (state == "closed")
            {
                _poll.Stop();
                Status("支付订单已关闭，请重新下单", true);
                _pay.Enabled = true;
                return;
            }
            if (state == "review" || state == "partial") Status("付款已确认，正在人工核实，请勿重复付款", false);
            else if (state == "processing") Status("已付款，正在充值…", false);
            else Status("已付款，系统核验中（" + state + "）", false);
        }

        // ---------------- 工具 ----------------

        static string Money(long cents)
        {
            return (cents / 100.0).ToString("0.00");
        }

        static long Cents(object raw)
        {
            string s = raw == null ? "" : Convert.ToString(raw).Trim();
            if (s.Length == 0) return 0;
            double d;
            if (double.TryParse(s, out d)) return (long)Math.Round(d * 100);
            return 0;
        }

        void Status(string text, bool error)
        {
            _status.ForeColor = error ? Theme.Err : Theme.TextDim;
            _status.Text = text;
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

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _dismissed = true;
            try { _poll.Stop(); } catch { }
            base.OnFormClosing(e);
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
                g.DrawString("积分充值", Theme.UiFont("Segoe UI", 11.5F, FontStyle.Bold), b, 22, 14);
            using (var b = new SolidBrush(Color.FromArgb(190, 62, 62)))
                g.FillRectangle(b, 0, 0, 4, Height);
            using (var pen = new Pen(Theme.Border, 1))
            {
                g.DrawLine(pen, 0, 44, Width, 44);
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
    }
}
