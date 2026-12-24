using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using GlassDeck.Core;
using Microsoft.Win32;
using Drawing = System.Drawing;

namespace GlassDeck.App
{
    internal sealed class AppController
    {
        public string ConfigPath { get; private set; }
        public AppConfig Config { get; private set; }
        public Localizer Loc { get; private set; }
        public bool PanelsVisible { get; private set; }

        private readonly List<PanelWindow> _windows = new List<PanelWindow>();
        private System.Windows.Forms.NotifyIcon _tray;
        private Drawing.Icon _trayIcon;
        private PeekWindow _peek;
        private SettingsWindow _settings;
        private Window _hotkeyWindow;
        private IntPtr _hotkeyHwnd = IntPtr.Zero;
        private const int HotkeyId = 0x4744;
        private FileSystemWatcher _configWatcher;
        private DispatcherTimer _saveTimer;
        private DispatcherTimer _reloadTimer;
        private DispatcherTimer _ecoTimer;
        private bool _ecoActive;
        private DesktopDoubleClickHook _desktopHook;
        private string _currentDesktopId; // null = unknown (show every panel)
        private string _lastOwnHash = "";
        private bool _weHidDesktopIcons;
        private bool _exiting;

        public AppSettings Settings { get { return Config.Settings; } }

        public AppController(string configPath, bool isFirstRun)
        {
            ConfigPath = configPath;
            Config = ConfigStore.Load(configPath);
            if (Config.Settings == null) Config.Settings = new AppSettings();
            if (Config.Panels == null) Config.Panels = new List<Panel>();
            Loc = Localizer.Load(Config.Settings.Language);
            PanelsVisible = true;
            if (isFirstRun)
            {
                try { ClassifyDesktop(); } catch { }
                SaveNow();
            }
        }

        public string T(string key) { return Loc.T(key); }

        public Palette PaletteFor(Panel panel)
        {
            if (panel == null) return Theme.Create(Settings, null, null);
            return Theme.Create(Settings, panel.Color, panel.Opacity);
        }

        public void Start(bool showPeek)
        {
            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _saveTimer.Tick += delegate { _saveTimer.Stop(); SaveNow(); };
            _reloadTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _reloadTimer.Tick += delegate { _reloadTimer.Stop(); ReloadFromDiskIfChanged(); };

            CreateHotkeyWindow();
            RegisterPeekHotkey();
            CreateTray();
            RebuildPanels();
            StartConfigWatcher();
            SyncStartWithWindows();
            SyncHideDesktopIcons();
            _ecoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _ecoTimer.Tick += delegate { UpdateEcoMode(); UpdateVirtualDesktop(); };
            _ecoTimer.Start();
            SyncDesktopHook();
            UpdateVirtualDesktop();
            if (showPeek) ShowPeek();
        }

        // ---------- eco mode ----------

        /// <summary>When another app is in front, pause glass/clock and trim RAM; restore on desktop.</summary>
        private void UpdateEcoMode()
        {
            try
            {
                if (!Settings.EcoMode || _exiting) { SetEco(false); return; }
                IntPtr fg = NativeMethods.GetForegroundWindow();
                bool onDesktop = fg == IntPtr.Zero;
                if (!onDesktop)
                {
                    uint pid;
                    NativeMethods.GetWindowThreadProcessId(fg, out pid);
                    if (pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id) onDesktop = true;
                    else
                    {
                        string cls = NativeMethods.WindowClass(fg);
                        if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") onDesktop = true;
                    }
                }
                SetEco(!onDesktop);
            }
            catch { }
        }

