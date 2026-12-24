using System;
using System.Runtime.InteropServices;

namespace GlassDeck.App
{
    /// <summary>
    /// Windows virtual-desktop access via the documented IVirtualDesktopManager
    /// COM interface. Every call fails soft: on older Windows or any COM error
    /// the caller treats the current desktop as unknown and shows all panels.
    /// </summary>
    internal static class VirtualDesktops
    {
        [ComImport]
        [Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IVirtualDesktopManager
        {
            [PreserveSig]
            int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, out int onCurrentDesktop);

            [PreserveSig]
            int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);

            [PreserveSig]
            int MoveWindowToDesktop(IntPtr topLevelWindow, ref Guid desktopId);
        }

        [ComImport]
        [Guid("C5E0CDCA-7B6E-41B2-9FC4-D93975CC467B")]
        private class VirtualDesktopManagerClass { }

        private static IVirtualDesktopManager _manager;
        private static bool _unavailable;

        private static IVirtualDesktopManager Manager()
        {
            if (_unavailable) return null;
            if (_manager == null)
            {
                try { _manager = (IVirtualDesktopManager)new VirtualDesktopManagerClass(); }
                catch { _unavailable = true; return null; }
            }
            return _manager;
        }

        /// <summary>Desktop GUID a window lives on, or null when unknown.</summary>
        public static string DesktopIdOf(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            try
            {
                IVirtualDesktopManager mgr = Manager();
                if (mgr == null) return null;
                Guid id;
                if (mgr.GetWindowDesktopId(hwnd, out id) != 0 || id == Guid.Empty) return null;
                return id.ToString();
            }
            catch { return null; }
        }

        public static bool? IsOnCurrentDesktop(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            try
            {
                IVirtualDesktopManager mgr = Manager();
                if (mgr == null) return null;
                int onCurrent;
                if (mgr.IsWindowOnCurrentVirtualDesktop(hwnd, out onCurrent) != 0) return null;
                return onCurrent != 0;
            }
            catch { return null; }
        }

