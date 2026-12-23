using System;
using System.Runtime.InteropServices;

namespace GlassDeck.App
{
    internal static class NativeMethods
    {
        public const int WM_HOTKEY = 0x0312;
        public const int WM_NCHITTEST = 0x0084;
        public const int HTCLIENT = 1;
        public const int HTLEFT = 10;
        public const int HTRIGHT = 11;
        public const int HTTOP = 12;
        public const int HTTOPLEFT = 13;
        public const int HTTOPRIGHT = 14;
        public const int HTBOTTOM = 15;
        public const int HTBOTTOMLEFT = 16;
        public const int HTBOTTOMRIGHT = 17;

        [StructLayout(LayoutKind.Sequential)]
        public struct Margins
        {
            public int Left;
            public int Right;
            public int Top;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("dwmapi.dll")]
        public static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("psapi.dll")]
        public static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("shell32.dll")]
        public static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

        // DWM attributes
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        public const int DWMSBT_NONE = 1;
        public const int DWMSBT_TRANSIENTWINDOW = 3; // Desktop Acrylic (Win11 22H2+)
        public const int DWMWCP_ROUND = 2;

        public static bool IsWindows11_22H2OrLater()
        {
            try
            {
                Version v = Environment.OSVersion.Version;
                return v.Major > 10 || (v.Major == 10 && v.Build >= 22621);
            }
            catch { return false; }
        }

        /// <summary>Apply Acrylic backdrop + rounded corners + dark title where supported. Safe no-op elsewhere.</summary>
        public static void ApplyGlass(IntPtr hwnd, bool dark)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int darkVal = dark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkVal, sizeof(int));
                if (IsWindows11_22H2OrLater())
                {
                    Margins m = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                    DwmExtendFrameIntoClientArea(hwnd, ref m);
                    int backdrop = DWMSBT_TRANSIENTWINDOW;
                    DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
                    int corner = DWMWCP_ROUND;
                    DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
                }
            }
            catch { /* Win10 fallback: translucent brush only */ }
        }

        /// <summary>Remove the Acrylic backdrop (eco mode while another app covers the desktop).</summary>
        public static void RemoveGlass(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int backdrop = DWMSBT_NONE;
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
            }
            catch { }
        }

        public static string WindowClass(IntPtr hwnd)
        {
            try
            {
                var sb = new System.Text.StringBuilder(256);
                GetClassName(hwnd, sb, sb.Capacity);
                return sb.ToString();
            }
            catch { return ""; }
        }
    }

    internal static class HotkeyParser
    {
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        /// <summary>Parse e.g. "Ctrl+Alt+Space", "Win+Shift+F9", "Ctrl+K".</summary>
        public static bool TryParse(string text, out uint modifiers, out uint vk)
        {
            modifiers = 0;
            vk = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string[] parts = text.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0) return false;
                string lower = p.ToLowerInvariant();
                if (lower == "ctrl" || lower == "control") modifiers |= MOD_CONTROL;
                else if (lower == "alt") modifiers |= MOD_ALT;
                else if (lower == "shift") modifiers |= MOD_SHIFT;
                else if (lower == "win" || lower == "windows" || lower == "meta") modifiers |= MOD_WIN;
                else
                {
                    if (vk != 0) return false; // two keys
                    if (!TryParseKey(p, out vk)) return false;
                }
            }
            if (vk == 0) return false;
            modifiers |= MOD_NOREPEAT;
            return true;
        }

        private static bool TryParseKey(string p, out uint vk)
        {
            vk = 0;
            string lower = p.ToLowerInvariant();
            if (lower == "space") { vk = 0x20; return true; }
            if (lower == "enter" || lower == "return") { vk = 0x0D; return true; }
            if (lower == "tab") { vk = 0x09; return true; }
            if (lower == "esc" || lower == "escape") { vk = 0x1B; return true; }
            if (lower == "`" || lower == "backtick" || lower == "tilde") { vk = 0xC0; return true; }
            if (lower.Length >= 2 && lower[0] == 'f')
            {
                int n;
                if (int.TryParse(lower.Substring(1), out n) && n >= 1 && n <= 24)
                {
                    vk = (uint)(0x70 + n - 1);
                    return true;
                }
                return false;
            }
            if (p.Length == 1)
            {
                char c = char.ToUpperInvariant(p[0]);
                if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    vk = (uint)c;
                    return true;
                }
            }
            return false;
        }
    }
}
