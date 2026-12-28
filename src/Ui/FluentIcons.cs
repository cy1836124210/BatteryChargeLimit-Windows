using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace BatteryChargeLimit.Ui
{
    /// <summary>Thin line icons in the spirit of Fluent System Icons (drawn locally, no icon font needed).</summary>
    public static class FluentIcons
    {
        private static Pen MakePen(Color color, float width)
        {
            Pen pen = new Pen(color, Math.Max(1f, width));
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            return pen;
        }

        public static void Check(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            using (Pen pen = MakePen(color, width))
            {
                g.DrawLines(pen, new PointF[]
                {
                    new PointF(cx - size * 0.28f, cy + size * 0.02f),
                    new PointF(cx - size * 0.06f, cy + size * 0.24f),
                    new PointF(cx + size * 0.32f, cy - size * 0.24f)
                });
            }
        }

        public static void Close(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            using (Pen pen = MakePen(color, width))
            {
                float d = size * 0.26f;
                g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                g.DrawLine(pen, cx + d, cy - d, cx - d, cy + d);
            }
        }

        public static void Minimize(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            using (Pen pen = MakePen(color, width))
            {
                float d = size * 0.28f;
                g.DrawLine(pen, cx - d, cy, cx + d, cy);
            }
        }

        public static void ChevronDown(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            using (Pen pen = MakePen(color, width))
            {
                g.DrawLines(pen, new PointF[]
                {
                    new PointF(cx - size * 0.28f, cy - size * 0.12f),
                    new PointF(cx, cy + size * 0.16f),
                    new PointF(cx + size * 0.28f, cy - size * 0.12f)
                });
            }
        }

        public static void ChevronRight(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            using (Pen pen = MakePen(color, width))
            {
                g.DrawLines(pen, new PointF[]
                {
                    new PointF(cx - size * 0.12f, cy - size * 0.28f),
                    new PointF(cx + size * 0.16f, cy),
                    new PointF(cx - size * 0.12f, cy + size * 0.28f)
                });
            }
        }

        /// <summary>Battery outline with a partial fill (navigation / identity).</summary>
        public static void Battery(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            float w = size * 0.78f;
            float h = size * 0.52f;
            float x = cx - size * 0.45f;
            float y = cy - h / 2f;
            RectangleF body = new RectangleF(x, y, w, h);
            float r = size * 0.12f;
            using (GraphicsPath path = FluentGfx.RoundRect(body, r))
            using (Pen pen = MakePen(color, width))
            {
                g.DrawPath(pen, path);
            }
            using (GraphicsPath clip = FluentGfx.RoundRect(new RectangleF(x + 2f * width, y + 2f * width, w - 4f * width, h - 4f * width), r * 0.5f))
            {
                GraphicsState state = g.Save();
                g.SetClip(clip);
                using (SolidBrush fill = new SolidBrush(color))
                {
                    g.FillRectangle(fill, x + 2f * width, y + 2f * width, (w - 4f * width) * 0.58f, h - 4f * width);
                }
                g.Restore(state);
            }
            using (Pen pen = MakePen(color, width))
            {
                float tx = x + w + size * 0.025f;
                g.DrawLine(pen, tx, cy - size * 0.11f, tx, cy + size * 0.11f);
            }
        }

        public static void Pulse(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            using (Pen pen = MakePen(color, width))
            {
                g.DrawLines(pen, new PointF[]
                {
                    new PointF(cx - size * 0.46f, cy + size * 0.04f),
                    new PointF(cx - size * 0.26f, cy + size * 0.04f),
                    new PointF(cx - size * 0.14f, cy - size * 0.28f),
                    new PointF(cx + size * 0.02f, cy + size * 0.32f),
                    new PointF(cx + size * 0.16f, cy + size * 0.04f),
                    new PointF(cx + size * 0.46f, cy + size * 0.04f)
                });
            }
        }

        /// <summary>Speedometer / gauge icon for the performance page.</summary>
        public static void Gauge(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            float r = size * 0.43f;
            RectangleF rect = new RectangleF(cx - r, cy - r, r * 2f, r * 2f);
            using (Pen pen = MakePen(color, width))
            {
                g.DrawArc(pen, rect, 150f, 240f);
                double angle = 300.0 * Math.PI / 180.0;
                g.DrawLine(pen, cx, cy, cx + r * 0.60f * (float)Math.Cos(angle), cy + r * 0.60f * (float)Math.Sin(angle));
            }
            using (SolidBrush fill = new SolidBrush(color))
            {
                g.FillEllipse(fill, cx - size * 0.07f, cy - size * 0.07f, size * 0.14f, size * 0.14f);
            }
        }

        public static void Info(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            using (Pen pen = MakePen(color, width))
            {
                float r = size * 0.43f;
                g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                g.DrawLine(pen, cx, cy - size * 0.10f, cx, cy + size * 0.20f);
                g.DrawLine(pen, cx, cy - size * 0.25f, cx, cy - size * 0.22f);
            }
        }

        public static void Warning(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            using (Pen pen = MakePen(color, width))
            {
                PointF[] tri = new PointF[]
                {
                    new PointF(cx, cy - size * 0.40f),
                    new PointF(cx + size * 0.44f, cy + size * 0.34f),
                    new PointF(cx - size * 0.44f, cy + size * 0.34f)
                };
                g.DrawPolygon(pen, tri);
                g.DrawLine(pen, cx, cy - size * 0.14f, cx, cy + size * 0.08f);
                g.DrawLine(pen, cx, cy + size * 0.20f, cx, cy + size * 0.23f);
            }
        }

        public static void ErrorCircle(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            using (Pen pen = MakePen(color, width))
            {
                float r = size * 0.43f;
                g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                float d = size * 0.15f;
                g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                g.DrawLine(pen, cx + d, cy - d, cx - d, cy + d);
            }
        }

        public static void ShieldCheck(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                float s = size;
                path.AddBezier(cx, cy - s * 0.43f, cx + s * 0.12f, cy - s * 0.34f, cx + s * 0.28f, cy - s * 0.31f, cx + s * 0.39f, cy - s * 0.31f);
                path.AddLine(cx + s * 0.39f, cy - s * 0.31f, cx + s * 0.39f, cy + s * 0.03f);
                path.AddBezier(cx + s * 0.39f, cy + s * 0.24f, cx + s * 0.32f, cy + s * 0.34f, cx + s * 0.14f, cy + s * 0.41f, cx, cy + s * 0.45f);
                path.AddBezier(cx, cy + s * 0.45f, cx - s * 0.18f, cy + s * 0.38f, cx - s * 0.39f, cy + s * 0.24f, cx - s * 0.39f, cy + s * 0.03f);
                path.AddLine(cx - s * 0.39f, cy + s * 0.03f, cx - s * 0.39f, cy - s * 0.31f);
                path.AddBezier(cx - s * 0.39f, cy - s * 0.31f, cx - s * 0.28f, cy - s * 0.31f, cx - s * 0.12f, cy - s * 0.34f, cx, cy - s * 0.43f);
                path.CloseFigure();
                using (Pen pen = MakePen(color, width))
                {
                    g.DrawPath(pen, path);
                }
            }
            using (Pen pen = MakePen(color, width))
            {
                g.DrawLines(pen, new PointF[]
                {
                    new PointF(cx - size * 0.17f, cy - size * 0.02f),
                    new PointF(cx - size * 0.04f, cy + size * 0.11f),
                    new PointF(cx + size * 0.18f, cy - size * 0.14f)
                });
            }
        }

        public static void Leaf(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            float s = size;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddBezier(cx - s * 0.34f, cy + s * 0.32f, cx - s * 0.38f, cy - s * 0.10f, cx - s * 0.04f, cy - s * 0.40f, cx + s * 0.40f, cy - s * 0.36f);
                path.AddBezier(cx + s * 0.40f, cy - s * 0.36f, cx + s * 0.42f, cy + s * 0.06f, cx + s * 0.10f, cy + s * 0.38f, cx - s * 0.34f, cy + s * 0.32f);
                path.CloseFigure();
                using (Pen pen = MakePen(color, width))
                {
                    g.DrawPath(pen, path);
                    g.DrawLine(pen, cx - s * 0.24f, cy + s * 0.32f, cx + s * 0.22f, cy - s * 0.18f);
                }
            }
        }

        public static void Folder(Graphics g, float cx, float cy, float size, Color color, float width)
        {
            using (Pen pen = MakePen(color, width))
            {
                float w = size * 0.82f;
                float h = size * 0.62f;
                float x = cx - w / 2f;
                float y = cy - h / 2f + size * 0.06f;
                g.DrawLines(pen, new PointF[]
                {
                    new PointF(x, y + h),
                    new PointF(x, y),
                    new PointF(x + w * 0.42f, y),
                    new PointF(x + w * 0.52f, y + h * 0.18f),
                    new PointF(x + w, y + h * 0.18f),
                    new PointF(x + w, y + h),
                    new PointF(x, y + h)
                });
            }
        }

        public static void Spinner(Graphics g, float cx, float cy, float radius, float angle, Color color, float width)
        {
            using (Pen track = MakePen(FluentColors.Alpha(color, 46), width))
            {
                g.DrawArc(track, cx - radius, cy - radius, radius * 2f, radius * 2f, 0f, 360f);
            }
            using (Pen pen = MakePen(color, width))
            {
                g.DrawArc(pen, cx - radius, cy - radius, radius * 2f, radius * 2f, angle, 250f);
            }
        }

        /// <summary>Filled status circle (white glyph) for diagnostics lines and inline status.</summary>
        public static void StatusCircle(Graphics g, float cx, float cy, float diameter, string kind)
        {
            Color fill;
            if (kind == "fail") fill = FluentColors.Error;
            else if (kind == "warn") fill = FluentColors.Warning;
            else if (kind == "info" || kind == "busy") fill = FluentColors.Accent;
            else fill = FluentColors.Success;
            float r = diameter / 2f;
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillEllipse(brush, cx - r, cy - r, diameter, diameter);
            }
            float w = Math.Max(1.4f, diameter * 0.105f);
            if (kind == "ok")
            {
                Check(g, cx, cy, diameter * 0.66f, Color.White, w);
            }
            else if (kind == "warn")
            {
                using (Pen pen = MakePen(Color.White, w))
                {
                    g.DrawLine(pen, cx, cy - diameter * 0.23f, cx, cy + diameter * 0.06f);
                    g.DrawLine(pen, cx, cy + diameter * 0.21f, cx, cy + diameter * 0.24f);
                }
            }
            else if (kind == "fail")
            {
                Close(g, cx, cy, diameter * 0.60f, Color.White, w);
            }
            else
            {
                using (Pen pen = MakePen(Color.White, w))
                {
                    g.DrawLine(pen, cx, cy - diameter * 0.12f, cx, cy + diameter * 0.18f);
                    g.DrawLine(pen, cx, cy - diameter * 0.25f, cx, cy - diameter * 0.22f);
                }
            }
        }

        /// <summary>Line status icon (no filled badge) for the Windows 11 Settings look.</summary>
        public static void StatusLine(Graphics g, float cx, float cy, float size, string kind)
        {
            if (kind == "ok") StatusCircle(g, cx, cy, size, "ok");
            else if (kind == "warn") Warning(g, cx, cy, size, FluentColors.Warning, size * 0.10f);
            else if (kind == "fail") ErrorCircle(g, cx, cy, size, FluentColors.Error, size * 0.10f);
            else if (kind == "info") Info(g, cx, cy, size, FluentColors.Accent, size * 0.10f);
            else Spinner(g, cx, cy, size * 0.36f, 0f, FluentColors.Accent, size * 0.10f);
        }
    }
}
