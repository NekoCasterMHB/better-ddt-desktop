// 动作词条编辑框 + 通用文本输入框（深色风格，参照 ConfirmDialog）
using System;
using System.Drawing;
using System.Windows.Forms;

namespace DDTDesktop
{
    /// <summary>在游戏画面上点选一个位置；返回 false 表示取消</summary>
    public delegate bool SurfacePointPicker(IWin32Window owner, out Point point, out string button);

    public class ActionEditDialog : Form
    {
        readonly RecAction _a;
        readonly Size _surface;
        readonly SurfacePointPicker _pick;
        int _x, _y;

        TextBox _t1, _t2, _t3, _t4, _t5, _key;
        SelectBox _button, _dir;
        CheckBox _ctrl, _shift, _alt;
        Label _pos;
        Button _pickBtn;

        ActionEditDialog(RecAction a, Size surface, SurfacePointPicker pick)
        {
            _a = a;
            _surface = surface;
            _pick = pick;
            AutoScaleMode = AutoScaleMode.None;
            Text = "编辑动作";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(380, 300);
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;

            var type = new Label
            {
                Text = TypeName(a.Type),
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(22, 40),
                AutoSize = true,
            };
            Controls.Add(type);

            int y = 70;
            switch (a.Type)
            {
                case RecType.Wait:
                    _t1 = Field("等待毫秒", ref y, a.Ms.ToString());
                    break;
                case RecType.Click:
                    _x = a.X;
                    _y = a.Y;
                    _pos = new Label
                    {
                        Text = "位置：(" + _x + ", " + _y + ")",
                        ForeColor = Theme.TextMain,
                        Font = Theme.UiFont("Segoe UI", 10F),
                        Location = new Point(22, y),
                        AutoSize = true,
                    };
                    Controls.Add(_pos);
                    y += 28;

                    _pickBtn = new Button
                    {
                        Text = "点选游戏画面",
                        Location = new Point(22, y),
                        Size = new Size(ClientSize.Width - 44, 34),
                        FlatStyle = FlatStyle.Flat,
                        BackColor = Theme.Accent,
                        ForeColor = Color.White,
                        Font = Theme.UiFont("Segoe UI", 10F, FontStyle.Bold),
                        Cursor = Cursors.Hand,
                    };
                    _pickBtn.FlatAppearance.BorderSize = 0;
                    _pickBtn.Click += delegate { PickPoint(); };
                    Controls.Add(_pickBtn);
                    y += 42;

                    _button = ButtonPick("鼠标键", ref y, a.Button);
                    break;
                case RecType.Wheel:
                    _t1 = Field("X", ref y, a.X.ToString());
                    _t2 = Field("Y", ref y, a.Y.ToString());
                    _t3 = Field("滚轮增量（±120）", ref y, a.Delta.ToString());
                    break;
                case RecType.Drag:
                    _t1 = Field("起点 X", ref y, a.X.ToString());
                    _t2 = Field("起点 Y", ref y, a.Y.ToString());
                    _t3 = Field("终点 X", ref y, a.X2.ToString());
                    _t4 = Field("终点 Y", ref y, a.Y2.ToString());
                    _t5 = Field("时长（毫秒）", ref y, a.Ms.ToString());
                    break;
                default:
                    _key = Field("键名（A / Space / Left / Enter…）", ref y, RecKeys.NameOf(a.Vk));
                    _dir = ButtonPick("动作", ref y, a.Type == RecType.KeyUp ? "up" : "down");
                    _ctrl = Check("Ctrl", 22, y, (a.Mods & 1) != 0);
                    _shift = Check("Shift", 92, y, (a.Mods & 2) != 0);
                    _alt = Check("Alt", 172, y, (a.Mods & 4) != 0);
                    break;
            }

            var ok = new Button
            {
                Text = "保存",
                Size = new Size(110, 38),
                Location = new Point(ClientSize.Width - 132, ClientSize.Height - 56),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Accent,
                ForeColor = Color.White,
                Font = Theme.UiFont("Segoe UI", 10F, FontStyle.Bold),
                Cursor = Cursors.Hand,
            };
            ok.FlatAppearance.BorderSize = 0;
            ok.Click += delegate { if (Apply()) { DialogResult = DialogResult.OK; Close(); } };

            var cancel = new Button
            {
                Text = "取消",
                Size = new Size(110, 38),
                Location = new Point(ClientSize.Width - 254, ClientSize.Height - 56),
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

        static string TypeName(RecType t)
        {
            switch (t)
            {
                case RecType.Wait: return "等待";
                case RecType.Click: return "鼠标点击";
                case RecType.Wheel: return "滚轮";
                case RecType.Drag: return "拖拽";
                case RecType.KeyDown: return "按键";
                case RecType.KeyUp: return "按键";
            }
            return t.ToString();
        }

        TextBox Field(string label, ref int y, string value)
        {
            var l = new Label
            {
                Text = label,
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(22, y),
                AutoSize = true,
            };
            Controls.Add(l);
            var tb = new DarkTextBox
            {
                Text = value,
                Location = new Point(22, y + 20),
                Size = new Size(ClientSize.Width - 44, 26),
                Font = Theme.UiFont("Segoe UI", 10F),
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
            };
            Controls.Add(tb);
            y += 56;
            return tb;
        }

        SelectBox ButtonPick(string label, ref int y, string value)
        {
            var l = new Label
            {
                Text = label,
                ForeColor = Theme.TextDim,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(22, y),
                AutoSize = true,
            };
            Controls.Add(l);
            var sb = new SelectBox
            {
                Location = new Point(22, y + 20),
                Size = new Size(ClientSize.Width - 44, 26),
                Font = Theme.UiFont("Segoe UI", 9F),
            };
            if (value == "up" || value == "down")
            {
                sb.Items = new[] { "按下", "抬起" };
                sb.SetSelected(value == "up" ? 1 : 0);
            }
            else
            {
                sb.Items = new[] { "左键", "右键", "中键" };
                sb.SetSelected(value == "right" ? 1 : value == "middle" ? 2 : 0);
            }
            Controls.Add(sb);
            y += 56;
            return sb;
        }

        CheckBox Check(string text, int x, int y, bool value)
        {
            var c = new DarkCheckBox
            {
                Text = text,
                ForeColor = Theme.TextMain,
                Font = Theme.UiFont("Segoe UI", 9F),
                Location = new Point(x, y),
                AutoSize = true,
                Checked = value,
            };
            Controls.Add(c);
            return c;
        }

        void PickPoint()
        {
            if (_pick == null)
            {
                MessageBox.Show(this, "请先打开游戏标签，再点选位置", "编辑动作");
                return;
            }
            Point p = Point.Empty;
            string b = null;
            bool ok = false;
            // 取点期间把本对话框移到屏幕外：既不遮挡游戏，又保持窗口仍可见/活动，
            // 避免 Hide() 后 Windows 把前台切到别的应用窗口。
            Rectangle oldBounds = Bounds;
            bool moved = false;
            try
            {
                Location = new Point(-32000, -32000);
                moved = true;
                ok = _pick(this, out p, out b);
            }
            finally
            {
                if (moved)
                {
                    try { Bounds = oldBounds; Activate(); } catch { }
                }
            }
            if (!ok) return;
            _x = p.X;
            _y = p.Y;
            if (_pos != null) _pos.Text = "位置：(" + _x + ", " + _y + ")";
            if (_button != null && !string.IsNullOrEmpty(b))
                _button.SetSelected(b == "right" ? 1 : b == "middle" ? 2 : 0);
        }

        bool Apply()
        {
            try
            {
                switch (_a.Type)
                {
                    case RecType.Wait:
                        _a.Ms = ClampInt(_t1.Text, 0, 600000);
                        break;
                    case RecType.Click:
                        _a.X = Math.Max(0, Math.Min(_surface.Width - 1, _x));
                        _a.Y = Math.Max(0, Math.Min(_surface.Height - 1, _y));
                        _a.Button = _button.SelectedIndex == 1 ? "right" : _button.SelectedIndex == 2 ? "middle" : "left";
                        break;
                    case RecType.Wheel:
                        _a.X = ClampInt(_t1.Text, 0, _surface.Width - 1);
                        _a.Y = ClampInt(_t2.Text, 0, _surface.Height - 1);
                        _a.Delta = ClampInt(_t3.Text, -12000, 12000);
                        break;
                    case RecType.Drag:
                        _a.X = ClampInt(_t1.Text, 0, _surface.Width - 1);
                        _a.Y = ClampInt(_t2.Text, 0, _surface.Height - 1);
                        _a.X2 = ClampInt(_t3.Text, 0, _surface.Width - 1);
                        _a.Y2 = ClampInt(_t4.Text, 0, _surface.Height - 1);
                        _a.Ms = ClampInt(_t5.Text, 0, 600000);
                        break;
                    default:
                    {
                        int vk;
                        if (!RecKeys.TryParse(_key.Text, out vk))
                        {
                            MessageBox.Show("无法识别的键名：" + _key.Text + "\n示例：A、Space、Left、Enter、F1", "编辑动作");
                            return false;
                        }
                        _a.Vk = vk;
                        bool up = _dir.SelectedIndex == 1;
                        _a.Type = up ? RecType.KeyUp : RecType.KeyDown;
                        _a.Mods = (_ctrl.Checked ? 1 : 0) | (_shift.Checked ? 2 : 0) | (_alt.Checked ? 4 : 0);
                        break;
                    }
                }
                return true;
            }
            catch { return false; }
        }

        static int ClampInt(string s, int min, int max)
        {
            int n;
            if (!int.TryParse((s ?? "").Trim(), out n)) n = min;
            return Math.Max(min, Math.Min(max, n));
        }

        /// <summary>弹出编辑框；返回 true 表示已修改</summary>
        public static bool Show(IWin32Window owner, RecAction a, Size surface, SurfacePointPicker pick)
        {
            using (var dlg = new ActionEditDialog(a, surface, pick))
                return dlg.ShowDialog(owner) == DialogResult.OK;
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
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (var pen = new Pen(Theme.Border, 1))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            using (var b = new SolidBrush(Theme.TextMain))
                g.DrawString("编辑动作", Theme.GetFont("Segoe UI", 11F, FontStyle.Bold), b, Dpi.S(20), Dpi.S(12));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84)   // WM_NCHITTEST：只有空白区域当标题栏拖，控件保持可点击
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1) m.Result = (IntPtr)2;
                return;
            }
            base.WndProc(ref m);
        }
    }

    /// <summary>简单的单行文本输入框（重命名脚本用）</summary>
    public class TextPromptDialog : Form
    {
        readonly TextBox _tb;

        TextPromptDialog(string title, string value)
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = title;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(360, 150);
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            DoubleBuffered = true;

            _tb = new DarkTextBox
            {
                Text = value ?? "",
                Location = new Point(20, 46),
                Size = new Size(ClientSize.Width - 40, 26),
                Font = Theme.UiFont("Segoe UI", 10F),
                BackColor = Theme.Card,
                ForeColor = Theme.TextMain,
            };
            _tb.SelectAll();
            Controls.Add(_tb);

            var ok = new Button
            {
                Text = "确定",
                Size = new Size(100, 34),
                Location = new Point(ClientSize.Width - 120, ClientSize.Height - 50),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Accent,
                ForeColor = Color.White,
                Font = Theme.UiFont("Segoe UI", 10F),
                Cursor = Cursors.Hand,
            };
            ok.FlatAppearance.BorderSize = 0;
            ok.Click += delegate { DialogResult = DialogResult.OK; Close(); };

            var cancel = new Button
            {
                Text = "取消",
                Size = new Size(100, 34),
                Location = new Point(ClientSize.Width - 232, ClientSize.Height - 50),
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
            using (var b = new SolidBrush(Theme.TextMain))
                e.Graphics.DrawString(Text, Theme.GetFont("Segoe UI", 11F, FontStyle.Bold), b, Dpi.S(20), Dpi.S(14));
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1) m.Result = (IntPtr)2;
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>返回输入的文字；取消返回 null</summary>
        public static string Show(IWin32Window owner, string title, string value)
        {
            using (var dlg = new TextPromptDialog(title, value))
                return dlg.ShowDialog(owner) == DialogResult.OK ? dlg._tb.Text.Trim() : null;
        }
    }
}
