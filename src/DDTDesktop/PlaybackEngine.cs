// 脚本回放：按录制的动作序列重放到目标游戏标签。
//
// · 鼠标/滚轮/拖拽走 CDP Input.dispatchMouseEvent（PostMessage 点不动 Flash 游戏按钮），
//   键盘走 Input.dispatchKeyEvent；CDP 失败时退回 PostMessage。
// · 回放前如果窗口尺寸与脚本标记（小窗/大窗）不符，先自动切换，等画面尺寸对上再开始；
//   回放结束/中止时恢复切换前的尺寸。
// · 目标 = 开始回放时的活跃标签；切标签即中止；停止时补发 keyUp/mouseReleased 防卡键。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace DDTDesktop
{
    public class PlaybackEngine
    {
        public Func<GamePanel> GetActivePanel;
        public Func<bool> GetFullscreen;
        /// <summary>切窗口尺寸（实现方负责 marshal 到 UI 线程）</summary>
        public Action<bool> SetFullscreen;

        public event Action<int, int> Progress;     // (当前序号, 总数)，后台线程触发
        public event Action<int, int> Repeat;       // (当前第几遍, 总遍数)，后台线程触发
        public event Action<string> Finished;       // 结束原因，后台线程触发

        volatile bool _stop;
        Thread _thread;

        public bool Running { get { return _thread != null && _thread.IsAlive; } }

        public void Start(RecScript script)
        {
            Start(script, 1, 0);
        }

        public void Start(RecScript script, int times, int intervalMs)
        {
            if (Running || script == null) return;
            var gp = GetActivePanel == null ? null : GetActivePanel();
            if (gp == null) { Fire("请先打开游戏标签"); return; }
            if (script.Actions.Count == 0) { Fire("脚本是空的，先录一段吧"); return; }
            if (times < 1) times = 1;
            if (intervalMs < 0) intervalMs = 0;
            _stop = false;
            _thread = new Thread(delegate () { Run(script, gp, times, intervalMs); });
            _thread.IsBackground = true;
            _thread.Start();
        }

        public void Stop()
        {
            _stop = true;
        }

        void Run(RecScript script, GamePanel gp, int times, int intervalMs)
        {
            string reason = "回放完成";
            bool prevFull = GetFullscreen != null && GetFullscreen();
            bool switched = false;
            var pressedKeys = new HashSet<int>();
            bool mouseDown = false;
            string downButton = "left";
            // 回放倍速：等待、拖拽时长、动作间的小延时都按比例缩放（间隔仍按真实时间）
            double sp = script.Speed;
            if (sp < 0.25) sp = 0.25;
            if (sp > 4.0) sp = 4.0;

            try
            {
                // ---- 1) 对齐窗口尺寸 ----
                if (prevFull != script.IsFull)
                {
                    switched = true;
                    if (SetFullscreen != null) SetFullscreen(script.IsFull);
                    // 等画面尺寸变到脚本录制时的大小（最多 3 秒）
                    int wantW = script.SurfaceW, wantH = script.SurfaceH;
                    for (int i = 0; i < 60 && !_stop; i++)
                    {
                        Thread.Sleep(50);
                        Size s = gp.GetSurfaceSize();
                        if (Math.Abs(s.Width - wantW) <= 2 && Math.Abs(s.Height - wantH) <= 2) break;
                    }
                    Thread.Sleep(200);   // 给 Flash 一点重排时间
                }

                // ---- 2) 逐条执行（按次数重复，遍与遍之间按间隔等待） ----
                int total = script.Actions.Count;
                for (int rep = 1; rep <= times && !_stop; rep++)
                {
                    if (rep > 1 && intervalMs > 0) Sleep(intervalMs);
                    if (_stop) break;
                    if (Repeat != null) Repeat(rep, times);
                    if (rep > 1 && GetActivePanel != null && GetActivePanel() != gp)
                    {
                        reason = "已切换游戏标签，回放中止";
                        break;
                    }

                for (int i = 0; i < total; i++)
                {
                    if (_stop) { reason = "已停止回放"; break; }
                    if (GetActivePanel != null && GetActivePanel() != gp)
                    {
                        reason = "已切换游戏标签，回放中止";
                        break;
                    }
                    if (Progress != null) Progress(i + 1, total);

                    var a = script.Actions[i];
                    switch (a.Type)
                    {
                        case RecType.Wait:
                            Sleep((int)Math.Round(a.Ms / sp));
                            break;

                        case RecType.Click:
                        {
                            var p = new Point(a.X, a.Y);
                            int mask = GamePanel.MouseMask(a.Button);
                            if (!gp.PlaybackMouse("mousePressed", p, a.Button, 1, mask, 0, 0, 3000))
                                gp.PlaybackMouseFallback("mousePressed", p, a.Button, mask);
                            mouseDown = true; downButton = a.Button;
                            Thread.Sleep(Math.Max(3, (int)(25 / sp)));
                            if (_stop) break;
                            if (!gp.PlaybackMouse("mouseReleased", p, a.Button, 1, 0, 0, 0, 3000))
                                gp.PlaybackMouseFallback("mouseReleased", p, a.Button, 0);
                            mouseDown = false;
                            break;
                        }

                        case RecType.Wheel:
                        {
                            var p = new Point(a.X, a.Y);
                            if (!gp.PlaybackMouse("mouseWheel", p, "none", 0, 0, 0, a.Delta, 3000))
                            {
                                // 兜底：滚轮没有 PostMessage 版本，忽略
                            }
                            Thread.Sleep(Math.Max(3, (int)(20 / sp)));
                            break;
                        }

                        case RecType.Drag:
                        {
                            var start = new Point(a.X, a.Y);
                            int mask = GamePanel.MouseMask(a.Button);
                            string btn = string.IsNullOrEmpty(a.Button) ? "left" : a.Button;
                            if (!gp.PlaybackMouse("mousePressed", start, btn, 1, mask, 0, 0, 3000))
                                gp.PlaybackMouseFallback("mousePressed", start, btn, mask);
                            mouseDown = true; downButton = btn;

                            // 轨迹：优先用录制采样点，没有就按起终点线性插值
                            var pts = new List<Point>();
                            pts.Add(start);
                            if (a.Path.Count > 0) pts.AddRange(a.Path);
                            pts.Add(new Point(a.X2, a.Y2));

                            int steps = Math.Max(1, pts.Count - 1);
                            int per = a.Ms > 0 ? Math.Max(4, (int)(a.Ms / (double)steps / sp)) : Math.Max(3, (int)(15 / sp));
                            for (int k = 1; k < pts.Count; k++)
                            {
                                if (_stop) break;
                                Thread.Sleep(per);
                                var p = pts[k];
                                if (!gp.PlaybackMouse("mouseMoved", p, btn, 0, mask, 0, 0, 3000))
                                    gp.PlaybackMouseFallback("mouseMoved", p, btn, mask);
                            }
                            if (_stop) break;
                            var end = new Point(a.X2, a.Y2);
                            if (!gp.PlaybackMouse("mouseReleased", end, btn, 1, 0, 0, 0, 3000))
                                gp.PlaybackMouseFallback("mouseReleased", end, btn, 0);
                            mouseDown = false;
                            break;
                        }

                        case RecType.KeyDown:
                            if (!gp.PlaybackKey(a.Vk, true, a.Mods, 3000))
                                gp.PlaybackKeyFallback(a.Vk, true, a.Mods);
                            pressedKeys.Add(a.Vk);
                            Thread.Sleep(Math.Max(2, (int)(15 / sp)));
                            break;

                        case RecType.KeyUp:
                            if (!gp.PlaybackKey(a.Vk, false, a.Mods, 3000))
                                gp.PlaybackKeyFallback(a.Vk, false, a.Mods);
                            pressedKeys.Remove(a.Vk);
                            Thread.Sleep(Math.Max(2, (int)(15 / sp)));
                            break;
                    }
                }
                }
            }
            catch (Exception ex)
            {
                reason = "回放异常：" + ex.Message;
            }
            finally
            {
                // 释放残留按键/鼠标，避免卡键
                try
                {
                    foreach (int vk in pressedKeys)
                    {
                        if (!gp.PlaybackKey(vk, false, 0, 1000)) gp.PlaybackKeyFallback(vk, false, 0);
                    }
                    if (mouseDown)
                    {
                        var p = new Point(0, 0);
                        if (!gp.PlaybackMouse("mouseReleased", p, downButton, 1, 0, 0, 0, 1000))
                            gp.PlaybackMouseFallback("mouseReleased", p, downButton, 0);
                    }
                }
                catch { }

                if (switched && SetFullscreen != null)
                {
                    try { SetFullscreen(prevFull); } catch { }
                }
                Fire(reason);
            }
        }

        /// <summary>分段睡眠，保证停止按钮能及时响应</summary>
        void Sleep(int ms)
        {
            int left = Math.Max(0, ms);
            while (left > 0 && !_stop)
            {
                int chunk = Math.Min(50, left);
                Thread.Sleep(chunk);
                left -= chunk;
            }
        }

        void Fire(string reason)
        {
            if (Finished != null) Finished(reason);
        }
    }
}
