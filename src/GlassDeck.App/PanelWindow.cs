using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GlassDeck.Core;
using CorePanel = GlassDeck.Core.Panel;
using Drawing = System.Drawing;

namespace GlassDeck.App
{
    internal sealed class PanelWindow : Window
    {
        private readonly AppController _controller;
        private readonly CorePanel _panel;
        private Palette _palette;

        private Border _rootBorder;
        private DockPanel _main;
        private StackPanel _tabsPanel;
        private Button _backButton;
        private Border _filterRow;
        private TextBox _filterBox;
        private Grid _body;
        private TextBlock _grip;

        private string _selectedPath;
        private Border _selectedElement;
        private string _currentFolder;
        private readonly List<string> _folderStack = new List<string>();
        private readonly List<FileSystemWatcher> _watchers = new List<FileSystemWatcher>();
        private DispatcherTimer _refreshTimer;
        private DispatcherTimer _clockTimer;
        private bool _eco;
        private TextBlock _clockTime;
        private TextBlock _clockDate;
        private bool _notesEditing;
        private int _calYear;
        private int _calMonth;
        private bool _closingForRebuild;

        private static readonly Dictionary<string, ImageSource> IconCache =
            new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public PanelWindow(AppController controller, CorePanel panel)
        {
            _controller = controller;
            _panel = panel;
            _palette = controller.PaletteFor(panel);

            Title = "GlassDeck";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            AllowsTransparency = false;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            MinWidth = 190;
            MinHeight = 44;
            Left = panel.X;
            Top = panel.Y;
            Width = Math.Max(190, panel.Width);
            Height = panel.RolledUp ? 46 : Math.Max(120, panel.Height);
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FlowDirection = Theme.DirectionFor(controller.Settings.Language);
            AllowDrop = true;

            BuildChrome();
            Rebuild();

            SourceInitialized += OnSourceInitialized;
            LocationChanged += delegate { SyncGeometry(); };
            SizeChanged += delegate { SyncGeometry(); };
            PreviewKeyDown += OnPreviewKeyDown;
            DragOver += OnDragOver;
            Drop += OnDrop;
            IsVisibleChanged += delegate { UpdateClockTimer(); };
            Closed += delegate { DisposeWatchers(); StopClock(); };
        }

        public CorePanel Panel { get { return _panel; } }

        public IntPtr Hwnd
        {
            get
            {
                try { return new WindowInteropHelper(this).Handle; }
                catch { return IntPtr.Zero; }
            }
        }

        public void CloseForRebuild()
        {
            _closingForRebuild = true;
            DisposeWatchers();
            StopClock();
            Close();
        }

        private Fence ActiveFence
        {
            get
            {
                if (_panel.Tabs == null || _panel.Tabs.Count == 0) return null;
                if (_panel.ActiveTab < 0) _panel.ActiveTab = 0;
                if (_panel.ActiveTab >= _panel.Tabs.Count) _panel.ActiveTab = _panel.Tabs.Count - 1;
                return _panel.Tabs[_panel.ActiveTab];
            }
        }

        private string T(string key) { return _controller.T(key); }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.ApplyGlass(hwnd, _palette.Dark);
            HwndSource source = HwndSource.FromHwnd(hwnd);
            if (source != null) source.AddHook(HitTestHook);
        }