        /// <summary>Move one of our own windows to a desktop (best effort).</summary>
        public static bool MoveWindow(IntPtr hwnd, string desktopId)
        {
            if (hwnd == IntPtr.Zero) return false;
            Guid id;
            if (!Guid.TryParse(desktopId ?? "", out id) || id == Guid.Empty) return false;
            try
            {
                IVirtualDesktopManager mgr = Manager();
                if (mgr == null) return false;
                return mgr.MoveWindowToDesktop(hwnd, ref id) == 0;
            }
            catch { return false; }
        }
    }

    /// <summary>
    /// Low-level mouse hook that reports a double-click on empty desktop
    /// (not on a desktop icon, not on a panel/app). Lightweight: it only
    /// inspects left-button presses and does the icon hit-test on the
    /// second click of a candidate pair.
    /// </summary>
    internal sealed class DesktopDoubleClickHook : IDisposable
    {
        private const int WH_MOUSE_LL = 14;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const uint GA_ROOT = 2;
        private const int LVM_HITTEST = 0x1000 + 18;

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct Point { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseHookStruct
        {
            public Point Pt;
            public IntPtr MouseData;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LvHitTestInfo
        {
            public Point Pt;
            public uint Flags;
            public int IItem;
            public int ISubItem;
            public int IGroup;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc proc,
            IntPtr module, uint threadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int nCode,
            IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string moduleName);

        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point point);

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

        [DllImport("user32.dll")]
        private static extern bool ScreenToClient(IntPtr hwnd, ref Point point);

        [DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address,
            UIntPtr size, uint allocationType, uint protect);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualFreeEx(IntPtr process, IntPtr address,
            UIntPtr size, uint freeType);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteProcessMemory(IntPtr process, IntPtr address,
            byte[] buffer, UIntPtr size, out UIntPtr written);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr process, IntPtr address,
            byte[] buffer, UIntPtr size, out UIntPtr read);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        private readonly Action _onDoubleClick;
        private HookProc _proc; // keep alive for the hook's lifetime
        private IntPtr _hook = IntPtr.Zero;
        private uint _lastClickTime;
        private int _lastX;
        private int _lastY;

        public DesktopDoubleClickHook(Action onDoubleClick)
        {
            _onDoubleClick = onDoubleClick;
        }

        public bool Install()
        {
            if (_hook != IntPtr.Zero) return true;
            try
            {
                _proc = HookCallback;
                _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
                return _hook != IntPtr.Zero;
            }
            catch { return false; }
        }

        public void Dispose()
        {
            try
            {
                if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
            }
            catch { }
            _hook = IntPtr.Zero;
            _proc = null;
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode >= 0 && wParam.ToInt32() == WM_LBUTTONDOWN)
                {
                    MouseHookStruct data = (MouseHookStruct)Marshal.PtrToStructure(
                        lParam, typeof(MouseHookStruct));
                    uint now = data.Time;
                    uint window = GetDoubleClickTime();
                    if (window == 0) window = 500;
                    bool second = _lastClickTime != 0 &&
                        now - _lastClickTime <= window &&
                        Math.Abs(data.Pt.X - _lastX) <= 6 &&
                        Math.Abs(data.Pt.Y - _lastY) <= 6;
                    if (second)
                    {
                        _lastClickTime = 0;
                        if (IsEmptyDesktop(data.Pt)) _onDoubleClick();
                    }
                    else
                    {
                        _lastClickTime = now;
                        _lastX = data.Pt.X;
                        _lastY = data.Pt.Y;
                    }
                }
            }
            catch { }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        /// <summary>True when the point is on the desktop surface, not an icon/app/panel.</summary>
        private static bool IsEmptyDesktop(Point screenPoint)
        {
            try
            {
                IntPtr hwnd = WindowFromPoint(screenPoint);
                if (hwnd == IntPtr.Zero) return false;
                string cls = NativeMethods.WindowClass(hwnd);
                if (cls == "Progman" || cls == "WorkerW") return true;
                if (cls != "SysListView32") return false;
                IntPtr root = GetAncestor(hwnd, GA_ROOT);
                string rootCls = NativeMethods.WindowClass(root);
                if (rootCls != "Progman" && rootCls != "WorkerW") return false;
                // Desktop icon list: only count clicks that miss every icon.
                return ListViewHitItem(hwnd, screenPoint) < 0;
            }
            catch { return false; }
        }

        /// <summary>LVM_HITTEST against Explorer's desktop list; -1 = empty space, -2 = unknown.</summary>
        private static int ListViewHitItem(IntPtr listView, Point screenPoint)
        {
            IntPtr process = IntPtr.Zero;
            IntPtr remote = IntPtr.Zero;
            try
            {
                uint pid;
                NativeMethods.GetWindowThreadProcessId(listView, out pid);
                if (pid == 0) return -2;
                const uint PROCESS_VM_OPERATION = 0x0008;
                const uint PROCESS_VM_READ = 0x0010;
                const uint PROCESS_VM_WRITE = 0x0020;
                process = OpenProcess(
                    PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
                if (process == IntPtr.Zero) return -2;

                int size = Marshal.SizeOf(typeof(LvHitTestInfo));
                const uint MEM_COMMIT = 0x1000;
                const uint MEM_RESERVE = 0x2000;
                const uint PAGE_READWRITE = 0x04;
                remote = VirtualAllocEx(process, IntPtr.Zero, (UIntPtr)size,
                    MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
                if (remote == IntPtr.Zero) return -2;

                Point client = screenPoint;
                if (!ScreenToClient(listView, ref client)) return -2;
                LvHitTestInfo info = new LvHitTestInfo { Pt = client, IItem = -1 };
                byte[] buffer = new byte[size];
                IntPtr local = Marshal.AllocHGlobal(size);
                try
                {
                    Marshal.StructureToPtr(info, local, false);
                    Marshal.Copy(local, buffer, 0, size);
                }
                finally { Marshal.FreeHGlobal(local); }

                UIntPtr written;
                if (!WriteProcessMemory(process, remote, buffer, (UIntPtr)size, out written))
                    return -2;
                IntPtr result = SendMessage(listView, LVM_HITTEST, IntPtr.Zero, remote);
                return result.ToInt32();
            }
            catch { return -2; }
            finally
            {
                try
                {
                    if (remote != IntPtr.Zero && process != IntPtr.Zero)
                        VirtualFreeEx(process, remote, UIntPtr.Zero, 0x8000); // MEM_RELEASE
                    if (process != IntPtr.Zero) CloseHandle(process);
                }
                catch { }
            }
        }
    }
}
