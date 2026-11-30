// 永远"不失去激活"的浏览器控件。
// 目的：Flash 游戏在窗口失去焦点时会变暗/暂停（Stage deactivate）。
// 做法：把发给本控件的 去激活 消息在 WndProc 里吞掉，不传给 CefSharp/Chromium，
// 让页面始终认为自己处于激活状态。真实键盘焦点由系统照常处理，不影响输入。
using System;
using System.Windows.Forms;

namespace DDTDesktop
{
    public class KeepActiveBrowser : CefSharp.WinForms.ChromiumWebBrowser
    {
        const int WM_ACTIVATE = 0x0006;
        const int WM_ACTIVATEAPP = 0x001C;
        const int WM_NCACTIVATE = 0x0086;
        const int WM_KILLFOCUS = 0x0008;

        public KeepActiveBrowser(string url, CefSharp.IRequestContext ctx) : base(url, ctx) { }

        // CefSharp 在失去焦点时会调 host.SetFocus(false)，同样会触发页面 blur，这里拦掉
        protected override void OnLostFocus(EventArgs e)
        {
            // 故意不调用 base：不让 CEF 把"失焦"传给渲染进程
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_ACTIVATE:
                    // WA_INACTIVE = 0：窗口被取消激活
                    if (((int)m.WParam & 0xFFFF) == 0) { m.Result = IntPtr.Zero; return; }
                    break;

                case WM_NCACTIVATE:
                    // FALSE：边框/标题栏进入非激活态 —— 直接回 TRUE 让系统认为仍激活
                    if (m.WParam == IntPtr.Zero) { m.Result = (IntPtr)1; return; }
                    break;

                case WM_ACTIVATEAPP:
                    // 整个进程被切到后台
                    if (m.WParam == IntPtr.Zero) { m.Result = IntPtr.Zero; return; }
                    break;

                case WM_KILLFOCUS:
                    // 点右侧工具面板/备忘录时，键盘焦点从游戏控件转到 WinForms 控件，
                    // 这条消息会让 CEF 通知页面失焦 → Flash Stage deactivate → 游戏画面变暗。
                    // 直接吞掉，让页面始终以为自己有焦点（面板自己的输入不受影响）。
                    m.Result = IntPtr.Zero;
                    return;
            }
            base.WndProc(ref m);
        }
    }
}