        private void SetEco(bool eco)
        {
            if (_ecoActive == eco) return;
            _ecoActive = eco;
            foreach (PanelWindow w in _windows) { try { w.SetEcoMode(eco); } catch { } }
            try
            {
                System.Diagnostics.Process.GetCurrentProcess().PriorityClass = eco
                    ? System.Diagnostics.ProcessPriorityClass.BelowNormal
                    : System.Diagnostics.ProcessPriorityClass.Normal;
            }
            catch { }
            if (eco)
            {
                try
                {
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized);
                    NativeMethods.EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle);
                }
                catch { }
            }
        }

        // ---------- panels ----------

        public void RebuildPanels()
        {
            foreach (PanelWindow w in _windows) { try { w.CloseForRebuild(); } catch { } }
            _windows.Clear();
            foreach (Panel panel in Config.Panels)
            {
                if (panel.Tabs == null) panel.Tabs = new List<Fence>();
                if (panel.Tabs.Count == 0) panel.Tabs.Add(NewFence("files", T("fence.new")));
                ClampPanel(panel);
                PanelWindow win = new PanelWindow(this, panel);
                _windows.Add(win);
                if (PanelsVisible && DesktopFilter.IsVisibleOn(panel.Desktop, _currentDesktopId))
                    win.Show();
            }
        }

        private static void ClampPanel(Panel panel)
        {
            try
            {
                double left = SystemParameters.VirtualScreenLeft;
                double top = SystemParameters.VirtualScreenTop;
                double right = left + SystemParameters.VirtualScreenWidth;
                double bottom = top + SystemParameters.VirtualScreenHeight;
                if (panel.Width < 180) panel.Width = 180;
                if (panel.Height < 120) panel.Height = 120;
                if (panel.X < left - panel.Width + 90) panel.X = left + 24;
                if (panel.Y < top) panel.Y = top + 24;
                if (panel.X > right - 90) panel.X = right - panel.Width - 24;
                if (panel.Y > bottom - 60) panel.Y = bottom - panel.Height - 24;
            }
            catch { }
        }

        public Fence NewFence(string kind, string title)
        {
            Fence f = new Fence();
            f.Title = string.IsNullOrWhiteSpace(title) ? T("fence.new") : title;
            f.Kind = kind;
            f.Items = new List<string>();
            f.Roots = new List<string>();
            f.Rule = new SmartRule();
            f.NoteText = "";
            f.View = "icons";
            if (kind == "folder")
            {
                f.FolderPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            }
            else if (kind == "smart")
            {
                string downloads = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                f.Roots.Add(downloads);
                f.Rule.ModifiedWithinDays = 7;
                f.Rule.Recursive = true;
                f.Rule.MaxResults = 200;
            }
            else if (kind == "notes")
            {
                f.NoteText = "[ ] " + T("notes.firstTodo") + "\n";
            }
            return f;
        }

        public Panel CreatePanel(string kind)
        {
            Panel panel = new Panel();
            double offset = (Config.Panels.Count % 6) * 36;
            panel.X = SystemParameters.VirtualScreenLeft + 60 + offset;
            panel.Y = SystemParameters.VirtualScreenTop + 60 + offset;
            panel.Width = 420;
            panel.Height = 320;
            panel.ActiveTab = 0;
            panel.Tabs = new List<Fence> { NewFence(kind, DefaultTitleFor(kind)) };
            Config.Panels.Add(panel);
            SaveNow();
            RebuildPanels();
            return panel;
        }

        public string DefaultTitleFor(string kind)
        {
            if (kind == "folder") return T("kind.folder");
            if (kind == "smart") return T("kind.smart");
            if (kind == "notes") return T("kind.notes");
            if (kind == "clock") return T("kind.clock");
            if (kind == "calendar") return T("kind.calendar");
            return T("fence.new");
        }

        public void AddTab(Panel panel, string kind)
        {
            panel.Tabs.Add(NewFence(kind, DefaultTitleFor(kind)));
            panel.ActiveTab = panel.Tabs.Count - 1;
            SaveNow();
            RebuildPanels();
        }

        public void DeletePanel(Panel panel)
        {
            Config.Panels.Remove(panel);
            SaveNow();
            RebuildPanels();
        }

        public void DeleteTab(Panel panel, Fence fence)
        {
            panel.Tabs.Remove(fence);
            if (panel.Tabs.Count == 0)
            {
                Config.Panels.Remove(panel);
            }
            else if (panel.ActiveTab >= panel.Tabs.Count)
            {
                panel.ActiveTab = panel.Tabs.Count - 1;
            }
            SaveNow();
            RebuildPanels();
        }

        public void TogglePanelsVisible()
        {
            PanelsVisible = !PanelsVisible;
            ApplyPanelVisibility();
            UpdateTrayMenu();
        }

        /// <summary>Show/hide each panel by the global toggle + its virtual-desktop assignment.</summary>
        public void ApplyPanelVisibility()
        {
            foreach (PanelWindow w in _windows)
            {
                try
                {
                    bool show = PanelsVisible &&
                        DesktopFilter.IsVisibleOn(w.Panel.Desktop, _currentDesktopId);
                    if (show)
                    {
                        // Bring an assigned panel onto its desktop if the OS
                        // still has it parked on another one.
                        if (DesktopFilter.Normalize(w.Panel.Desktop) != null &&
                            _currentDesktopId != null &&
                            VirtualDesktops.IsOnCurrentDesktop(w.Hwnd) == false)
                        {
                            VirtualDesktops.MoveWindow(w.Hwnd, _currentDesktopId);
                        }
                        if (!w.IsVisible) w.Show();
                    }
                    else if (w.IsVisible)
                    {
                        w.Hide();
                    }
                }
                catch { }
            }
        }

        public string CurrentDesktopId { get { return _currentDesktopId; } }

        /// <summary>Pin a panel to the current virtual desktop, or to all of them.</summary>
        public void AssignPanelDesktop(Panel panel, bool thisDesktopOnly)
        {
            if (thisDesktopOnly)
            {
                string id = _currentDesktopId;
                if (id == null)
                {
                    foreach (PanelWindow w in _windows)
                        if (w.Panel == panel) id = VirtualDesktops.DesktopIdOf(w.Hwnd);
                }
                if (id == null) return; // unknown desktop: change nothing
                panel.Desktop = id;
            }
            else
            {
                panel.Desktop = null;
            }
            SaveNow();
            ApplyPanelVisibility();
        }

        /// <summary>
        /// Track the current virtual desktop from the foreground window.
        /// Shell windows live on every desktop, so they never update the id;
        /// when it stays unknown, all panels show (graceful fallback).
        /// </summary>
        private void UpdateVirtualDesktop()
        {
            try
            {
                if (_exiting) return;
                bool anyAssigned = false;
                foreach (Panel p in Config.Panels)
                    if (DesktopFilter.Normalize(p.Desktop) != null) anyAssigned = true;
                if (!anyAssigned && _currentDesktopId == null) return;
                IntPtr fg = NativeMethods.GetForegroundWindow();
                if (fg == IntPtr.Zero) return;
                string cls = NativeMethods.WindowClass(fg);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd") return;
                string id = VirtualDesktops.DesktopIdOf(fg);
                if (id == null) return;
                if (!string.Equals(id, _currentDesktopId, StringComparison.OrdinalIgnoreCase))
                {
                    _currentDesktopId = id;
                    ApplyPanelVisibility();
                }
            }
            catch { }
        }

        private void SyncDesktopHook()
        {
            try
            {
                if (Settings.DoubleClickDesktop && !_exiting)
                {
                    if (_desktopHook == null)
                    {
                        _desktopHook = new DesktopDoubleClickHook(delegate
                        {
                            Application.Current.Dispatcher.BeginInvoke(
                                new Action(delegate { TogglePanelsVisible(); }));
                        });
                    }
                    _desktopHook.Install();
                }
                else if (_desktopHook != null)
                {
                    _desktopHook.Dispose();
                    _desktopHook = null;
                }
            }
            catch { }
        }

        public void SetPanelsTopmost(bool topmost)
        {
            foreach (PanelWindow w in _windows)
            {
                try { w.Topmost = topmost; } catch { }
            }
        }

        public void RefreshPanelThemes()
        {
            foreach (PanelWindow w in _windows) { try { w.ApplyTheme(); } catch { } }
        }

        // ---------- peek / settings ----------

        public void ShowPeek()
        {
            IntPtr previous = NativeMethods.GetForegroundWindow();
            if (_peek == null) _peek = new PeekWindow(this);
            SetPanelsTopmost(true);
            _peek.ShowPeek(previous);
        }

        public void OnPeekClosed()
        {
            SetPanelsTopmost(false);
        }

        public void OpenSettings()
        {
            if (_settings != null)
            {
                try { _settings.Activate(); return; } catch { _settings = null; }
            }
            _settings = new SettingsWindow(this);
            _settings.Closed += delegate { _settings = null; };
            _settings.Show();
            _settings.Activate();
        }

        // ---------- settings side effects ----------

        public void ApplySettings(bool rebuildPanels)
        {
            Loc = Localizer.Load(Settings.Language);
            RegisterPeekHotkey();
            SyncStartWithWindows();
            SyncHideDesktopIcons();
            SyncDesktopHook();
            CreateTrayMenuOnly();
            SaveNow();
            if (rebuildPanels) RebuildPanels();
            else RefreshPanelThemes();
        }

        private void CreateHotkeyWindow()
        {
            _hotkeyWindow = new Window
            {
                Width = 0,
                Height = 0,
                WindowStyle = WindowStyle.None,
                ShowInTaskbar = false,
                Visibility = Visibility.Hidden
            };
            WindowInteropHelper helper = new WindowInteropHelper(_hotkeyWindow);
            _hotkeyHwnd = helper.EnsureHandle();
            HwndSource source = HwndSource.FromHwnd(_hotkeyHwnd);
            if (source != null) source.AddHook(HotkeyHook);
        }

        private IntPtr HotkeyHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                handled = true;
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate { ShowPeek(); }));
            }
            return IntPtr.Zero;
        }

        public bool RegisterPeekHotkey()
        {
            if (_hotkeyHwnd == IntPtr.Zero) return false;
            try { NativeMethods.UnregisterHotKey(_hotkeyHwnd, HotkeyId); } catch { }
            uint mods, vk;
            if (!HotkeyParser.TryParse(Settings.PeekHotkey, out mods, out vk)) return false;
            try { return NativeMethods.RegisterHotKey(_hotkeyHwnd, HotkeyId, mods, vk); }
            catch { return false; }
        }

        private void SyncStartWithWindows()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (Settings.StartWithWindows)
                    {
                        string exe = Environment.ProcessPath;
                        if (string.IsNullOrEmpty(exe))
                            exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                        key.SetValue("GlassDeck", "\"" + exe + "\"");
                    }
                    else
                    {
                        key.DeleteValue("GlassDeck", false);
                    }
                }
            }
            catch { }
        }

        private void SyncHideDesktopIcons()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", true))
                {
                    if (key == null) return;
                    if (Settings.HideDesktopIcons)
                    {
                        key.SetValue("HideIcons", 1, RegistryValueKind.DWord);
                        _weHidDesktopIcons = true;
                        RefreshShell();
                    }
                    else if (_weHidDesktopIcons)
                    {
                        key.SetValue("HideIcons", 0, RegistryValueKind.DWord);
                        _weHidDesktopIcons = false;
                        RefreshShell();
                    }
                }
            }
            catch { }
        }

        private static void RefreshShell()
        {
            try
            {
                // SHCNE_ASSOCCHANGED
                NativeMethods.SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        // ---------- persistence ----------

        public void SaveSoon()
        {
            if (_saveTimer == null) { SaveNow(); return; }
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        public void SaveNow()
        {
            try
            {
                ConfigStore.Save(ConfigPath, Config);
                _lastOwnHash = HashFile(ConfigPath);
            }
            catch { }
        }

        private static string HashFile(string path)
        {
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = File.OpenRead(path))
                {
                    byte[] hash = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder(hash.Length * 2);
                    foreach (byte b in hash) sb.Append(b.ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        private void StartConfigWatcher()
        {
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(ConfigPath));
                string file = Path.GetFileName(ConfigPath);
                if (string.IsNullOrEmpty(dir)) return;
                Directory.CreateDirectory(dir);
                _configWatcher = new FileSystemWatcher(dir, file);
                _configWatcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
                FileSystemEventHandler onChange = delegate
                {
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _reloadTimer.Stop();
                        _reloadTimer.Start();
                    }));
                };
                _configWatcher.Changed += onChange;
                _configWatcher.Created += onChange;
                _configWatcher.Renamed += delegate { onChange(null, null); };
                _configWatcher.EnableRaisingEvents = true;
            }
            catch { }
        }

        public void ReloadFromDiskIfChanged()
        {
            string hash = HashFile(ConfigPath);
            if (hash.Length == 0 || hash == _lastOwnHash) return;
            ReloadFromDisk();
        }

        public void ReloadFromDisk()
        {
            try
            {
                AppConfig fresh = ConfigStore.Load(ConfigPath);
                if (fresh == null) return;
                if (fresh.Settings == null) fresh.Settings = new AppSettings();
                if (fresh.Panels == null) fresh.Panels = new List<Panel>();
                Config = fresh;
                _lastOwnHash = HashFile(ConfigPath);
                Loc = Localizer.Load(Settings.Language);
                RegisterPeekHotkey();
                SyncStartWithWindows();
                SyncHideDesktopIcons();
                SyncDesktopHook();
                CreateTrayMenuOnly();
                RebuildPanels();
            }
            catch { }
        }

        // ---------- first run ----------

        private void ClassifyDesktop()
        {
            Dictionary<string, Fence> byTitle = new Dictionary<string, Fence>(StringComparer.OrdinalIgnoreCase);
            foreach (Panel p in Config.Panels)
            {
                if (p.Tabs == null) continue;
                foreach (Fence f in p.Tabs)
                {
                    if (f.Title != null && !byTitle.ContainsKey(f.Title)) byTitle[f.Title] = f;
                }
            }
            Fence programs = FindOrAddTab(byTitle, "Programs");
            Fence folders = FindOrAddTab(byTitle, "Folders");
            Fence documents = FindOrAddTab(byTitle, "Documents");
            Fence media = FindOrAddTab(byTitle, "Media");

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] desktops = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };
            foreach (string desktop in desktops)
            {
                if (string.IsNullOrEmpty(desktop) || !Directory.Exists(desktop)) continue;
                string[] entries;
                try { entries = Directory.GetFileSystemEntries(desktop); }
                catch { continue; }
                foreach (string path in entries)
                {
                    string name = Path.GetFileName(path);
                    if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!seen.Add(path)) continue;
                    string kind;
                    try { kind = RuleEngine.KindOf(path); } catch { kind = "file"; }
                    Fence target;
                    if (kind == "folder") target = folders;
                    else if (kind == "shortcut" || kind == "program") target = programs;
                    else if (kind == "image" || kind == "audio" || kind == "video") target = media;
                    else target = documents;
                    if (target.Items == null) target.Items = new List<string>();
                    if (!target.Items.Contains(path)) target.Items.Add(path);
                }
            }
        }

        private Fence FindOrAddTab(Dictionary<string, Fence> byTitle, string title)
        {
            Fence existing;
            if (byTitle.TryGetValue(title, out existing)) return existing;
            Fence f = NewFence("files", title);
            if (Config.Panels.Count == 0)
            {
                Panel p = new Panel { X = 40, Y = 40, Width = 420, Height = 320, Tabs = new List<Fence>() };
                Config.Panels.Add(p);
            }
            // Attach extra classification tabs to the Documents panel when present.
            Panel host = Config.Panels[Config.Panels.Count - 1];
            foreach (Panel p in Config.Panels)
            {
                if (p.Tabs == null) continue;
                foreach (Fence t in p.Tabs)
                {
                    if (string.Equals(t.Title, "Documents", StringComparison.OrdinalIgnoreCase)) host = p;
                }
            }
            if (host.Tabs == null) host.Tabs = new List<Fence>();
            host.Tabs.Add(f);
            byTitle[title] = f;
            return f;
        }

        // ---------- tray ----------

        private void CreateTray()
        {
            _trayIcon = MakeTrayIcon();
            _tray = new System.Windows.Forms.NotifyIcon();
            _tray.Icon = _trayIcon;
            _tray.Text = "GlassDeck";
            _tray.Visible = true;
            _tray.DoubleClick += delegate
            {
                Application.Current.Dispatcher.BeginInvoke(new Action(delegate { ShowPeek(); }));
            };
            CreateTrayMenuOnly();
        }

        private Drawing.Icon MakeTrayIcon()
        {
            try
            {
                // The exe carries app.ico (ApplicationIcon); reuse it in the tray.
                string exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe))
                {
                    Drawing.Icon fromExe = Drawing.Icon.ExtractAssociatedIcon(exe);
                    if (fromExe != null) return fromExe;
                }
            }
            catch { }
            try
            {
                using (Drawing.Bitmap bmp = new Drawing.Bitmap(32, 32))
                using (Drawing.Graphics g = Drawing.Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.Clear(Drawing.Color.Transparent);
                    using (Drawing.SolidBrush brush = new Drawing.SolidBrush(Drawing.Color.FromArgb(210, 124, 92, 255)))
                    using (Drawing.Pen pen = new Drawing.Pen(Drawing.Color.FromArgb(230, 255, 255, 255), 2f))
                    {
                        g.FillRectangle(brush, 3, 3, 26, 26);
                        g.DrawRectangle(pen, 3, 3, 25, 25);
                        g.DrawLine(pen, 3, 12, 28, 12);
                    }
                    return Drawing.Icon.FromHandle(bmp.GetHicon());
                }
            }
            catch
            {
                return Drawing.SystemIcons.Application;
            }
        }

        private void CreateTrayMenuOnly()
        {
            if (_tray == null) return;
            try
            {
                System.Windows.Forms.ContextMenuStrip menu = new System.Windows.Forms.ContextMenuStrip();
                menu.Items.Add(MakeTrayItem(T("tray.peek"), delegate { ShowPeek(); }));
                menu.Items.Add(MakeTrayItem(T("tray.newFence"), delegate { CreatePanel("files"); }));
                menu.Items.Add(MakeTrayItem(T("tray.settings"), delegate { OpenSettings(); }));
                menu.Items.Add(MakeTrayItem(
                    PanelsVisible ? T("tray.hide") : T("tray.show"),
                    delegate { TogglePanelsVisible(); }));
                menu.Items.Add(MakeTrayItem(T("tray.snapshot"), delegate
                {
                    string name = "snapshot-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    try { SaveNow(); SnapshotStore.Save(ConfigPath, name); } catch { }
                }));
                menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
                menu.Items.Add(MakeTrayItem(T("tray.exit"), delegate { ExitApp(); }));
                System.Windows.Forms.ContextMenuStrip old = _tray.ContextMenuStrip;
                _tray.ContextMenuStrip = menu;
                if (old != null) old.Dispose();
            }
            catch { }
        }

        private System.Windows.Forms.ToolStripMenuItem MakeTrayItem(string text, Action action)
        {
            System.Windows.Forms.ToolStripMenuItem item = new System.Windows.Forms.ToolStripMenuItem(text);
            item.Click += delegate
            {
                Application.Current.Dispatcher.BeginInvoke(action);
            };
            return item;
        }

        private void UpdateTrayMenu() { CreateTrayMenuOnly(); }

        // ---------- exit ----------

        public void ExitApp()
        {
            if (_exiting) return;
            _exiting = true;
            try { SaveNow(); } catch { }
            if (_weHidDesktopIcons)
            {
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                        @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", true))
                    {
                        if (key != null) key.SetValue("HideIcons", 0, RegistryValueKind.DWord);
                    }
                    RefreshShell();
                }
                catch { }
            }
            try { if (_hotkeyHwnd != IntPtr.Zero) NativeMethods.UnregisterHotKey(_hotkeyHwnd, HotkeyId); } catch { }
            try { if (_configWatcher != null) _configWatcher.Dispose(); } catch { }
            try { if (_desktopHook != null) _desktopHook.Dispose(); } catch { }
            try
            {
                if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            }
            catch { }
            Application.Current.Shutdown();
        }
    }
}
