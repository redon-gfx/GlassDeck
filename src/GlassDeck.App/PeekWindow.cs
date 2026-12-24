using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Documents;
using System.Windows.Threading;
using GlassDeck.Core;

namespace GlassDeck.App
{
    internal sealed class PeekWindow : Window
    {
        private sealed class Result
        {
            public string Path;
            public string Title;
            public string Subtitle;
        }

        private readonly AppController _controller;
        private Palette _palette;
        private TextBox _searchBox;
        private ListBox _results;
        private TextBlock _hint;
        private DispatcherTimer _debounce;
        private IntPtr _previousForeground = IntPtr.Zero;
        private int _searchSequence;
        private string _everythingPathCache;
        private bool _closing;

        public PeekWindow(AppController controller)
        {
            _controller = controller;
            _palette = controller.PaletteFor(null);

            Title = "GlassDeck Peek";
            Width = 640;
            Height = 460;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = false;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FlowDirection = Theme.DirectionFor(controller.Settings.Language);

            BuildUi();
            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.ApplyGlass(hwnd, _palette.Dark);
            };
            Deactivated += delegate
            {
                if (IsVisible && !_closing) ClosePeek(false);
            };
            PreviewKeyDown += OnPreviewKeyDown;
        }

        private string T(string key) { return _controller.T(key); }

        private void BuildUi()
        {
            _palette = _controller.PaletteFor(null);
            Background = NativeMethods.IsWindows11_22H2OrLater()
                ? (Brush)Brushes.Transparent : _palette.OpaqueBackground;
            Border root = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = _palette.Background,
                BorderBrush = _palette.Border,
                BorderThickness = new Thickness(1)
            };
            DockPanel dock = new DockPanel { Margin = new Thickness(14) };

