// 力度帮打：输入目标力度 → 按游戏客户端的蓄力速度换算成"按住空格多久"
//
// 依据（DDTank 4.1 客户端源码 game/view/EnergyView.as）：
//   public static const FORCE_MAX:Number = 2000;      // 满力 = 2000 force
//   public static const SHOOT_FORCE_STEP:Number = 20; // 每帧 +20
//   calcForce(): this._force += this._dir * this._forceSpeed;   // 在 ENTER_FRAME 里
// 即 1 帧 = 1 度力度（20/2000 的 1/100），发布帧率 24 fps（SWF 头 frameRate=24）。
// 第一帧只负责"按下→beginShoot"，之后每帧 +1，所以力度 P 需要 P+1 帧。
// 变速 hook 把该进程的时钟按倍速放大，帧率同步变成 24×speed → 按住时间要除以倍速。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class PowerAssistPanel : Panel
    {
        const double Fps = 24.0;     // SWF frameRate
        const int ForceMax = 2000;   // FORCE_MAX
        const int ForceStep = 20;    // SHOOT_FORCE_STEP = 每帧 1 度力度

        public event EventHandler CloseRequested;
        public Func<GamePanel> GetActivePanel;

        readonly IconGlyphButton _closeBtn = new IconGlyphButton { Kind = Icons.Kind.Close };
        readonly Label _title = new Label();
        readonly Label _capPower = new Label();
        readonly TextBox _power = new DarkTextBox();
        readonly Label _capBias = new Label();
        readonly TextBox _bias = new DarkTextBox();
        readonly Label _time = new Label();
        readonly Label _hint = new Label();
        readonly Label _status = new Label();
        readonly Button _run = new Button();

        // 等出手回合：点了执行但当前不是自己回合 → 挂在 TurnSignaled 上，信号来 1 秒后再扣
        bool _holding;

        public PowerAssistPanel()
        {
            BackColor = Theme.Panel;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            _title.Text = "力度帮打";
            _title.ForeColor = Theme.TextMain;
            _title.Font = Theme.UiFont("Segoe UI", 10F, FontStyle.Bold);
            _title.AutoSize = true;
            Controls.Add(_title);

            _closeBtn.Text = "\uE8BB";
            _closeBtn.Size = new Size(Dpi.S(30), Dpi.S(26));
            _closeBtn.ForeColor = Theme.TextDim;
            _closeBtn.BackColor = Theme.Panel;
            _closeBtn.FlatStyle = FlatStyle.Flat;
            _closeBtn.FlatAppearance.BorderSize = 0;
            _closeBtn.Cursor = Cursors.Hand;
            _closeBtn.MouseEnter += delegate { _closeBtn.ForeColor = Theme.Err; };
            _closeBtn.MouseLeave += delegate { _closeBtn.ForeColor = Theme.TextDim; };
            _closeBtn.Click += delegate { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); };
            // 关闭按钮已移到右侧选项卡 tab 上（×），面板内不再显示 _closeBtn.Visible = false;

            _capPower.Text = "目标力度（0~100）";
            _capPower.ForeColor = Theme.TextDim;
            _capPower.Font = Theme.UiFont("Segoe UI", 8.5F);
            _capPower.AutoSize = true;
            Controls.Add(_capPower);

            _power.Text = "95";
            _power.ForeColor = Theme.TextMain;
            _power.BackColor = Theme.Card;
            _power.Font = Theme.UiFont("Segoe UI", 10F);
            _power.TextAlign = HorizontalAlignment.Center;
            _power.TextChanged += delegate { UpdateTime(); };
            _power.KeyDown += delegate (object s2, KeyEventArgs e2)
            {
                if (e2.KeyCode == Keys.Enter)
                {
                    e2.SuppressKeyPress = true;   // 别让输入框“叮”一声
                    Execute();
                }
            };
            Controls.Add(_power);

            _capBias.Text = "校准";
            _capBias.ForeColor = Theme.TextDim;
            _capBias.Font = Theme.UiFont("Segoe UI", 8.5F);
            _capBias.AutoSize = true;
            Controls.Add(_capBias);

            // 蓄力是"每帧 +1 力度"，实际帧率/按键投放延迟会带来几十毫秒误差：
            // 这里给毫秒校准，实测力度偏大就调得更负（默认 −125ms ≈ 3 帧，自动保存）
            _bias.Text = Settings.Current.PowerAssistBiasMs.ToString();
            _bias.ForeColor = Theme.TextMain;
            _bias.BackColor = Theme.Card;
            _bias.Font = Theme.UiFont("Segoe UI", 9F);
            _bias.TextAlign = HorizontalAlignment.Center;
            _bias.TextChanged += delegate { UpdateTime(); };
            _bias.Leave += delegate { SaveBias(); };
            Controls.Add(_bias);

            _time.ForeColor = Theme.AccentHover;
            _time.Font = Theme.UiFont("Segoe UI", 9F, FontStyle.Bold);
            _time.AutoSize = false;
            _time.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(_time);

            _hint.ForeColor = Theme.TextDim;
            _hint.Font = Theme.UiFont("Microsoft YaHei UI", 7.5F);
            _hint.AutoSize = false;
            _hint.Text = "客户端每帧 +1 力度、24 帧/秒（EnergyView: FORCE_MAX 2000 / STEP 20）。\n"
                       + "执行后按住空格，松开即发射，需轮到本账号出手。\n"
                       + "「校准」按 1 力 ≈ 42ms（1x）微调：实测偏大就调更负，偏小就调更小，自动保存。";
            Controls.Add(_hint);

            _run.Text = "按住空格执行";
            _run.FlatStyle = FlatStyle.Flat;
            _run.FlatAppearance.BorderSize = 0;
            _run.BackColor = Theme.Accent;
            _run.ForeColor = Color.White;
            _run.Font = Theme.UiFont("Microsoft YaHei UI", 9F, FontStyle.Bold);
            _run.Cursor = Cursors.Hand;
            _run.Click += delegate { Execute(); };
            Controls.Add(_run);

            _status.ForeColor = Theme.TextDim;
            _status.Font = Theme.UiFont("Microsoft YaHei UI", 8F);
            _status.AutoSize = false;
            Controls.Add(_status);

            UpdateTime();
        }

        int ParsePower()
        {
            double v;
            if (!double.TryParse(_power.Text.Trim(), out v)) return -1;
            if (v < 0) v = 0;
            if (v > 100) v = 100;
            return (int)Math.Round(v);
        }

        /// <summary>24 帧/秒、每帧 1 力度；P 力度需 P+1 帧；变速按倍速缩短（不含校准）</summary>
        public static int HoldMs(int power, double speed)
        {
            if (speed < 1) speed = 1;
            double ms = (power + 1) * 1000.0 / (Fps * speed);
            return (int)Math.Round(ms);
        }

        int BiasMs()
        {
            int v;
            if (!int.TryParse(_bias.Text.Trim(), out v)) v = Settings.Current.PowerAssistBiasMs;
            if (v < -2000) v = -2000;
            if (v > 2000) v = 2000;
            return v;
        }

        void SaveBias()
        {
            int v = BiasMs();
            if (Settings.Current.PowerAssistBiasMs != v)
            {
                Settings.Current.PowerAssistBiasMs = v;
                Settings.Current.Save();
            }
        }

        /// <summary>
        /// 最终按住时长 = 理论时长 + 校准（校准按 1x 的毫秒给，变速时同比例缩短；
        /// 误差本质上来自多算/少算的那几帧，所以必须跟倍速一起缩放）
        /// </summary>
        public static int TotalHoldMs(int power, double speed, int biasMs)
        {
            if (speed < 1) speed = 1;
            return Math.Max(80, HoldMs(power, speed) + (int)Math.Round(biasMs / speed));
        }

        public int TotalHoldMs(int power, double speed)
        {
            return TotalHoldMs(power, speed, BiasMs());
        }

        double ActiveSpeed()
        {
            var gp = GetActivePanel == null ? null : GetActivePanel();
            return gp == null || gp.Speed < 1 ? 1.0 : gp.Speed;
        }

        void UpdateTime()
        {
            int p = ParsePower();
            if (p < 0) { _time.Text = "按住 —"; return; }
            int ms = TotalHoldMs(p, ActiveSpeed());
            _time.Text = "按住 ≈ " + (ms / 1000.0).ToString("0.00") + " 秒（" + ms + " ms，" + ActiveSpeed().ToString("0.0") + "x）";
        }

        void Execute()
        {
            if (_holding) return;

            int p = ParsePower();
            if (p < 0) { _status.Text = "力度填 0~100 的数字"; return; }
            var gp = GetActivePanel == null ? null : GetActivePanel();
            if (gp == null) { _status.Text = "当前没有活动的游戏标签"; return; }

            double speed = gp.Speed < 1 ? 1.0 : gp.Speed;
            SaveBias();
            int ms = TotalHoldMs(p, speed);
            FireHold(gp, p, ms, speed);
        }

        void ResetRunUi(string why)
        {
            _run.Enabled = true;
            _run.Text = "按住空格执行";
            _status.Text = why ?? "";
            UpdateTime();
        }

        void FireHold(GamePanel gp, int p, int ms, double speed)
        {
            _holding = true;
            _run.Enabled = false;
            _run.Text = "按住中…";
            _status.Text = "按住空格 " + (ms / 1000.0).ToString("0.00") + " 秒（力度 " + p + "）…";
            bool ok = gp.BeginHoldSpace(ms, delegate
            {
                _holding = false;
                ResetRunUi("已松开：力度 " + p + "（" + ms + " ms @ " + speed.ToString("0.0") + "x）");
            });
            if (!ok)
            {
                _holding = false;
                ResetRunUi("失败：这个标签还没进游戏页 / 找不到渲染窗口");
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int w = Math.Max(120, ClientSize.Width);
            _title.Location = new Point(Dpi.S(12), Dpi.S(11));
            _closeBtn.Location = new Point(w - Dpi.S(38), Dpi.S(7));

            int y = Dpi.S(44);
            _capPower.Location = new Point(Dpi.S(14), y);
            y += Dpi.S(20);
            _power.SetBounds(Dpi.S(14), y, w - Dpi.S(28), Dpi.S(28));
            y += Dpi.S(36);
            _time.SetBounds(Dpi.S(14), y, w - Dpi.S(28), Dpi.S(20));
            y += Dpi.S(26);
            _capBias.SetBounds(Dpi.S(14), y, Dpi.S(40), Dpi.S(22));
            _bias.SetBounds(Dpi.S(58), y - Dpi.S(2), Dpi.S(70), Dpi.S(24));
            y += Dpi.S(32);
            _hint.SetBounds(Dpi.S(14), y, w - Dpi.S(28), Dpi.S(52));
            y += Dpi.S(60);
            _run.SetBounds(Dpi.S(14), y, w - Dpi.S(28), Dpi.S(32));
            y += Dpi.S(40);
            _status.SetBounds(Dpi.S(14), y, w - Dpi.S(28), Dpi.S(34));
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) UpdateTime();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Border))
                e.Graphics.DrawLine(pen, 0, 0, Width, 0);
            // 输入框外描边，和整体设计一致
            using (var pen = new Pen(Theme.Border))
                e.Graphics.DrawRectangle(pen, _power.Left - 1, _power.Top - 1, _power.Width + 1, _power.Height + 1);
        }
    }
}