        private IntPtr HitTestHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != NativeMethods.WM_NCHITTEST) return IntPtr.Zero;
            if (_controller.Settings.LockLayout || _panel.RolledUp) return IntPtr.Zero;
            try
            {
                long lp = lParam.ToInt64();
                int x = unchecked((short)(lp & 0xFFFF));
                int y = unchecked((short)((lp >> 16) & 0xFFFF));
                NativeMethods.Rect r;
                if (!NativeMethods.GetWindowRect(hwnd, out r)) return IntPtr.Zero;
                const int edge = 7;
                bool left = x < r.Left + edge;
                bool right = x >= r.Right - edge;
                bool top = y < r.Top + edge;
                bool bottom = y >= r.Bottom - edge;
                int hit = NativeMethods.HTCLIENT;
                if (top && left) hit = NativeMethods.HTTOPLEFT;
                else if (top && right) hit = NativeMethods.HTTOPRIGHT;
                else if (bottom && left) hit = NativeMethods.HTBOTTOMLEFT;
                else if (bottom && right) hit = NativeMethods.HTBOTTOMRIGHT;
                else if (left) hit = NativeMethods.HTLEFT;
                else if (right) hit = NativeMethods.HTRIGHT;
                else if (top) hit = NativeMethods.HTTOP;
                else if (bottom) hit = NativeMethods.HTBOTTOM;
                if (hit != NativeMethods.HTCLIENT)
                {
                    handled = true;
                    return new IntPtr(hit);
                }
            }
            catch { }
            return IntPtr.Zero;
        }

        private void SyncGeometry()
        {
            if (_closingForRebuild) return;
            _panel.X = Left;
            _panel.Y = Top;
            _panel.Width = Width;
            if (!_panel.RolledUp) _panel.Height = Height;
            _controller.SaveSoon();
        }

        // ---------- chrome ----------

        private void BuildChrome()
        {
            Grid grid = new Grid();
            _rootBorder = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1)
            };
            grid.Children.Add(_rootBorder);

            _main = new DockPanel { LastChildFill = true, Margin = new Thickness(2) };
            grid.Children.Add(_main);

            _grip = new TextBlock
            {
                Text = "◢",
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 4, 2),
                IsHitTestVisible = false
            };
            grid.Children.Add(_grip);
            Content = grid;
        }

        public void ApplyTheme()
        {
            _palette = _controller.PaletteFor(_panel);
            FlowDirection = Theme.DirectionFor(_controller.Settings.Language);
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero) NativeMethods.ApplyGlass(hwnd, _palette.Dark);
            }
            catch { }
            Rebuild();
        }

        public void Rebuild()
        {
            _palette = _controller.PaletteFor(_panel);
            Background = NativeMethods.IsWindows11_22H2OrLater()
                ? (Brush)Brushes.Transparent : _palette.OpaqueBackground;
            _rootBorder.Background = _palette.Background;
            _rootBorder.BorderBrush = _palette.Border;
            _grip.Foreground = _palette.Muted;
            _grip.Visibility = (_controller.Settings.LockLayout || _panel.RolledUp)
                ? Visibility.Collapsed : Visibility.Visible;
            _main.Children.Clear();
            BuildHeader();
            BuildFilterRow();
            _body = new Grid();
            _main.Children.Add(_body);
            BuildBody();
            SetupWatchers();
            UpdateClockTimer();
        }

        private Button HeaderButton(string text, string tooltip)
        {
            Button b = new Button
            {
                Content = text,
                ToolTip = tooltip,
                Foreground = _palette.Muted,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(7, 3, 7, 3),
                FontSize = 13,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center
            };
            return b;
        }

        private void BuildHeader()
        {
            DockPanel header = new DockPanel
            {
                LastChildFill = true,
                Background = Brushes.Transparent,
                Margin = new Thickness(6, 5, 6, 2)
            };
            DockPanel.SetDock(header, Dock.Top);

            _backButton = HeaderButton("←", T("fence.back"));
            _backButton.Visibility = (_currentFolder != null && _folderStack.Count > 0)
                ? Visibility.Visible : Visibility.Collapsed;
            _backButton.Click += delegate
            {
                if (_folderStack.Count == 0) return;
                _currentFolder = _folderStack[_folderStack.Count - 1];
                _folderStack.RemoveAt(_folderStack.Count - 1);
                if (_folderStack.Count == 0 && ActiveFence != null &&
                    string.Equals(_currentFolder, ActiveFence.FolderPath, StringComparison.OrdinalIgnoreCase))
                {
                    _currentFolder = null;
                }
                Rebuild();
            };
            DockPanel.SetDock(_backButton, Dock.Left);
            header.Children.Add(_backButton);

            StackPanel actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            Fence active = ActiveFence;
            bool canFilter = active != null && active.Kind != "notes" && active.Kind != "clock";
            if (canFilter)
            {
                Button filter = HeaderButton("⌕", T("fence.filter") + " (Ctrl+F)");
                filter.Click += delegate { ToggleFilter(); };
                actions.Children.Add(filter);
            }
            Button add = HeaderButton("+", T("menu.newTab"));
            add.Click += delegate
            {
                ContextMenu menu = BuildNewTabMenu();
                menu.PlacementTarget = add;
                menu.IsOpen = true;
            };
            actions.Children.Add(add);
            Button roll = HeaderButton(_panel.RolledUp ? "▾" : "▴",
                _panel.RolledUp ? T("menu.unroll") : T("menu.rollUp"));
            roll.Click += delegate { ToggleRollUp(); };
            actions.Children.Add(roll);
            Button menuBtn = HeaderButton("···", T("menu.panel"));
            menuBtn.Click += delegate
            {
                ContextMenu menu = BuildPanelMenu();
                menu.PlacementTarget = menuBtn;
                menu.IsOpen = true;
            };
            actions.Children.Add(menuBtn);
            DockPanel.SetDock(actions, Dock.Right);
            header.Children.Add(actions);

            ScrollViewer tabsScroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalAlignment = VerticalAlignment.Center
            };
            _tabsPanel = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < _panel.Tabs.Count; i++)
            {
                _tabsPanel.Children.Add(BuildTab(_panel.Tabs[i], i));
            }
            tabsScroll.Content = _tabsPanel;
            header.Children.Add(tabsScroll);

            header.MouseLeftButtonDown += OnHeaderMouseDown;
            header.ContextMenu = BuildPanelMenu();
            _main.Children.Add(header);
        }

        private Border BuildTab(Fence fence, int index)
        {
            bool isActive = index == _panel.ActiveTab;
            TextBlock label = new TextBlock
            {
                Text = fence.Title ?? "",
                FontSize = 13,
                FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = isActive ? _palette.Text : _palette.Muted,
                VerticalAlignment = VerticalAlignment.Center
            };
            Border tab = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 4, 0),
                Background = isActive ? _palette.Hover : Brushes.Transparent,
                BorderBrush = isActive ? _palette.Accent : Brushes.Transparent,
                BorderThickness = new Thickness(0, 0, 0, 2),
                Cursor = Cursors.Hand,
                Child = label,
                ToolTip = fence.Title
            };
            int captured = index;
            tab.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (e.ClickCount == 2)
                {
                    RenameFence(fence);
                    return;
                }
                if (_panel.ActiveTab != captured)
                {
                    _panel.ActiveTab = captured;
                    _currentFolder = null;
                    _folderStack.Clear();
                    _notesEditing = false;
                    _selectedPath = null;
                    _controller.SaveSoon();
                    Rebuild();
                }
            };
            ContextMenu menu = new ContextMenu();
            menu.Items.Add(Mi(T("menu.rename"), delegate { RenameFence(fence); }));
            menu.Items.Add(Mi(T("menu.deleteTab"), delegate { ConfirmDeleteTab(fence); }));
            tab.ContextMenu = menu;
            return tab;
        }

        private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleRollUp();
                e.Handled = true;
                return;
            }
            if (_controller.Settings.LockLayout) return;
            try { DragMove(); } catch { }
        }

        private void ToggleRollUp()
        {
            _panel.RolledUp = !_panel.RolledUp;
            if (_panel.RolledUp)
            {
                Height = 46;
            }
            else
            {
                Height = Math.Max(120, _panel.Height);
            }
            _controller.SaveSoon();
            Rebuild();
        }

        private void BuildFilterRow()
        {
            _filterRow = new Border
            {
                Margin = new Thickness(10, 2, 10, 4),
                CornerRadius = new CornerRadius(8),
                Background = _palette.Input,
                BorderBrush = _palette.Border,
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed
            };
            DockPanel.SetDock(_filterRow, Dock.Top);
            _filterBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = _palette.Text,
                CaretBrush = _palette.Text,
                FontSize = 13,
                Padding = new Thickness(8, 5, 8, 5)
            };
            _filterBox.TextChanged += delegate { BuildBody(); };
            _filterBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) ToggleFilter();
                else if (e.Key == Key.Enter && _selectedPath != null) OpenPath(_selectedPath);
            };
            _filterRow.Child = _filterBox;
            _main.Children.Add(_filterRow);
        }

        private void ToggleFilter()
        {
            if (_filterRow.Visibility == Visibility.Visible)
            {
                _filterRow.Visibility = Visibility.Collapsed;
                _filterBox.Text = "";
                BuildBody();
            }
            else
            {
                _filterRow.Visibility = Visibility.Visible;
                _filterBox.Focus();
            }
        }

        // ---------- body ----------

        private void BuildBody()
        {
            if (_body == null) return;
            _body.Children.Clear();
            _clockTime = null;
            _clockDate = null;
            if (_panel.RolledUp) return;
            Fence fence = ActiveFence;
            if (fence == null) return;
            if (fence.Kind == "notes") BuildNotesBody(fence);
            else if (fence.Kind == "clock") BuildClockBody();
            else if (fence.Kind == "calendar") BuildCalendarBody();
            else BuildItemsBody(fence);
        }

        private List<string> EvaluateActive(Fence fence)
        {
            try
            {
                if (fence.Kind == "folder" && _currentFolder != null)
                {
                    Fence temp = new Fence();
                    temp.Kind = "folder";
                    temp.FolderPath = _currentFolder;
                    temp.Items = new List<string>();
                    temp.Roots = new List<string>();
                    temp.Rule = new SmartRule();
                    return RuleEngine.Evaluate(temp) ?? new List<string>();
                }
                return RuleEngine.Evaluate(fence) ?? new List<string>();
            }
            catch
            {
                return new List<string>();
            }
        }

        private void BuildItemsBody(Fence fence)
        {
            List<string> paths = EvaluateActive(fence);
            string filter = _filterBox != null && _filterRow.Visibility == Visibility.Visible
                ? (_filterBox.Text ?? "").Trim() : "";
            List<string> shown = new List<string>();
            foreach (string p in paths)
            {
                if (filter.Length == 0 ||
                    Path.GetFileName(p).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    shown.Add(p);
                }
            }

            if (shown.Count == 0)
            {
                _body.Children.Add(new TextBlock
                {
                    Text = filter.Length > 0 ? T("fence.noResults") : T("fence.empty"),
                    Foreground = _palette.Muted,
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(16)
                });
                return;
            }

            ScrollViewer scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(8, 4, 8, 8)
            };
            bool listView = string.Equals(fence.View, "list", StringComparison.OrdinalIgnoreCase);
            System.Windows.Controls.Panel container;
            if (listView)
            {
                container = new StackPanel { Orientation = Orientation.Vertical };
            }
            else
            {
                container = new WrapPanel { Orientation = Orientation.Horizontal };
            }
            foreach (string path in shown)
            {
                container.Children.Add(BuildItem(fence, path, listView));
            }
            scroll.Content = container;
            _body.Children.Add(scroll);
        }

        private Border BuildItem(Fence fence, string path, bool listView)
        {
            int iconSize = Math.Max(20, Math.Min(80, _controller.Settings.IconSize));
            Image image = new Image
            {
                Source = GetIcon(path),
                Width = listView ? 20 : iconSize,
                Height = listView ? 20 : iconSize,
                Stretch = Stretch.Uniform
            };
            TextBlock label = new TextBlock
            {
                Text = DisplayName(path),
                Foreground = _palette.Text,
                FontSize = 12,
                TextAlignment = listView ? TextAlignment.Left : TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = listView ? 18 : 34,
                VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Controls.Panel content;
            if (listView)
            {
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
                image.Margin = new Thickness(2, 0, 8, 0);
                row.Children.Add(image);
                row.Children.Add(label);
                content = row;
            }
            else
            {
                StackPanel col = new StackPanel { Orientation = Orientation.Vertical };
                image.HorizontalAlignment = HorizontalAlignment.Center;
                label.Margin = new Thickness(0, 4, 0, 0);
                col.Children.Add(image);
                col.Children.Add(label);
                content = col;
            }
            Border item = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6),
                Margin = new Thickness(2),
                Width = listView ? double.NaN : iconSize + 34,
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Focusable = true,
                Tag = path,
                ToolTip = path,
                Child = content
            };
            if (listView) item.HorizontalAlignment = HorizontalAlignment.Stretch;
            if (string.Equals(path, _selectedPath, StringComparison.OrdinalIgnoreCase))
            {
                item.Background = _palette.Selected;
                _selectedElement = item;
            }
            item.MouseEnter += delegate
            {
                if (!string.Equals(path, _selectedPath, StringComparison.OrdinalIgnoreCase))
                    item.Background = _palette.Hover;
            };
            item.MouseLeave += delegate
            {
                if (!string.Equals(path, _selectedPath, StringComparison.OrdinalIgnoreCase))
                    item.Background = Brushes.Transparent;
            };
            item.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                SelectItem(item, path);
                item.Focus();
                if (e.ClickCount == 2) ActivateItem(fence, path);
                e.Handled = true;
            };
            item.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { ActivateItem(fence, path); e.Handled = true; }
                else if (e.Key == Key.Delete) { RemoveItem(fence, path); e.Handled = true; }
            };
            ContextMenu menu = new ContextMenu();
            menu.Items.Add(Mi(T("item.open"), delegate { ActivateItem(fence, path); }));
            menu.Items.Add(Mi(T("item.openLocation"), delegate { OpenLocation(path); }));
            menu.Items.Add(Mi(T("item.copyPath"), delegate
            {
                try { Clipboard.SetText(path); } catch { }
            }));
            if (fence.Kind == "files")
            {
                menu.Items.Add(new Separator());
                menu.Items.Add(Mi(T("item.remove"), delegate { RemoveItem(fence, path); }));
            }
            item.ContextMenu = menu;
            return item;
        }

        private void SelectItem(Border element, string path)
        {
            if (_selectedElement != null) _selectedElement.Background = Brushes.Transparent;
            _selectedPath = path;
            _selectedElement = element;
            element.Background = _palette.Selected;
        }

        private void ActivateItem(Fence fence, string path)
        {
            try
            {
                if (fence.Kind == "folder" && Directory.Exists(path))
                {
                    _folderStack.Add(_currentFolder ?? fence.FolderPath);
                    _currentFolder = path;
                    Rebuild();
                    return;
                }
            }
            catch { }
            OpenPath(path);
        }

        private void RemoveItem(Fence fence, string path)
        {
            if (fence.Kind != "files" || fence.Items == null) return;
            fence.Items.RemoveAll(delegate(string p)
            {
                return string.Equals(p, path, StringComparison.OrdinalIgnoreCase);
            });
            if (string.Equals(_selectedPath, path, StringComparison.OrdinalIgnoreCase))
                _selectedPath = null;
            _controller.SaveSoon();
            BuildBody();
        }

        internal static string DisplayName(string path)
        {
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name)) return path;
            string ext = Path.GetExtension(name);
            if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase))
            {
                return name.Substring(0, name.Length - ext.Length);
            }
            return name;
        }

        internal static bool OpenPath(string path)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch { return false; }
        }

        internal static void OpenLocation(string path)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe");
                psi.Arguments = "/select,\"" + path + "\"";
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }

        // ---------- notes ----------

        private void BuildNotesBody(Fence fence)
        {
            DockPanel dock = new DockPanel { Margin = new Thickness(10, 4, 10, 10) };
            Button editBtn = Dialogs.MakeButton(_palette,
                _notesEditing ? T("notes.save") : T("notes.edit"), false);
            editBtn.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(editBtn, Dock.Bottom);
            dock.Children.Add(editBtn);

            if (_notesEditing)
            {
                TextBox editor = new TextBox
                {
                    Text = fence.NoteText ?? "",
                    AcceptsReturn = true,
                    AcceptsTab = true,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Background = _palette.Input,
                    Foreground = _palette.Text,
                    CaretBrush = _palette.Text,
                    BorderBrush = _palette.Border,
                    FontSize = 13,
                    Padding = new Thickness(8)
                };
                editBtn.Click += delegate
                {
                    fence.NoteText = editor.Text;
                    _notesEditing = false;
                    _controller.SaveSoon();
                    BuildBody();
                };
                dock.Children.Add(editor);
            }
            else
            {
                editBtn.Click += delegate { _notesEditing = true; BuildBody(); };
                ScrollViewer scroll = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                };
                StackPanel lines = new StackPanel();
                string[] split = (fence.NoteText ?? "").Replace("\r\n", "\n").Split('\n');
                for (int i = 0; i < split.Length; i++)
                {
                    string line = split[i];
                    int lineIndex = i;
                    bool isTodo = line.StartsWith("[ ]") || line.StartsWith("[x]") || line.StartsWith("[X]");
                    if (isTodo)
                    {
                        bool done = line.StartsWith("[x]") || line.StartsWith("[X]");
                        CheckBox cb = new CheckBox
                        {
                            IsChecked = done,
                            Content = line.Length > 3 ? line.Substring(3).TrimStart() : "",
                            Foreground = done ? _palette.Muted : _palette.Text,
                            FontSize = 13,
                            Margin = new Thickness(0, 3, 0, 3)
                        };
                        cb.Click += delegate
                        {
                            ToggleTodoLine(fence, lineIndex, cb.IsChecked == true);
                        };
                        lines.Children.Add(cb);
                    }
                    else if (line.Trim().Length > 0)
                    {
                        lines.Children.Add(new TextBlock
                        {
                            Text = line,
                            Foreground = _palette.Text,
                            FontSize = 13,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 3, 0, 3)
                        });
                    }
                }
                if (lines.Children.Count == 0)
                {
                    lines.Children.Add(new TextBlock
                    {
                        Text = T("notes.empty"),
                        Foreground = _palette.Muted,
                        FontSize = 13
                    });
                }
                scroll.Content = lines;
                dock.Children.Add(scroll);
            }
            _body.Children.Add(dock);
        }

        private void ToggleTodoLine(Fence fence, int lineIndex, bool done)
        {
            string[] split = (fence.NoteText ?? "").Replace("\r\n", "\n").Split('\n');
            if (lineIndex < 0 || lineIndex >= split.Length) return;
            string line = split[lineIndex];
            if (line.Length >= 3)
                split[lineIndex] = (done ? "[x]" : "[ ]") + line.Substring(3);
            fence.NoteText = string.Join("\n", split);
            _controller.SaveSoon();
            BuildBody();
        }

        // ---------- clock ----------

        private void BuildClockBody()
        {
            StackPanel stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _clockTime = new TextBlock
            {
                FontSize = 52,
                FontWeight = FontWeights.Light,
                Foreground = _palette.Text,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _clockDate = new TextBlock
            {
                FontSize = 14,
                Foreground = _palette.Muted,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };
            stack.Children.Add(_clockTime);
            stack.Children.Add(_clockDate);
            _body.Children.Add(stack);
            UpdateClock();
            UpdateClockTimer();
        }

        private void UpdateClock()
        {
            if (_clockTime == null) return;
            DateTime now = DateTime.Now;
            CultureInfo culture;
            try { culture = CultureInfo.GetCultureInfo(_controller.Settings.Language); }
            catch { culture = CultureInfo.CurrentCulture; }
            _clockTime.Text = now.ToString(
                _controller.Settings.ShowClockSeconds ? "HH:mm:ss" : "HH:mm", culture);
            if (_clockDate != null)
                _clockDate.Text = now.ToString("dddd d MMMM yyyy", culture);
        }

        private void UpdateClockTimer()
        {
            Fence fence = ActiveFence;
            bool shouldRun = !_eco && IsVisible && !_panel.RolledUp && fence != null && fence.Kind == "clock";
            if (shouldRun)
            {
                if (_clockTimer == null)
                {
                    _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                    _clockTimer.Tick += delegate { UpdateClock(); };
                }
                if (!_clockTimer.IsEnabled) _clockTimer.Start();
            }
            else
            {
                StopClock();
            }
        }


        // ---------- calendar ----------

        private void BuildCalendarBody()
        {
            DateTime today = DateTime.Today;
            if (_calYear == 0) { _calYear = today.Year; _calMonth = today.Month; }
            CultureInfo culture;
            try { culture = CultureInfo.GetCultureInfo(_controller.Settings.Language); }
            catch { culture = CultureInfo.CurrentCulture; }
            DayOfWeek firstDay = culture.DateTimeFormat.FirstDayOfWeek;

            DockPanel dock = new DockPanel { Margin = new Thickness(12, 6, 12, 10) };

            // Header: <  Month Year  >   [Today]
            DockPanel header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            Button prev = Dialogs.MakeButton(_palette, "\u2039", false);
            prev.ToolTip = T("calendar.prevMonth");
            prev.Click += delegate { ShiftCalendar(-1); };
            DockPanel.SetDock(prev, Dock.Left);
            header.Children.Add(prev);
            Button next = Dialogs.MakeButton(_palette, "\u203A", false);
            next.ToolTip = T("calendar.nextMonth");
            next.Click += delegate { ShiftCalendar(1); };
            DockPanel.SetDock(next, Dock.Right);
            header.Children.Add(next);
            Button todayBtn = Dialogs.MakeButton(_palette, T("calendar.today"), false);
            todayBtn.Margin = new Thickness(6, 0, 6, 0);
            todayBtn.Click += delegate
            {
                _calYear = DateTime.Today.Year;
                _calMonth = DateTime.Today.Month;
                BuildBody();
            };
            DockPanel.SetDock(todayBtn, Dock.Right);
            header.Children.Add(todayBtn);
            TextBlock title = new TextBlock
            {
                Text = new DateTime(_calYear, _calMonth, 1).ToString("MMMM yyyy", culture),
                Foreground = _palette.Text,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            header.Children.Add(title);
            DockPanel.SetDock(header, Dock.Top);
            dock.Children.Add(header);

            List<List<CalendarDay>> weeks =
                CalendarModel.BuildMonth(_calYear, _calMonth, today, firstDay);
            Grid grid = new Grid();
            for (int c = 0; c < 7; c++)
                grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int r = 0; r < weeks.Count; r++)
                grid.RowDefinitions.Add(new RowDefinition());

            string[] dayNames = culture.DateTimeFormat.AbbreviatedDayNames;
            for (int c = 0; c < 7; c++)
            {
                DayOfWeek dow = (DayOfWeek)(((int)firstDay + c) % 7);
                TextBlock label = new TextBlock
                {
                    Text = dayNames[(int)dow],
                    Foreground = _palette.Muted,
                    FontSize = 11,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 4)
                };
                Grid.SetRow(label, 0);
                Grid.SetColumn(label, c);
                grid.Children.Add(label);
            }

            for (int r = 0; r < weeks.Count; r++)
            {
                for (int c = 0; c < 7; c++)
                {
                    CalendarDay day = weeks[r][c];
                    Border cell = new Border
                    {
                        CornerRadius = new CornerRadius(8),
                        Margin = new Thickness(2),
                        Background = day.IsToday ? _palette.Accent : Brushes.Transparent,
                        Child = new TextBlock
                        {
                            Text = day.Date.Day.ToString(culture),
                            FontSize = 13,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            Foreground = day.IsToday
                                ? Brushes.White
                                : (day.InMonth ? _palette.Text : _palette.Muted),
                            FontWeight = day.IsToday ? FontWeights.Bold : FontWeights.Normal
                        }
                    };
                    Grid.SetRow(cell, r + 1);
                    Grid.SetColumn(cell, c);
                    grid.Children.Add(cell);
                }
            }
            dock.Children.Add(grid);
            _body.Children.Add(dock);
        }

        private void ShiftCalendar(int delta)
        {
            int year, month;
            CalendarModel.AddMonths(_calYear, _calMonth, delta, out year, out month);
            _calYear = year;
            _calMonth = month;
            BuildBody();
        }

        /// <summary>Eco mode: drop Acrylic + pause clock while another app covers the desktop; restore glass on return.</summary>
        public void SetEcoMode(bool eco)
        {
            if (_eco == eco) return;
            _eco = eco;
            try
            {
                IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (eco) NativeMethods.RemoveGlass(hwnd);
                else NativeMethods.ApplyGlass(hwnd, _palette.Dark);
            }
            catch { }
            foreach (FileSystemWatcher w in _watchers)
            {
                try { w.EnableRaisingEvents = !eco; } catch { }
            }
            UpdateClockTimer();
            if (!eco) { UpdateClock(); ScheduleRefresh(); }
        }

        private void StopClock()
        {
            if (_clockTimer != null) _clockTimer.Stop();
        }

        // ---------- watchers ----------

        private void SetupWatchers()
        {
            DisposeWatchers();
            Fence fence = ActiveFence;
            if (fence == null || _panel.RolledUp) return;
            List<string> roots = new List<string>();
            bool recursive = false;
            if (fence.Kind == "folder")
            {
                string root = _currentFolder ?? fence.FolderPath;
                if (!string.IsNullOrEmpty(root)) roots.Add(root);
            }
            else if (fence.Kind == "smart" && fence.Roots != null)
            {
                roots.AddRange(fence.Roots);
                recursive = fence.Rule != null && fence.Rule.Recursive;
            }
            else return;

            foreach (string root in roots)
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    FileSystemWatcher watcher = new FileSystemWatcher(root);
                    watcher.IncludeSubdirectories = recursive;
                    watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                                           NotifyFilters.LastWrite | NotifyFilters.Size;
                    FileSystemEventHandler handler = delegate { ScheduleRefresh(); };
                    watcher.Created += handler;
                    watcher.Deleted += handler;
                    watcher.Changed += handler;
                    watcher.Renamed += delegate { ScheduleRefresh(); };
                    watcher.EnableRaisingEvents = true;
                    _watchers.Add(watcher);
                }
                catch { }
            }
        }

        private void ScheduleRefresh()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_refreshTimer == null)
                {
                    _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                    _refreshTimer.Tick += delegate
                    {
                        _refreshTimer.Stop();
                        BuildBody();
                    };
                }
                _refreshTimer.Stop();
                _refreshTimer.Start();
            }));
        }

        private void DisposeWatchers()
        {
            foreach (FileSystemWatcher w in _watchers)
            {
                try { w.EnableRaisingEvents = false; w.Dispose(); } catch { }
            }
            _watchers.Clear();
        }

        // ---------- menus ----------

        private MenuItem Mi(string header, Action action)
        {
            MenuItem item = new MenuItem { Header = header };
            item.Click += delegate { action(); };
            return item;
        }

        private ContextMenu BuildNewTabMenu()
        {
            ContextMenu menu = new ContextMenu();
            menu.Items.Add(Mi(T("kind.files"), delegate { _controller.AddTab(_panel, "files"); }));
            menu.Items.Add(Mi(T("kind.folder"), delegate { _controller.AddTab(_panel, "folder"); }));
            menu.Items.Add(Mi(T("kind.smart"), delegate { _controller.AddTab(_panel, "smart"); }));
            menu.Items.Add(Mi(T("kind.notes"), delegate { _controller.AddTab(_panel, "notes"); }));
            menu.Items.Add(Mi(T("kind.clock"), delegate { _controller.AddTab(_panel, "clock"); }));
            menu.Items.Add(Mi(T("kind.calendar"), delegate { _controller.AddTab(_panel, "calendar"); }));
            return menu;
        }

        private ContextMenu BuildPanelMenu()
        {
            ContextMenu menu = new ContextMenu();
            Fence fence = ActiveFence;

            MenuItem newTab = new MenuItem { Header = T("menu.newTab") };
            newTab.Items.Add(Mi(T("kind.files"), delegate { _controller.AddTab(_panel, "files"); }));
            newTab.Items.Add(Mi(T("kind.folder"), delegate { _controller.AddTab(_panel, "folder"); }));
            newTab.Items.Add(Mi(T("kind.smart"), delegate { _controller.AddTab(_panel, "smart"); }));
            newTab.Items.Add(Mi(T("kind.notes"), delegate { _controller.AddTab(_panel, "notes"); }));
            newTab.Items.Add(Mi(T("kind.clock"), delegate { _controller.AddTab(_panel, "clock"); }));
            newTab.Items.Add(Mi(T("kind.calendar"), delegate { _controller.AddTab(_panel, "calendar"); }));
            menu.Items.Add(newTab);

            MenuItem newPanel = new MenuItem { Header = T("menu.newPanel") };
            newPanel.Items.Add(Mi(T("kind.files"), delegate { _controller.CreatePanel("files"); }));
            newPanel.Items.Add(Mi(T("kind.folder"), delegate { _controller.CreatePanel("folder"); }));
            newPanel.Items.Add(Mi(T("kind.smart"), delegate { _controller.CreatePanel("smart"); }));
            newPanel.Items.Add(Mi(T("kind.notes"), delegate { _controller.CreatePanel("notes"); }));
            newPanel.Items.Add(Mi(T("kind.clock"), delegate { _controller.CreatePanel("clock"); }));
            newPanel.Items.Add(Mi(T("kind.calendar"), delegate { _controller.CreatePanel("calendar"); }));
            menu.Items.Add(newPanel);

            menu.Items.Add(new Separator());
            if (fence != null)
            {
                menu.Items.Add(Mi(T("menu.rename"), delegate { RenameFence(fence); }));
                if (fence.Kind != "notes" && fence.Kind != "clock" && fence.Kind != "calendar")
                {
                    MenuItem view = new MenuItem { Header = T("menu.view") };
                    MenuItem icons = Mi(T("menu.viewIcons"), delegate
                    {
                        fence.View = "icons"; _controller.SaveSoon(); BuildBody();
                    });
                    icons.IsCheckable = true;
                    icons.IsChecked = fence.View != "list";
                    MenuItem list = Mi(T("menu.viewList"), delegate
                    {
                        fence.View = "list"; _controller.SaveSoon(); BuildBody();
                    });
                    list.IsCheckable = true;
                    list.IsChecked = fence.View == "list";
                    view.Items.Add(icons);
                    view.Items.Add(list);
                    menu.Items.Add(view);
                }
                if (fence.Kind == "folder")
                {
                    menu.Items.Add(Mi(T("menu.chooseFolder"), delegate { ChooseFolder(fence); }));
                }
            }

            MenuItem color = new MenuItem { Header = T("menu.color") };
            color.Items.Add(Mi(T("color.default"), delegate
            {
                _panel.Color = null; _controller.SaveSoon(); Rebuild();
            }));
            string[][] presets = new string[][]
            {
                new string[] { "color.violet", "#7C5CFF" },
                new string[] { "color.blue", "#2F80ED" },
                new string[] { "color.teal", "#12B5A5" },
                new string[] { "color.green", "#35B558" },
                new string[] { "color.amber", "#F2A93B" },
                new string[] { "color.rose", "#E5537A" },
                new string[] { "color.graphite", "#3A4152" }
            };
            foreach (string[] preset in presets)
            {
                string hex = preset[1];
                color.Items.Add(Mi(T(preset[0]), delegate
                {
                    _panel.Color = hex; _controller.SaveSoon(); Rebuild();
                }));
            }
            menu.Items.Add(color);

            MenuItem opacity = new MenuItem { Header = T("menu.opacity") };
            opacity.Items.Add(Mi(T("color.default"), delegate
            {
                _panel.Opacity = null; _controller.SaveSoon(); Rebuild();
            }));
            double[] levels = new double[] { 0.35, 0.5, 0.65, 0.8, 0.95 };
            foreach (double level in levels)
            {
                double captured = level;
                opacity.Items.Add(Mi(((int)Math.Round(level * 100)) + "%", delegate
                {
                    _panel.Opacity = captured; _controller.SaveSoon(); Rebuild();
                }));
            }
            menu.Items.Add(opacity);

            menu.Items.Add(Mi(_panel.RolledUp ? T("menu.unroll") : T("menu.rollUp"),
                delegate { ToggleRollUp(); }));
            bool pinned = DesktopFilter.Normalize(_panel.Desktop) != null;
            MenuItem desktopThis = Mi(T("menu.desktopThis"),
                delegate { _controller.AssignPanelDesktop(_panel, true); });
            desktopThis.IsCheckable = true;
            desktopThis.IsChecked = pinned;
            menu.Items.Add(desktopThis);
            MenuItem desktopAll = Mi(T("menu.desktopAll"),
                delegate { _controller.AssignPanelDesktop(_panel, false); });
            desktopAll.IsCheckable = true;
            desktopAll.IsChecked = !pinned;
            menu.Items.Add(desktopAll);
            MenuItem lockItem = Mi(T("menu.lockLayout"), delegate
            {
                _controller.Settings.LockLayout = !_controller.Settings.LockLayout;
                _controller.SaveSoon();
                _controller.RefreshPanelThemes();
            });
            lockItem.IsCheckable = true;
            lockItem.IsChecked = _controller.Settings.LockLayout;
            menu.Items.Add(lockItem);

            menu.Items.Add(new Separator());
            if (fence != null)
                menu.Items.Add(Mi(T("menu.deleteTab"), delegate { ConfirmDeleteTab(fence); }));
            menu.Items.Add(Mi(T("menu.deletePanel"), delegate { ConfirmDeletePanel(); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(Mi(T("tray.settings"), delegate { _controller.OpenSettings(); }));
            menu.Items.Add(Mi(T("tray.hide"), delegate { _controller.TogglePanelsVisible(); }));
            menu.Items.Add(Mi(T("tray.exit"), delegate { _controller.ExitApp(); }));
            return menu;
        }

        private void RenameFence(Fence fence)
        {
            string name = Dialogs.Prompt(this, _palette, T("menu.rename"), fence.Title,
                T("common.ok"), T("common.cancel"));
            if (!string.IsNullOrWhiteSpace(name))
            {
                fence.Title = name.Trim();
                _controller.SaveSoon();
                Rebuild();
            }
        }

        private void ChooseFolder(Fence fence)
        {
            try
            {
                System.Windows.Forms.FolderBrowserDialog dialog =
                    new System.Windows.Forms.FolderBrowserDialog();
                dialog.SelectedPath = fence.FolderPath ?? "";
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    fence.FolderPath = dialog.SelectedPath;
                    fence.Title = DisplayName(dialog.SelectedPath);
                    _currentFolder = null;
                    _folderStack.Clear();
                    _controller.SaveSoon();
                    Rebuild();
                }
                dialog.Dispose();
            }
            catch { }
        }

        private void ConfirmDeleteTab(Fence fence)
        {
            if (Dialogs.Confirm(this, _palette, T("menu.deleteTab"),
                T("confirm.deleteTab"), T("common.delete"), T("common.cancel")))
            {
                _controller.DeleteTab(_panel, fence);
            }
        }

        private void ConfirmDeletePanel()
        {
            if (Dialogs.Confirm(this, _palette, T("menu.deletePanel"),
                T("confirm.deletePanel"), T("common.delete"), T("common.cancel")))
            {
                _controller.DeletePanel(_panel);
            }
        }

        // ---------- keyboard / drop ----------

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool inText = Keyboard.FocusedElement is TextBox;
            if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                Fence fence = ActiveFence;
                if (fence != null && fence.Kind != "notes" && fence.Kind != "clock")
                {
                    ToggleFilter();
                    e.Handled = true;
                }
                return;
            }
            if (inText) return;
            if (e.Key == Key.Delete && _selectedPath != null)
            {
                Fence fence = ActiveFence;
                if (fence != null) RemoveItem(fence, _selectedPath);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && _selectedPath != null)
            {
                Fence fence = ActiveFence;
                if (fence != null) ActivateItem(fence, _selectedPath);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && _filterRow.Visibility == Visibility.Visible)
            {
                ToggleFilter();
                e.Handled = true;
            }
        }

        private void OnDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
                ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            try
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length == 0) return;
                Fence fence = ActiveFence;
                if (fence == null || fence.Kind != "files")
                {
                    fence = null;
                    foreach (Fence tab in _panel.Tabs)
                    {
                        if (tab.Kind == "files") { fence = tab; break; }
                    }
                    if (fence == null)
                    {
                        fence = _controller.NewFence("files", T("fence.dropped"));
                        _panel.Tabs.Add(fence);
                    }
                    _panel.ActiveTab = _panel.Tabs.IndexOf(fence);
                }
                if (fence.Items == null) fence.Items = new List<string>();
                foreach (string file in files)
                {
                    bool exists = false;
                    foreach (string existing in fence.Items)
                    {
                        if (string.Equals(existing, file, StringComparison.OrdinalIgnoreCase))
                            exists = true;
                    }
                    if (!exists) fence.Items.Add(file);
                }
                _controller.SaveSoon();
                Rebuild();
            }
            catch { }
        }

        // ---------- icons ----------

        internal static ImageSource GetIcon(string path)
        {
            string key;
            try
            {
                if (Directory.Exists(path)) key = "folder";
                else
                {
                    string ext = Path.GetExtension(path).ToLowerInvariant();
                    key = (ext == ".lnk" || ext == ".exe" || ext == ".ico" || ext == ".url")
                        ? path : ext;
                }
            }
            catch { key = path; }
            ImageSource cached;
            lock (IconCache)
            {
                if (IconCache.TryGetValue(key, out cached)) return cached;
            }
            ImageSource source = ExtractIcon(path);
            lock (IconCache) { if (IconCache.Count > 256) IconCache.Clear(); IconCache[key] = source; }
            return source;
        }

        private static ImageSource ExtractIcon(string path)
        {
            try
            {
                using (Drawing.Icon icon = Drawing.Icon.ExtractAssociatedIcon(path))
                {
                    if (icon != null)
                    {
                        BitmapSource bmp = Imaging.CreateBitmapSourceFromHIcon(
                            icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        bmp.Freeze();
                        return bmp;
                    }
                }
            }
            catch { }
            return FallbackIcon(Directory.Exists(path));
        }

        private static ImageSource FallbackIcon(bool folder)
        {
            try
            {
                using (Drawing.Bitmap bmp = new Drawing.Bitmap(48, 48))
                using (Drawing.Graphics g = Drawing.Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.Clear(Drawing.Color.Transparent);
                    Drawing.Color fill = folder
                        ? Drawing.Color.FromArgb(255, 242, 169, 59)
                        : Drawing.Color.FromArgb(255, 124, 92, 255);
                    using (Drawing.SolidBrush brush = new Drawing.SolidBrush(fill))
                    {
                        if (folder)
                        {
                            g.FillRectangle(brush, 4, 14, 40, 26);
                            g.FillRectangle(brush, 4, 8, 18, 10);
                        }
                        else
                        {
                            g.FillRectangle(brush, 10, 4, 28, 40);
                        }
                    }
                    using (Drawing.Icon icon = Drawing.Icon.FromHandle(bmp.GetHicon()))
                    {
                        BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(
                            icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        source.Freeze();
                        return source;
                    }
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
