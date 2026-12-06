// 轻量矢量图标：用 GDI+ 线条绘制，彻底摆脱 Segoe MDL2 Assets 字体依赖。
// Win7 / Win8.1 / 精简系统没有该字体时不会再显示成方块，高 DPI 下也比字体更锐利。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DDTDesktop
{
    public static class Icons
    {
        public enum Kind
        {
            Home, Sound, Mute, Refresh, Close, Settings,
            Minimize, Maximize, Restore, Toolbox, Gamepad, More,
            Edit, Delete, Eye, EyeOff, Chevron, Rename, Key, List,
        }

        static PointF P(float ox, float oy, float s, float x, float y)
        {
            return new PointF(ox + x * s, oy + y * s);
        }

        /// <summary>在 rect 内居中绘制图标（图标按正方形区域等比缩放）</summary>
        public static void Draw(Graphics g, Kind kind, RectangleF rect, Color color, float weight)
        {
            if (rect.Width < 3 || rect.Height < 3) return;
            float s = Math.Min(rect.Width, rect.Height);
            float ox = rect.X + (rect.Width - s) / 2f;
            float oy = rect.Y + (rect.Height - s) / 2f;
            float w = Math.Max(1.1f, s * 0.085f) * (weight <= 0 ? 1f : weight);

            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                using (var pen = new Pen(color, w))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    DrawWith(g, pen, kind, ox, oy, s, color);
                }
            }
            finally { g.SmoothingMode = old; }
        }

        static void DrawWith(Graphics g, Pen pen, Kind kind, float ox, float oy, float s, Color color)
        {
            switch (kind)
            {
                case Kind.Home:
                    g.DrawLine(pen, P(ox, oy, s, .14f, .47f), P(ox, oy, s, .50f, .15f));
                    g.DrawLine(pen, P(ox, oy, s, .50f, .15f), P(ox, oy, s, .86f, .47f));
                    g.DrawLine(pen, P(ox, oy, s, .22f, .44f), P(ox, oy, s, .22f, .85f));
                    g.DrawLine(pen, P(ox, oy, s, .78f, .44f), P(ox, oy, s, .78f, .85f));
                    g.DrawLine(pen, P(ox, oy, s, .22f, .85f), P(ox, oy, s, .78f, .85f));
                    break;

                case Kind.Sound:
                case Kind.Mute:
                    g.DrawPolygon(pen, new PointF[]
                    {
                        P(ox, oy, s, .16f, .39f), P(ox, oy, s, .33f, .39f),
                        P(ox, oy, s, .50f, .23f), P(ox, oy, s, .50f, .77f),
                        P(ox, oy, s, .33f, .61f), P(ox, oy, s, .16f, .61f),
                    });
                    if (kind == Kind.Mute)
                    {
                        g.DrawLine(pen, P(ox, oy, s, .62f, .38f), P(ox, oy, s, .82f, .62f));
                        g.DrawLine(pen, P(ox, oy, s, .82f, .38f), P(ox, oy, s, .62f, .62f));
                    }
                    else
                    {
                        g.DrawArc(pen, ox + .44f * s, oy + .35f * s, .26f * s, .30f * s, -55, 110);
                        g.DrawArc(pen, ox + .40f * s, oy + .24f * s, .44f * s, .52f * s, -55, 110);
                    }
                    break;

                case Kind.Refresh:
                    g.DrawArc(pen, ox + .18f * s, oy + .18f * s, .64f * s, .64f * s, 60, 270);
                    g.DrawLine(pen, P(ox, oy, s, .74f, .14f), P(ox, oy, s, .88f, .22f));
                    g.DrawLine(pen, P(ox, oy, s, .88f, .22f), P(ox, oy, s, .86f, .37f));
                    break;

                case Kind.Close:
                    g.DrawLine(pen, P(ox, oy, s, .26f, .26f), P(ox, oy, s, .74f, .74f));
                    g.DrawLine(pen, P(ox, oy, s, .74f, .26f), P(ox, oy, s, .26f, .74f));
                    break;

                case Kind.Settings:
                    // 内孔 + 齿轮外圈 + 8 个齿（之前只有内圆+射线，看起来像太阳）
                    g.DrawEllipse(pen, ox + .38f * s, oy + .38f * s, .24f * s, .24f * s);
                    g.DrawEllipse(pen, ox + .23f * s, oy + .23f * s, .54f * s, .54f * s);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4.0;
                        float x1 = .50f + (float)Math.Cos(a) * .31f;
                        float y1 = .50f + (float)Math.Sin(a) * .31f;
                        float x2 = .50f + (float)Math.Cos(a) * .42f;
                        float y2 = .50f + (float)Math.Sin(a) * .42f;
                        g.DrawLine(pen, P(ox, oy, s, x1, y1), P(ox, oy, s, x2, y2));
                    }
                    break;

                case Kind.Minimize:
                    g.DrawLine(pen, P(ox, oy, s, .24f, .50f), P(ox, oy, s, .76f, .50f));
                    break;

                case Kind.Maximize:
                    g.DrawRectangle(pen, ox + .25f * s, oy + .25f * s, .50f * s, .50f * s);
                    break;

                case Kind.Restore:
                    g.DrawRectangle(pen, ox + .20f * s, oy + .32f * s, .44f * s, .44f * s);
                    g.DrawLine(pen, P(ox, oy, s, .34f, .32f), P(ox, oy, s, .34f, .22f));
                    g.DrawLine(pen, P(ox, oy, s, .34f, .22f), P(ox, oy, s, .80f, .22f));
                    g.DrawLine(pen, P(ox, oy, s, .80f, .22f), P(ox, oy, s, .80f, .68f));
                    g.DrawLine(pen, P(ox, oy, s, .80f, .68f), P(ox, oy, s, .64f, .68f));
                    break;

                case Kind.Toolbox:
                    g.DrawRectangle(pen, ox + .16f * s, oy + .38f * s, .68f * s, .42f * s);
                    g.DrawLine(pen, P(ox, oy, s, .34f, .38f), P(ox, oy, s, .34f, .27f));
                    g.DrawLine(pen, P(ox, oy, s, .34f, .27f), P(ox, oy, s, .66f, .27f));
                    g.DrawLine(pen, P(ox, oy, s, .66f, .27f), P(ox, oy, s, .66f, .38f));
                    g.DrawLine(pen, P(ox, oy, s, .42f, .38f), P(ox, oy, s, .42f, .50f));
                    g.DrawLine(pen, P(ox, oy, s, .42f, .50f), P(ox, oy, s, .58f, .50f));
                    g.DrawLine(pen, P(ox, oy, s, .58f, .50f), P(ox, oy, s, .58f, .38f));
                    break;

                case Kind.Gamepad:
                    using (var path = Theme.RoundedRect(
                        new RectangleF(ox + .10f * s, oy + .34f * s, .80f * s, .38f * s), .18f * s))
                        g.DrawPath(pen, path);
                    // 左十字
                    g.DrawLine(pen, P(ox, oy, s, .25f, .44f), P(ox, oy, s, .25f, .62f));
                    g.DrawLine(pen, P(ox, oy, s, .17f, .53f), P(ox, oy, s, .33f, .53f));
                    // 右键
                    using (var b = new SolidBrush(color))
                    {
                        g.FillEllipse(b, ox + .62f * s, oy + .47f * s, .09f * s, .09f * s);
                        g.FillEllipse(b, ox + .74f * s, oy + .47f * s, .09f * s, .09f * s);
                    }
                    break;

                case Kind.More:
                    using (var b = new SolidBrush(color))
                    {
                        float d = .10f * s;
                        g.FillEllipse(b, ox + .50f * s - d / 2, oy + .50f * s - d / 2, d, d);
                        g.FillEllipse(b, ox + .28f * s - d / 2, oy + .50f * s - d / 2, d, d);
                        g.FillEllipse(b, ox + .72f * s - d / 2, oy + .50f * s - d / 2, d, d);
                    }
                    break;

                case Kind.Edit:
                    g.DrawPolygon(pen, new PointF[]
                    {
                        P(ox, oy, s, .20f, .80f), P(ox, oy, s, .26f, .59f),
                        P(ox, oy, s, .68f, .17f), P(ox, oy, s, .83f, .32f),
                        P(ox, oy, s, .41f, .74f),
                    });
                    g.DrawLine(pen, P(ox, oy, s, .26f, .59f), P(ox, oy, s, .41f, .74f));
                    break;

                case Kind.Rename:
                    // 标签：表示给脚本命名/加备注
                    g.DrawPolygon(pen, new PointF[]
                    {
                        P(ox, oy, s, .16f, .50f), P(ox, oy, s, .42f, .22f),
                        P(ox, oy, s, .84f, .22f), P(ox, oy, s, .84f, .78f),
                        P(ox, oy, s, .42f, .78f),
                    });
                    g.DrawEllipse(pen, P(ox, oy, s, .32f, .46f).X, P(ox, oy, s, .32f, .46f).Y,
                                  s * .08f, s * .08f);
                    break;

                case Kind.Key:
                    // 钥匙：左侧圆环 + 右侧钥匙杆与齿
                    g.DrawEllipse(pen, P(ox, oy, s, .16f, .36f).X, P(ox, oy, s, .16f, .36f).Y,
                                  s * .28f, s * .28f);
                    g.DrawLine(pen, P(ox, oy, s, .44f, .50f), P(ox, oy, s, .86f, .50f));
                    g.DrawLine(pen, P(ox, oy, s, .70f, .50f), P(ox, oy, s, .70f, .68f));
                    g.DrawLine(pen, P(ox, oy, s, .84f, .50f), P(ox, oy, s, .84f, .63f));
                    break;

                case Kind.List:
                    // 列表：三行圆点 + 横线（表示动作列表/编辑）
                    for (int i = 0; i < 3; i++)
                    {
                        float yy = .26f + i * .24f;
                        g.DrawEllipse(pen, P(ox, oy, s, .14f, yy - .035f).X, P(ox, oy, s, .14f, yy - .035f).Y,
                                      s * .07f, s * .07f);
                        g.DrawLine(pen, P(ox, oy, s, .34f, yy), P(ox, oy, s, .86f, yy));
                    }
                    break;

                case Kind.Delete:
                    g.DrawLine(pen, P(ox, oy, s, .24f, .30f), P(ox, oy, s, .76f, .30f));
                    g.DrawLine(pen, P(ox, oy, s, .40f, .30f), P(ox, oy, s, .40f, .20f));
                    g.DrawLine(pen, P(ox, oy, s, .40f, .20f), P(ox, oy, s, .60f, .20f));
                    g.DrawLine(pen, P(ox, oy, s, .60f, .20f), P(ox, oy, s, .60f, .30f));
                    g.DrawLine(pen, P(ox, oy, s, .30f, .30f), P(ox, oy, s, .35f, .82f));
                    g.DrawLine(pen, P(ox, oy, s, .70f, .30f), P(ox, oy, s, .65f, .82f));
                    g.DrawLine(pen, P(ox, oy, s, .35f, .82f), P(ox, oy, s, .65f, .82f));
                    break;

                case Kind.Chevron:
                    g.DrawLine(pen, P(ox, oy, s, .30f, .42f), P(ox, oy, s, .50f, .62f));
                    g.DrawLine(pen, P(ox, oy, s, .50f, .62f), P(ox, oy, s, .70f, .42f));
                    break;

                case Kind.Eye:
                case Kind.EyeOff:
                    using (var path = new GraphicsPath())
                    {
                        path.AddBezier(P(ox, oy, s, .12f, .50f), P(ox, oy, s, .30f, .24f),
                                       P(ox, oy, s, .70f, .24f), P(ox, oy, s, .88f, .50f));
                        path.AddBezier(P(ox, oy, s, .88f, .50f), P(ox, oy, s, .70f, .76f),
                                       P(ox, oy, s, .30f, .76f), P(ox, oy, s, .12f, .50f));
                        g.DrawPath(pen, path);
                    }
                    using (var b = new SolidBrush(color))
                        g.FillEllipse(b, ox + .41f * s, oy + .41f * s, .18f * s, .18f * s);
                    if (kind == Kind.EyeOff)
                        g.DrawLine(pen, P(ox, oy, s, .20f, .80f), P(ox, oy, s, .80f, .20f));
                    break;
            }
        }
    }

    /// <summary>纯图标按钮：替代「IconButton + Segoe MDL2 Assets 字体字形」的写法</summary>
    public class IconGlyphButton : IconButton
    {
        public Icons.Kind Kind;
        public float Weight = 1f;

        public IconGlyphButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Text = "";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Color c = Enabled ? ForeColor : Theme.TextDim;
            float pad = Dpi.SF(4f);
            var r = new RectangleF(pad, pad, Width - pad * 2, Height - pad * 2);
            Icons.Draw(e.Graphics, Kind, r, c, Weight);
        }
    }

    /// <summary>只显示一个矢量图标的轻量控件（用于工作台标题等）</summary>
    public class IconView : Control
    {
        public Icons.Kind Kind;
        public float Weight = 1f;

        public IconView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // 先铺父容器底色，避免透明背景残留其它控件的旧像素
            DarkControls.PaintParent(e.Graphics, this);
            Icons.Draw(e.Graphics, Kind, new RectangleF(0, 0, Width, Height), ForeColor, Weight);
        }
    }
}
