using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BatteryChargeLimit.Ui
{
    /// <summary>
    /// Light Fluent (Windows 11) design tokens. The accent follows the user's Windows
    /// accent colour; the rest is tuned to match Windows 11 Settings surfaces.
    /// </summary>
    public static class FluentColors
    {
        public static readonly Color WindowBackground = Color.FromArgb(243, 243, 243);
        public static readonly Color SidebarBackground = Color.FromArgb(249, 249, 249);
        public static readonly Color CardBackground = Color.White;
        public static readonly Color CardBorder = Color.FromArgb(229, 229, 229);
        public static readonly Color Divider = Color.FromArgb(235, 235, 235);
        public static readonly Color TextPrimary = Color.FromArgb(27, 27, 27);
        public static readonly Color TextSecondary = Color.FromArgb(93, 93, 93);
        public static readonly Color TextTertiary = Color.FromArgb(117, 117, 117);
        public static readonly Color TextDisabled = Color.FromArgb(160, 160, 160);
        public static readonly Color Hover = Color.FromArgb(240, 240, 240);
        public static readonly Color Pressed = Color.FromArgb(232, 232, 232);
        public static readonly Color SelectedNav = Color.FromArgb(235, 235, 235);
        public static readonly Color ControlFill = Color.FromArgb(251, 251, 251);
        public static readonly Color ControlBorder = Color.FromArgb(138, 138, 138);
        public static readonly Color DisabledFill = Color.FromArgb(240, 240, 240);
        public static readonly Color DisabledBorder = Color.FromArgb(224, 224, 224);
        public static readonly Color Success = Color.FromArgb(15, 123, 15);
        public static readonly Color SuccessSoft = Color.FromArgb(235, 247, 235);
        public static readonly Color Warning = Color.FromArgb(157, 93, 0);
        public static readonly Color WarningSoft = Color.FromArgb(255, 245, 224);
        public static readonly Color Error = Color.FromArgb(196, 43, 28);
        public static readonly Color ErrorSoft = Color.FromArgb(253, 236, 234);
        public static readonly Color CloseHover = Color.FromArgb(196, 43, 28);

        public static readonly Color Accent;
        public static readonly Color AccentHover;
        public static readonly Color AccentPressed;
        public static readonly Color AccentSoft;
        public static readonly Color AccentSoftBorder;
        public static readonly Color AccentText;
        public static readonly Color AccentDark;

        static FluentColors()
        {
            Accent = ReadAccentColor();
            AccentHover = Blend(Accent, Color.White, 0.12f);
            AccentPressed = Blend(Accent, Color.Black, 0.14f);
            AccentSoft = Blend(Accent, Color.White, 0.90f);
            AccentSoftBorder = Blend(Accent, Color.White, 0.66f);
            AccentDark = Blend(Accent, Color.Black, 0.24f);
            double luminance = (0.2126 * Accent.R + 0.7152 * Accent.G + 0.0722 * Accent.B) / 255.0;
            AccentText = luminance > 0.56 ? Color.FromArgb(0, 0, 0) : Color.White;
        }

        private static Color ReadAccentColor()
        {
            try
            {
                object value = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null);
                if (value is int)
                {
                    uint raw = unchecked((uint)(int)value);
                    int r = (int)(raw & 0xFF);
                    int g = (int)((raw >> 8) & 0xFF);
                    int b = (int)((raw >> 16) & 0xFF);
                    if (r + g + b > 40) return Color.FromArgb(255, r, g, b);
                }
            }
            catch { }
            return Color.FromArgb(0, 120, 212);
        }

        public static Color Blend(Color from, Color to, float amount)
        {
            if (amount < 0f) amount = 0f;
            if (amount > 1f) amount = 1f;
            return Color.FromArgb(
                (int)Math.Round(from.A + (to.A - from.A) * amount),
                (int)Math.Round(from.R + (to.R - from.R) * amount),
                (int)Math.Round(from.G + (to.G - from.G) * amount),
                (int)Math.Round(from.B + (to.B - from.B) * amount));
        }

        public static Color Alpha(Color color, int alpha)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), color.R, color.G, color.B);
        }
    }

    public sealed class FluentFonts : IDisposable
    {
        public const string UiFamily = "Microsoft YaHei UI";
        public const string DisplayFamily = "Segoe UI Variable Display";
        public const string TextFamily = "Segoe UI Variable Text";

        private readonly float _scale;
        private readonly Dictionary<string, Font> _cache = new Dictionary<string, Font>();

        public FluentFonts(float scale)
        {
            _scale = scale;
        }

        public Font Ui(float pixelSize, FontStyle style)
        {
            return Get(UiFamily, pixelSize, style);
        }

        public Font Display(float pixelSize, FontStyle style)
        {
            return Get(DisplayFamily, pixelSize, style);
        }

        public Font Text(float pixelSize, FontStyle style)
        {
            return Get(TextFamily, pixelSize, style);
        }

        public Font Get(string family, float pixelSize, FontStyle style)
        {
            string key = family + "|" + pixelSize.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "|" + ((int)style);
            Font font;
            if (!_cache.TryGetValue(key, out font))
            {
                font = new Font(family, Math.Max(1f, pixelSize * _scale), style, GraphicsUnit.Pixel);
                _cache[key] = font;
            }
            return font;
        }

        public void Dispose()
        {
            foreach (Font font in _cache.Values)
            {
                try { font.Dispose(); } catch { }
            }
            _cache.Clear();
        }
    }

    public static class FluentGfx
    {
        public static GraphicsPath RoundRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float max = Math.Min(rect.Width, rect.Height) / 2f;
            if (radius > max) radius = max;
            if (radius < 0.5f) radius = 0.5f;
            float d = radius * 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static void FillRounded(Graphics g, RectangleF rect, float radius, Color color)
        {
            using (GraphicsPath path = RoundRect(rect, radius))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        public static void FillRounded(Graphics g, RectangleF rect, float radius, Brush brush)
        {
            using (GraphicsPath path = RoundRect(rect, radius))
            {
                g.FillPath(brush, path);
            }
        }

        public static void StrokeRounded(Graphics g, RectangleF rect, float radius, Color color, float width)
        {
            if (rect.Width <= 0f || rect.Height <= 0f) return;
            using (GraphicsPath path = RoundRect(rect, radius))
            using (Pen pen = new Pen(color, Math.Max(1f, width)))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawPath(pen, path);
            }
        }

        public static void DrawCard(Graphics g, RectangleF rect, float scale, bool shadow)
        {
            float radius = 8f * scale;
            if (shadow)
            {
                GfxUtil.FillRounded(g, new RectangleF(rect.X, rect.Y + 2f * scale, rect.Width, rect.Height), radius + 1f * scale, Color.FromArgb(12, 0, 0, 0));
                GfxUtil.FillRounded(g, new RectangleF(rect.X, rect.Y + 1f * scale, rect.Width, rect.Height), radius, Color.FromArgb(8, 0, 0, 0));
            }
            FillRounded(g, rect, radius, FluentColors.CardBackground);
            StrokeRounded(g, RectangleF.Inflate(rect, -0.5f * scale, -0.5f * scale), radius, FluentColors.CardBorder, Math.Max(1f, scale));
        }

        public static void DrawInfoBar(Graphics g, RectangleF rect, float scale)
        {
            FillRounded(g, rect, 8f * scale, FluentColors.AccentSoft);
            StrokeRounded(g, RectangleF.Inflate(rect, -0.5f * scale, -0.5f * scale), 8f * scale, FluentColors.AccentSoftBorder, Math.Max(1f, scale));
        }

        public static float Measure(Graphics g, string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            using (StringFormat format = StringFormat.GenericTypographic)
            {
                return g.MeasureString(text, font, 10000, format).Width;
            }
        }

        public static void Text(Graphics g, string text, Font font, Color color, RectangleF rect, StringAlignment horizontal, StringAlignment vertical)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = horizontal;
                format.LineAlignment = vertical;
                format.FormatFlags = StringFormatFlags.NoWrap;
                format.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, font, brush, rect, format);
            }
        }

        public static void TextLeft(Graphics g, string text, Font font, Color color, float x, float y, float width, float height)
        {
            Text(g, text, font, color, new RectangleF(x, y, width, height), StringAlignment.Near, StringAlignment.Center);
        }

        public static void TextRight(Graphics g, string text, Font font, Color color, float x, float y, float width, float height)
        {
            Text(g, text, font, color, new RectangleF(x, y, width, height), StringAlignment.Far, StringAlignment.Center);
        }

        public static void TextCenter(Graphics g, string text, Font font, Color color, float x, float y, float width, float height)
        {
            Text(g, text, font, color, new RectangleF(x, y, width, height), StringAlignment.Center, StringAlignment.Center);
        }

        /// <summary>WinUI-style push button. Supports primary (accent), secondary (outline) and spinner states.</summary>
        public static void DrawButton(Graphics g, RectangleF rect, string text, Font font, bool enabled, bool primary,
            bool hovered, bool pressed, bool busy, float spinnerAngle, float scale)
        {
            float radius = 4f * scale;
            bool spinner = busy;
            if (!enabled && !busy)
            {
                FillRounded(g, rect, radius, primary ? FluentColors.DisabledFill : FluentColors.DisabledFill);
                StrokeRounded(g, RectangleF.Inflate(rect, -0.5f * scale, -0.5f * scale), radius, FluentColors.DisabledBorder, Math.Max(1f, scale));
                TextCenter(g, text, font, FluentColors.TextDisabled, rect.X, rect.Y, rect.Width, rect.Height);
                return;
            }

            if (primary)
            {
                Color fill = pressed ? FluentColors.AccentPressed : (hovered ? FluentColors.AccentHover : FluentColors.Accent);
                FillRounded(g, rect, radius, fill);
                StrokeRounded(g, RectangleF.Inflate(rect, -0.5f * scale, -0.5f * scale), radius, FluentColors.Alpha(FluentColors.AccentDark, 80), Math.Max(1f, scale));
                DrawButtonContent(g, rect, text, font, FluentColors.AccentText, spinner, spinnerAngle, scale);
            }
            else
            {
                Color fill = pressed ? FluentColors.Pressed : (hovered ? Color.FromArgb(249, 249, 249) : FluentColors.CardBackground);
                Color border = pressed ? Color.FromArgb(209, 209, 209) : Color.FromArgb(209, 209, 209);
                FillRounded(g, rect, radius, fill);
                StrokeRounded(g, RectangleF.Inflate(rect, -0.5f * scale, -0.5f * scale), radius, border, Math.Max(1f, scale));
                DrawButtonContent(g, rect, text, font, FluentColors.TextPrimary, spinner, spinnerAngle, scale);
            }
        }

        private static void DrawButtonContent(Graphics g, RectangleF rect, string text, Font font, Color color, bool spinner, float spinnerAngle, float scale)
        {
            if (!spinner)
            {
                TextCenter(g, text, font, color, rect.X, rect.Y, rect.Width, rect.Height);
                return;
            }
            float textWidth = Measure(g, text, font);
            float start = rect.X + (rect.Width - textWidth) / 2f - 16f * scale;
            FluentIcons.Spinner(g, start, rect.Y + rect.Height / 2f, 6.5f * scale, spinnerAngle, color, 2f * scale);
            TextCenter(g, text, font, color, rect.X + 8f * scale, rect.Y, rect.Width, rect.Height);
        }

        /// <summary>WinUI ToggleSwitch track (40x20 logical, filled row when on).</summary>
        public static void DrawToggle(Graphics g, RectangleF track, bool on, bool hovered, float scale)
        {
            float radius = track.Height / 2f;
            if (on)
            {
                Color fill = hovered ? FluentColors.AccentHover : FluentColors.Accent;
                FillRounded(g, track, radius, fill);
                float knob = 5.5f * scale;
                float x = track.Right - 10f * scale;
                float y = track.Y + track.Height / 2f;
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(40, 0, 0, 0)))
                {
                    g.FillEllipse(shadow, x - knob + 0.5f * scale, y - knob + 1.5f * scale, knob * 2f, knob * 2f);
                }
                using (SolidBrush white = new SolidBrush(Color.White))
                {
                    g.FillEllipse(white, x - knob, y - knob, knob * 2f, knob * 2f);
                }
            }
            else
            {
                Color fill = hovered ? Color.FromArgb(249, 249, 249) : Color.FromArgb(251, 251, 251);
                FillRounded(g, track, radius, fill);
                StrokeRounded(g, RectangleF.Inflate(track, -0.5f * scale, -0.5f * scale), radius, FluentColors.ControlBorder, Math.Max(1f, 1.1f * scale));
                float knob = 5.5f * scale;
                float x = track.X + 12f * scale;
                float y = track.Y + track.Height / 2f;
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(93, 93, 93)))
                {
                    g.FillEllipse(brush, x - knob, y - knob, knob * 2f, knob * 2f);
                }
            }
        }

        public static void DrawRadio(Graphics g, float cx, float cy, float diameter, bool selected, bool hovered, float scale)
        {
            float r = diameter / 2f;
            if (hovered && !selected)
            {
                using (SolidBrush hover = new SolidBrush(Color.FromArgb(14, 0, 0, 0)))
                {
                    g.FillEllipse(hover, cx - r - 4f * scale, cy - r - 4f * scale, diameter + 8f * scale, diameter + 8f * scale);
                }
            }
            if (selected)
            {
                using (Pen ring = new Pen(FluentColors.Accent, 2f * scale))
                {
                    g.DrawEllipse(ring, cx - r + scale, cy - r + scale, diameter - 2f * scale, diameter - 2f * scale);
                }
                float dot = diameter * 0.44f;
                using (SolidBrush fill = new SolidBrush(FluentColors.Accent))
                {
                    g.FillEllipse(fill, cx - dot / 2f, cy - dot / 2f, dot, dot);
                }
            }
            else
            {
                using (Pen ring = new Pen(Color.FromArgb(93, 93, 93), 1.2f * scale))
                {
                    g.DrawEllipse(ring, cx - r + 0.6f * scale, cy - r + 0.6f * scale, diameter - 1.2f * scale, diameter - 1.2f * scale);
                }
            }
        }
    }

    internal static class GfxUtil
    {
        public static void FillRounded(Graphics g, RectangleF rect, float radius, Color color)
        {
            using (GraphicsPath path = FluentGfx.RoundRect(rect, radius))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }
    }
}
