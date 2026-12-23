using System;
using System.Windows;
using System.Windows.Media;
using GlassDeck.Core;
using Microsoft.Win32;

namespace GlassDeck.App
{
    internal sealed class Palette
    {
        public bool Dark;
        public Brush Background;
        public Brush OpaqueBackground;
        public Brush Header;
        public Brush Text;
        public Brush Muted;
        public Brush Border;
        public Brush Accent;
        public Brush Hover;
        public Brush Selected;
        public Brush Input;
        public Color AccentColor;
    }

    internal static class Theme
    {
        public static bool IsDark(AppSettings settings)
        {
            string t = settings == null ? "system" : (settings.Theme ?? "system");
            if (string.Equals(t, "dark", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(t, "light", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("AppsUseLightTheme");
                        if (v is int) return ((int)v) == 0;
                    }
                }
            }
            catch { }
            return true;
        }

        public static bool TryParseColor(string text, out Color color)
        {
            color = Colors.Transparent;
            if (string.IsNullOrWhiteSpace(text)) return false;
            try
            {
                object o = ColorConverter.ConvertFromString(text.Trim());
                if (o is Color) { color = (Color)o; return true; }
            }
            catch { }
            return false;
        }

        private static Brush Frozen(Color c)
        {
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private static Color WithAlpha(Color c, double opacity)
        {
            double o = Math.Max(0.05, Math.Min(1.0, opacity));
            return Color.FromArgb((byte)Math.Round(o * 255), c.R, c.G, c.B);
        }

        /// <summary>Palette for a panel (panelColor/panelOpacity override settings when set).</summary>
        public static Palette Create(AppSettings settings, string panelColor, double? panelOpacity)
        {
            bool dark = IsDark(settings);
            double opacity = panelOpacity.HasValue ? panelOpacity.Value
                : (settings != null ? settings.Opacity : 0.72);
            Color accent;
            if (!TryParseColor(settings != null ? settings.Accent : null, out accent))
                accent = Color.FromRgb(0x7C, 0x5C, 0xFF);

            Color baseColor;
            if (!TryParseColor(panelColor, out baseColor))
                baseColor = dark ? Color.FromRgb(0x18, 0x1A, 0x22) : Color.FromRgb(0xF4, 0xF6, 0xFB);
            else if (dark)
            {
                // Deepen a chosen tint so text stays readable in dark mode.
                baseColor = Color.FromRgb(
                    (byte)(baseColor.R * 0.45), (byte)(baseColor.G * 0.45), (byte)(baseColor.B * 0.45));
            }
            else
            {
                baseColor = Color.FromRgb(
                    (byte)(baseColor.R + (255 - baseColor.R) * 0.72),
                    (byte)(baseColor.G + (255 - baseColor.G) * 0.72),
                    (byte)(baseColor.B + (255 - baseColor.B) * 0.72));
            }

            Palette p = new Palette();
            p.Dark = dark;
            p.AccentColor = accent;
            p.Background = Frozen(WithAlpha(baseColor, opacity));
            p.OpaqueBackground = Frozen(Color.FromRgb(baseColor.R, baseColor.G, baseColor.B));
            p.Header = Frozen(WithAlpha(baseColor, Math.Min(1.0, opacity + 0.16)));
            p.Text = Frozen(dark ? Color.FromRgb(0xF2, 0xF4, 0xF8) : Color.FromRgb(0x16, 0x1A, 0x24));
            p.Muted = Frozen(dark ? Color.FromArgb(0xB8, 0xC9, 0xD1, 0xE0) : Color.FromArgb(0xB8, 0x3A, 0x42, 0x55));
            p.Border = Frozen(dark ? Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x44, 0x10, 0x14, 0x20));
            p.Accent = Frozen(accent);
            p.Hover = Frozen(dark ? Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x22, 0x10, 0x14, 0x20));
            p.Selected = Frozen(Color.FromArgb(0x59, accent.R, accent.G, accent.B));
            p.Input = Frozen(dark ? Color.FromArgb(0x66, 0x00, 0x00, 0x00) : Color.FromArgb(0x88, 0xFF, 0xFF, 0xFF));
            return p;
        }

        public static FlowDirection DirectionFor(string language)
        {
            if (string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase))
                return FlowDirection.RightToLeft;
            return FlowDirection.LeftToRight;
        }
    }
}