            Border searchBorder = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = _palette.Input,
                BorderBrush = _palette.Border,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 10)
            };
            DockPanel.SetDock(searchBorder, Dock.Top);
            _searchBox = new TextBox
            {
                FontSize = 18,
                Padding = new Thickness(12, 9, 12, 9),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = _palette.Text,
                CaretBrush = _palette.Text
            };
            _searchBox.TextChanged += delegate { ScheduleSearch(); };
            searchBorder.Child = _searchBox;
            dock.Children.Add(searchBorder);

            _hint = new TextBlock
            {
                Text = T("peek.hint"),
                Foreground = _palette.Muted,
                FontSize = 12,
                Margin = new Thickness(2, 8, 2, 0)
            };
            DockPanel.SetDock(_hint, Dock.Bottom);
            dock.Children.Add(_hint);

            _results = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = _palette.Text,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_results, ScrollBarVisibility.Disabled);
            _results.MouseDoubleClick += delegate { OpenSelected(); };
            dock.Children.Add(_results);

            root.Child = dock;
            Content = root;
        }

        public void ShowPeek(IntPtr previousForeground)
        {
            _palette = _controller.PaletteFor(null);
            Background = NativeMethods.IsWindows11_22H2OrLater()
                ? (Brush)Brushes.Transparent : _palette.OpaqueBackground;
            FlowDirection = Theme.DirectionFor(_controller.Settings.Language);
            BuildUi();
            IntPtr own = new WindowInteropHelper(this).Handle;
            if (previousForeground != IntPtr.Zero && previousForeground != own)
                _previousForeground = previousForeground;

            Rect work = SystemParameters.WorkArea;
            Left = work.Left + (work.Width - Width) / 2;
            Top = work.Top + Math.Max(40, work.Height * 0.16);

            if (!IsVisible) Show();
            Activate();
            _searchBox.Focus();
            _searchBox.SelectAll();
            RunSearch();
        }

        public void ClosePeek(bool restoreForeground)
        {
            if (_closing) return;
            _closing = true;
            try
            {
                Hide();
                _controller.OnPeekClosed();
                if (restoreForeground && _previousForeground != IntPtr.Zero)
                {
                    try { NativeMethods.SetForegroundWindow(_previousForeground); } catch { }
                }
            }
            finally
            {
                _closing = false;
            }
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                ClosePeek(true);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                OpenSelected();
                e.Handled = true;
            }
            else if (e.Key == Key.Down)
            {
                MoveSelection(1);
                e.Handled = true;
            }
            else if (e.Key == Key.Up)
            {
                MoveSelection(-1);
                e.Handled = true;
            }
        }

        private void MoveSelection(int delta)
        {
            if (_results.Items.Count == 0) return;
            int next = _results.SelectedIndex + delta;
            if (next < 0) next = 0;
            if (next >= _results.Items.Count) next = _results.Items.Count - 1;
            _results.SelectedIndex = next;
            _results.ScrollIntoView(_results.SelectedItem);
        }

        private void OpenSelected()
        {
            ListBoxItem item = _results.SelectedItem as ListBoxItem;
            Result result = item != null ? item.Tag as Result : null;
            if (result == null) return;
            bool opened = PanelWindow.OpenPath(result.Path);
            ClosePeek(!opened);
        }

        private void ScheduleSearch()
        {
            if (_debounce == null)
            {
                _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
                _debounce.Tick += delegate { _debounce.Stop(); RunSearch(); };
            }
            _debounce.Stop();
            _debounce.Start();
        }

        private void RunSearch()
        {
            string query = (_searchBox.Text ?? "").Trim();
            int sequence = ++_searchSequence;

            List<Result> fenceResults = new List<Result>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                List<SearchHit> hits = SearchService.SearchFences(_controller.Config, query, 40);
                if (hits != null)
                {
                    foreach (SearchHit hit in hits)
                    {
                        if (hit == null || string.IsNullOrEmpty(hit.Path)) continue;
                        if (!seen.Add(hit.Path)) continue;
                        fenceResults.Add(new Result
                        {
                            Path = hit.Path,
                            Title = string.IsNullOrEmpty(hit.Name)
                                ? PanelWindow.DisplayName(hit.Path) : hit.Name,
                            Subtitle = hit.FenceTitle ?? ""
                        });
                    }
                }
            }
            catch { }

            ShowResults(fenceResults, query);

            if (query.Length == 0 || !_controller.Settings.SearchWholePc) return;

            AppSettings settings = _controller.Settings;
            Task.Run(delegate
            {
                List<string> paths = new List<string>();
                try
                {
                    string esPath = settings.EverythingPath;
                    if (string.IsNullOrWhiteSpace(esPath))
                    {
                        if (_everythingPathCache == null)
                            _everythingPathCache = SearchService.FindEverything() ?? "";
                        esPath = _everythingPathCache;
                    }
                    if (!string.IsNullOrWhiteSpace(esPath))
                    {
                        paths = SearchService.SearchEverything(esPath, query, 40) ?? new List<string>();
                    }
                    if (paths.Count == 0)
                    {
                        paths = SearchService.SearchFolders(UserSearchRoots(), query, 40)
                                ?? new List<string>();
                    }
                }
                catch { }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (sequence != _searchSequence || !IsVisible) return;
                    List<Result> merged = new List<Result>(fenceResults);
                    HashSet<string> mergedSeen = new HashSet<string>(seen, StringComparer.OrdinalIgnoreCase);
                    foreach (string path in paths)
                    {
                        if (string.IsNullOrEmpty(path) || !mergedSeen.Add(path)) continue;
                        string dir = "";
                        try { dir = Path.GetDirectoryName(path) ?? ""; } catch { }
                        merged.Add(new Result
                        {
                            Path = path,
                            Title = PanelWindow.DisplayName(path),
                            Subtitle = dir
                        });
                        if (merged.Count >= 60) break;
                    }
                    merged.Sort(delegate (Result a, Result b)
                    {
                        int byScore = SearchService.Score(a.Title, a.Path, query)
                            .CompareTo(SearchService.Score(b.Title, b.Path, query));
                        if (byScore != 0) return byScore;
                        return string.Compare(a.Title, b.Title,
                            StringComparison.OrdinalIgnoreCase);
                    });
                    ShowResults(merged, query);
                }));
            });
        }

        private static List<string> UserSearchRoots()
        {
            List<string> roots = new List<string>();
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] candidates = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Path.Combine(profile, "Downloads"),
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
            };
            foreach (string c in candidates)
            {
                if (!string.IsNullOrEmpty(c) && Directory.Exists(c) && !roots.Contains(c))
                    roots.Add(c);
            }
            return roots;
        }

        /// <summary>Result title with the matched text in bold accent.</summary>
        private TextBlock HighlightedTitle(string title, string query)
        {
            TextBlock block = new TextBlock
            {
                Foreground = _palette.Text,
                FontSize = 14,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            string text = title ?? "";
            int at = string.IsNullOrEmpty(query) ? -1
                : text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                block.Text = text;
                return block;
            }
            if (at > 0) block.Inlines.Add(new Run(text.Substring(0, at)));
            block.Inlines.Add(new Run(text.Substring(at, query.Length))
            {
                FontWeight = FontWeights.Bold,
                Foreground = _palette.Accent
            });
            if (at + query.Length < text.Length)
                block.Inlines.Add(new Run(text.Substring(at + query.Length)));
            return block;
        }

        private void ShowResults(List<Result> results, string query)
        {
            _results.Items.Clear();
            foreach (Result result in results)
            {
                StackPanel row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(6, 5, 6, 5)
                };
                Image icon = new Image
                {
                    Source = PanelWindow.GetIcon(result.Path),
                    Width = 28,
                    Height = 28,
                    Margin = new Thickness(0, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                StackPanel texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                texts.Children.Add(HighlightedTitle(result.Title, query));
                if (!string.IsNullOrEmpty(result.Subtitle))
                {
                    texts.Children.Add(new TextBlock
                    {
                        Text = result.Subtitle,
                        Foreground = _palette.Muted,
                        FontSize = 11,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }
                row.Children.Add(icon);
                row.Children.Add(texts);
                ListBoxItem item = new ListBoxItem
                {
                    Content = row,
                    Tag = result,
                    ToolTip = result.Path,
                    Padding = new Thickness(2)
                };
                _results.Items.Add(item);
            }
            if (_results.Items.Count > 0) _results.SelectedIndex = 0;
            _hint.Text = results.Count == 0 && query.Length > 0
                ? T("peek.noResults")
                : T("peek.hint");
        }
    }
}
