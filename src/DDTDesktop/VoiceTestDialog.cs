// 语音测试模态框：按住设置里的快捷键录音，松开识别并显示结果
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class VoiceTestDialog : Form
    {
        readonly VoiceEngine _engine = new VoiceEngine();
        readonly Label _hint = new Label(), _status = new Label();
        readonly TextBox _result = new TextBox();
        readonly int _vk;

        // 全局按键钩子（按住说话）
        const int WH_KEYBOARD_LL = 13;
        const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT { public int vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }
        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr mod, uint tid);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)] static extern IntPtr GetModuleHandle(string name);

        static VoiceTestDialog _active;
        IntPtr _hook;
        HookProc _proc;

        public VoiceTestDialog()
        {
            int vk;
            if (!RecKeys.TryParse(Settings.Current.VoiceKey, out vk)) vk = 0x76;   // F7
            _vk = vk;

            Text = "语音测试";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(460, 320);
            BackColor = Theme.Panel;
            ShowInTaskbar = false;
            KeyPreview = true;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            var close = new Button
            {
                Text = "\uE8BB",
                Location = new Point(ClientSize.Width - 44, 8),
                Size = new Size(32, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Panel,
                ForeColor = Theme.TextDim,
                Font = new Font("Segoe MDL2 Assets", 10F),
                Cursor = Cursors.Hand,
            };
            close.FlatAppearance.BorderSize = 0;
            close.Click += delegate { Close(); };
            Controls.Add(close);

            _hint.Text = "按住「" + Settings.Current.VoiceKey + "」说话，松开后自动识别";
            _hint.ForeColor = Theme.TextDim;
            _hint.Font = new Font("Segoe UI", 9.5F);
            _hint.SetBounds(24, 54, ClientSize.Width - 48, 20);
            Controls.Add(_hint);

            _status.Text = "等待录音…";
            _status.ForeColor = Theme.TextDim;
            _status.Font = new Font("Segoe UI", 9F);
            _status.SetBounds(24, 84, ClientSize.Width - 48, 20);
            Controls.Add(_status);

            _result.Multiline = true;
            _result.ReadOnly = true;
            _result.ScrollBars = ScrollBars.None;
            _result.Location = new Point(24, 112);
            _result.Size = new Size(ClientSize.Width - 48, 150);
            _result.Font = new Font("Microsoft YaHei UI", 10F);
            _result.BorderStyle = BorderStyle.FixedSingle;
            _result.BackColor = Theme.Card;
            _result.ForeColor = Theme.TextMain;
            Controls.Add(_result);

            Shown += delegate { StartHook(); };
            FormClosed += delegate { StopHook(); };
        }

        void StartHook()
        {
            _active = this;
            _proc = Proc;
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        }

        void StopHook()
        {
            _active = null;
            try { _engine.StopAndRecognize(null); } catch { }
            try { if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook); } catch { }
            _hook = IntPtr.Zero;
        }

        static IntPtr Proc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            var d = _active;
            if (nCode >= 0 && d != null)
            {
                try
                {
                    var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    int vk = k.vkCode & 0xFF;
                    int msg = (int)wParam;
                    if (vk == d._vk && Form.ActiveForm == d)
                    {
                        if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN) { d.Begin(); return (IntPtr)1; }
                        if (msg == WM_KEYUP || msg == WM_SYSKEYUP) { d.End(); return (IntPtr)1; }
                    }
                }
                catch { }
            }
            return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        void Begin()
        {
            Ui(delegate
            {
                if (_engine.IsRecording) return;
                string err;
                if (!_engine.StartRecording(out err))
                {
                    _status.Text = err ?? "无法录音";
                    _status.ForeColor = Theme.Err;
                    return;
                }
                _status.Text = "录音中…松开结束";
                _status.ForeColor = Theme.Ok;
            });
        }

        void End()
        {
            Ui(delegate
            {
                if (!_engine.IsRecording) return;
                _status.Text = "识别中…";
                _status.ForeColor = Theme.TextDim;
                _engine.StopAndRecognize(delegate (string text)
                {
                    Ui(delegate
                    {
                        _status.Text = string.IsNullOrEmpty(text) ? "没有识别到内容" : "识别完成";
                        _status.ForeColor = string.IsNullOrEmpty(text) ? Theme.TextDim : Theme.Ok;
                        _result.Text = text;
                    });
                });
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

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var b = new SolidBrush(Theme.TextMain))
                e.Graphics.DrawString("语音测试", new Font("Segoe UI", 11.5F, FontStyle.Bold), b, 22, 14);
            using (var pen = new Pen(Theme.Border, 1))
            {
                e.Graphics.DrawLine(pen, 0, 44, Width, 44);
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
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
    }
}
