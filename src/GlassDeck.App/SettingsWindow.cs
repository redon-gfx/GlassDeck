using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GlassDeck.Core;
using Microsoft.Win32;

namespace GlassDeck.App
{
    internal sealed class SettingsWindow : Window
    {
        private readonly AppController _controller;
        private Palette _palette;
        private bool _loading;
        private TextBlock _status;
        private ListBox _snapshotList;

        public SettingsWindow(AppController controller)
        {
            _controller = controller;
            _palette = controller.PaletteFor(null);
            Title = "GlassDeck — " + controller.T("settings.title");
            Width = 580;
            Height = 760;
            MinWidth = 480;
            MinHeight = 520;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            AllowsTransparency = false;
            Background = Brushes.Transparent;
            ShowInTaskbar = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            FlowDirection = Theme.DirectionFor(controller.Settings.Language);
            BuildUi();
            SourceInitialized += delegate
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                NativeMethods.ApplyGlass(hwnd, _palette.Dark);
            };
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) Close();
            };
        }

        private string T(string key) { return _controller.T(key); }
        private AppSettings Settings { get { return _controller.Settings; } }

        private void BuildUi()
        {
            _loading = true;
            _palette = _controller.PaletteFor(null);
            Background = NativeMethods.IsWindows11_22H2OrLater()
                ? (Brush)Brushes.Transparent : _palette.OpaqueBackground;
            FlowDirection = Theme.DirectionFor(Settings.Language);
            Title = "GlassDeck — " + T("settings.title");

            Border root = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = _palette.Background,
                BorderBrush = _palette.Border,
                BorderThickness = new Thickness(1)
            };
            DockPanel dock = new DockPanel { Margin = new Thickness(20, 14, 20, 16) };

            DockPanel header = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(header, Dock.Top);
            Button close = new Button
            {
                Content = "✕",
                Foreground = _palette.Muted,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontSize = 15,
                Padding = new Thickness(8, 2, 8, 2),
                Cursor = Cursors.Hand
            };
            close.Click += delegate { Close(); };
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            header.Children.Add(new TextBlock
            {
                Text = T("settings.title"),
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = _palette.Text,
                VerticalAlignment = VerticalAlignment.Center
            });
            header.MouseLeftButtonDown += delegate
            {
                try { DragMove(); } catch { }
            };
            dock.Children.Add(header);

            _status = new TextBlock
            {
                Foreground = _palette.Muted,
                FontSize = 12,
                Margin = new Thickness(0, 8, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            DockPanel.SetDock(_status, Dock.Bottom);
            dock.Children.Add(_status);

            ScrollViewer scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            StackPanel form = new StackPanel();
            scroll.Content = form;
            dock.Children.Add(scroll);
            root.Child = dock;
            Content = root;

            BuildAppearance(form);
            BuildBehaviour(form);
            BuildSearch(form);
            BuildData(form);

            _loading = false;
        }

        // ---------- helpers ----------

        private TextBlock Section(string key)
        {
            return new TextBlock
            {
                Text = T(key),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = _palette.Text,
                Margin = new Thickness(0, 18, 0, 8)
            };
        }

        private void AddRow(StackPanel form, string labelKey, UIElement control)
        {
            Grid grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock label = new TextBlock
            {
                Text = T(labelKey),
                Foreground = _palette.Text,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 12, 0)
            };
            Grid.SetColumn(label, 0);
            Grid.SetColumn(control, 1);
            grid.Children.Add(label);
            grid.Children.Add(control);
            form.Children.Add(grid);
        }

        private TextBox MakeTextBox(string text)
        {
            return new TextBox
            {
                Text = text ?? "",
                FontSize = 13,
                Padding = new Thickness(8, 6, 8, 6),
                Background = _palette.Input,
                Foreground = _palette.Text,
                CaretBrush = _palette.Text,
                BorderBrush = _palette.Border,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private ComboBox MakeCombo()
        {
            return new ComboBox
            {
                FontSize = 13,
                Padding = new Thickness(8, 5, 8, 5),
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private CheckBox MakeCheck(string labelKey, bool value, Action<bool> onChange)
        {
            CheckBox cb = new CheckBox
            {
                Content = T(labelKey),
                IsChecked = value,
                Foreground = _palette.Text,
                FontSize = 13,
                Margin = new Thickness(0, 5, 0, 5)
            };
            cb.Click += delegate
            {
                if (_loading) return;
                onChange(cb.IsChecked == true);
            };
            return cb;
        }

        private Button MakeButton(string labelKey, Action action, bool primary)
        {
            Button b = Dialogs.MakeButton(_palette, T(labelKey), primary);
            b.Margin = new Thickness(0, 0, 8, 0);
            b.Click += delegate { action(); };
            return b;
        }

        private void SetStatus(string text)
        {
            if (_status != null) _status.Text = text ?? "";
        }

        private void RebuildSoon()
        {
            Dispatcher.BeginInvoke(new Action(delegate { BuildUi(); }));
        }

        // ---------- sections ----------

        private void BuildAppearance(StackPanel form)
        {
            form.Children.Add(Section("settings.appearance"));

            ComboBox theme = MakeCombo();
            theme.Items.Add(new ComboBoxItem { Content = T("settings.themeSystem"), Tag = "system" });
            theme.Items.Add(new ComboBoxItem { Content = T("settings.themeDark"), Tag = "dark" });
            theme.Items.Add(new ComboBoxItem { Content = T("settings.themeLight"), Tag = "light" });
            SelectCombo(theme, Settings.Theme);
            theme.SelectionChanged += delegate
            {
                if (_loading) return;
                ComboBoxItem item = theme.SelectedItem as ComboBoxItem;
                if (item == null) return;
                Settings.Theme = (string)item.Tag;
                _controller.ApplySettings(true);
                RebuildSoon();
            };
            AddRow(form, "settings.theme", theme);

            ComboBox language = MakeCombo();
            Dictionary<string, string> names = new Dictionary<string, string>
            {
                { "en", "English" }, { "fr", "Français" }, { "ar", "العربية" },
                { "es", "Español" }, { "de", "Deutsch" }, { "pt", "Português" },
                { "it", "Italiano" }, { "ja", "日本語" }, { "zh", "中文" }
            };
            string[] available = Localizer.AvailableLanguages;
            if (available == null || available.Length == 0) available = new string[] { "en" };
            foreach (string code in available)
            {
                string display;
                if (!names.TryGetValue(code, out display)) display = code;
                language.Items.Add(new ComboBoxItem { Content = display, Tag = code });
            }
            SelectCombo(language, Settings.Language);
            language.SelectionChanged += delegate
            {
                if (_loading) return;
                ComboBoxItem item = language.SelectedItem as ComboBoxItem;
                if (item == null) return;
                Settings.Language = (string)item.Tag;
                _controller.ApplySettings(true);
                RebuildSoon();
            };
            AddRow(form, "settings.language", language);

            StackPanel opacityPanel = new StackPanel { Orientation = Orientation.Horizontal };
            Slider opacity = new Slider
            {
                Minimum = 0.2,
                Maximum = 1.0,
                Value = Settings.Opacity,
                Width = 220,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock opacityValue = new TextBlock
            {
                Text = ((int)Math.Round(Settings.Opacity * 100)) + "%",
                Foreground = _palette.Muted,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            opacity.ValueChanged += delegate
            {
                opacityValue.Text = ((int)Math.Round(opacity.Value * 100)) + "%";
                if (_loading) return;
                Settings.Opacity = Math.Round(opacity.Value, 2);
                _controller.RefreshPanelThemes();
                _controller.SaveSoon();
            };
            opacityPanel.Children.Add(opacity);
            opacityPanel.Children.Add(opacityValue);
            AddRow(form, "settings.opacity", opacityPanel);

            StackPanel iconPanel = new StackPanel { Orientation = Orientation.Horizontal };
            Slider iconSize = new Slider
            {
                Minimum = 24,
                Maximum = 72,
                Value = Settings.IconSize,
                Width = 220,
                TickFrequency = 4,
                IsSnapToTickEnabled = true,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock iconValue = new TextBlock
            {
                Text = Settings.IconSize + " px",
                Foreground = _palette.Muted,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            iconSize.ValueChanged += delegate
            {
                iconValue.Text = ((int)iconSize.Value) + " px";
                if (_loading) return;
                Settings.IconSize = (int)iconSize.Value;
                _controller.RefreshPanelThemes();
                _controller.SaveSoon();
            };
            iconPanel.Children.Add(iconSize);
            iconPanel.Children.Add(iconValue);
            AddRow(form, "settings.iconSize", iconPanel);

            StackPanel accentPanel = new StackPanel { Orientation = Orientation.Horizontal };
            TextBox accentBox = MakeTextBox(Settings.Accent);
            accentBox.Width = 110;
            accentPanel.Children.Add(accentBox);
            Button accentApply = MakeButton("common.apply", delegate
            {
                Color parsed;
                if (Theme.TryParseColor(accentBox.Text, out parsed))
                {
                    Settings.Accent = accentBox.Text.Trim();
                    _controller.ApplySettings(false);
                    SetStatus("");
                }
                else
                {
                    SetStatus(T("settings.accentInvalid"));
                }
            }, false);
            accentApply.Margin = new Thickness(8, 0, 8, 0);
            accentPanel.Children.Add(accentApply);
            string[] swatches = new string[]
                { "#7C5CFF", "#2F80ED", "#12B5A5", "#35B558", "#F2A93B", "#E5537A" };
            foreach (string hex in swatches)
            {
                string captured = hex;
                Color c;
                Theme.TryParseColor(hex, out c);
                Button swatch = new Button
                {
                    Width = 22,
                    Height = 22,
                    Margin = new Thickness(2, 0, 2, 0),
                    Background = new SolidColorBrush(c),
                    BorderBrush = _palette.Border,
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                    ToolTip = hex
                };
                swatch.Click += delegate
                {
                    Settings.Accent = captured;
                    accentBox.Text = captured;
                    _controller.ApplySettings(false);
                };
                accentPanel.Children.Add(swatch);
            }
            AddRow(form, "settings.accent", accentPanel);
        }

        private void BuildBehaviour(StackPanel form)
        {
            form.Children.Add(Section("settings.behaviour"));

            StackPanel hotkeyPanel = new StackPanel { Orientation = Orientation.Horizontal };
            TextBox hotkeyBox = MakeTextBox(Settings.PeekHotkey);
            hotkeyBox.Width = 180;
            hotkeyPanel.Children.Add(hotkeyBox);
            Button hotkeyApply = MakeButton("common.apply", delegate
            {
                uint mods, vk;
                if (!HotkeyParser.TryParse(hotkeyBox.Text, out mods, out vk))
                {
                    SetStatus(T("settings.hotkeyInvalid"));
                    return;
                }
                Settings.PeekHotkey = hotkeyBox.Text.Trim();
                bool ok = _controller.RegisterPeekHotkey();
                _controller.SaveNow();
                SetStatus(ok ? T("settings.hotkeyOk") : T("settings.hotkeyTaken"));
            }, false);
            hotkeyApply.Margin = new Thickness(8, 0, 0, 0);
            hotkeyPanel.Children.Add(hotkeyApply);
            AddRow(form, "settings.peekHotkey", hotkeyPanel);

            form.Children.Add(MakeCheck("settings.startWithWindows", Settings.StartWithWindows,
                delegate(bool v) { Settings.StartWithWindows = v; _controller.ApplySettings(false); }));
            form.Children.Add(MakeCheck("settings.hideDesktopIcons", Settings.HideDesktopIcons,
                delegate(bool v) { Settings.HideDesktopIcons = v; _controller.ApplySettings(false); }));
            form.Children.Add(MakeCheck("settings.lockLayout", Settings.LockLayout,
                delegate(bool v) { Settings.LockLayout = v; _controller.ApplySettings(true); }));
            form.Children.Add(MakeCheck("settings.showClockSeconds", Settings.ShowClockSeconds,
                delegate(bool v) { Settings.ShowClockSeconds = v; _controller.ApplySettings(true); }));
            form.Children.Add(MakeCheck("settings.doubleClickDesktop", Settings.DoubleClickDesktop,
                delegate(bool v) { Settings.DoubleClickDesktop = v; _controller.ApplySettings(false); }));
            form.Children.Add(MakeCheck("settings.ecoMode", Settings.EcoMode,
                delegate(bool v) { Settings.EcoMode = v; _controller.ApplySettings(false); }));
        }

        private void BuildSearch(StackPanel form)
        {
            form.Children.Add(Section("settings.search"));
            form.Children.Add(MakeCheck("settings.searchWholePc", Settings.SearchWholePc,
                delegate(bool v) { Settings.SearchWholePc = v; _controller.ApplySettings(false); }));

            StackPanel pathPanel = new StackPanel { Orientation = Orientation.Horizontal };
            TextBox pathBox = MakeTextBox(Settings.EverythingPath);
            pathBox.Width = 200;
            pathBox.LostFocus += delegate
            {
                if (_loading) return;
                Settings.EverythingPath = pathBox.Text.Trim();
                _controller.SaveSoon();
            };
            pathPanel.Children.Add(pathBox);
            Button browse = MakeButton("common.browse", delegate
            {
                try
                {
                    OpenFileDialog dialog = new OpenFileDialog();
                    dialog.Filter = "es.exe|es.exe|*.exe|*.exe";
                    if (dialog.ShowDialog(this) == true)
                    {
                        pathBox.Text = dialog.FileName;
                        Settings.EverythingPath = dialog.FileName;
                        _controller.SaveNow();
                    }
                }
                catch { }
            }, false);
            browse.Margin = new Thickness(8, 0, 8, 0);
            pathPanel.Children.Add(browse);
            pathPanel.Children.Add(MakeButton("settings.everythingDetect", delegate
            {
                string found = "";
                try { found = SearchService.FindEverything() ?? ""; } catch { }
                if (found.Length > 0)
                {
                    pathBox.Text = found;
                    Settings.EverythingPath = found;
                    _controller.SaveNow();
                    SetStatus(T("settings.everythingFound"));
                }
                else
                {
                    SetStatus(T("settings.everythingNotFound"));
                }
            }, false));
            AddRow(form, "settings.everythingPath", pathPanel);
            form.Children.Add(new TextBlock
            {
                Text = T("settings.searchHint"),
                Foreground = _palette.Muted,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
        }

        private void BuildData(StackPanel form)
        {
            form.Children.Add(Section("settings.data"));

            StackPanel ioPanel = new StackPanel { Orientation = Orientation.Horizontal };
            ioPanel.Children.Add(MakeButton("settings.export", ExportConfig, false));
            ioPanel.Children.Add(MakeButton("settings.import", ImportConfig, false));
            AddRow(form, "settings.configFile", ioPanel);

            TextBox pathLabel = MakeTextBox(_controller.ConfigPath);
            pathLabel.IsReadOnly = true;
            AddRow(form, "settings.configPath", pathLabel);

            _snapshotList = new ListBox
            {
                Height = 110,
                Background = _palette.Input,
                Foreground = _palette.Text,
                BorderBrush = _palette.Border,
                FontSize = 13
            };
            RefreshSnapshots();
            AddRow(form, "settings.snapshots", _snapshotList);

            StackPanel snapButtons = new StackPanel { Orientation = Orientation.Horizontal };
            snapButtons.Children.Add(MakeButton("settings.snapshotSave", delegate
            {
                string name = Dialogs.Prompt(this, _palette, T("settings.snapshotSave"),
                    "snapshot-" + DateTime.Now.ToString("yyyyMMdd-HHmm"),
                    T("common.ok"), T("common.cancel"));
                if (string.IsNullOrWhiteSpace(name)) return;
                try
                {
                    _controller.SaveNow();
                    SnapshotStore.Save(_controller.ConfigPath, name.Trim());
                    RefreshSnapshots();
                    SetStatus(T("settings.snapshotSaved"));
                }
                catch (Exception ex) { SetStatus(ex.Message); }
            }, false));
            snapButtons.Children.Add(MakeButton("settings.snapshotRestore", delegate
            {
                string name = _snapshotList.SelectedItem as string;
                if (name == null) return;
                if (!Dialogs.Confirm(this, _palette, T("settings.snapshotRestore"),
                    T("confirm.snapshotRestore"), T("common.ok"), T("common.cancel"))) return;
                try
                {
                    SnapshotStore.Restore(_controller.ConfigPath, name);
                    _controller.ReloadFromDisk();
                    RebuildSoon();
                }
                catch (Exception ex) { SetStatus(ex.Message); }
            }, false));
            snapButtons.Children.Add(MakeButton("common.delete", delegate
            {
                string name = _snapshotList.SelectedItem as string;
                if (name == null) return;
                try
                {
                    SnapshotStore.Delete(_controller.ConfigPath, name);
                    RefreshSnapshots();
                }
                catch (Exception ex) { SetStatus(ex.Message); }
            }, false));
            AddRow(form, "", snapButtons);
        }

        private void RefreshSnapshots()
        {
            if (_snapshotList == null) return;
            _snapshotList.Items.Clear();
            try
            {
                List<string> names = SnapshotStore.List(_controller.ConfigPath);
                if (names != null)
                {
                    foreach (string name in names) _snapshotList.Items.Add(name);
                }
            }
            catch { }
        }

        private void ExportConfig()
        {
            try
            {
                SaveFileDialog dialog = new SaveFileDialog();
                dialog.Filter = "JSON|*.json";
                dialog.FileName = "glassdeck-config.json";
                if (dialog.ShowDialog(this) != true) return;
                _controller.SaveNow();
                File.Copy(_controller.ConfigPath, dialog.FileName, true);
                SetStatus(T("settings.exported"));
            }
            catch (Exception ex) { SetStatus(ex.Message); }
        }

        private void ImportConfig()
        {
            try
            {
                OpenFileDialog dialog = new OpenFileDialog();
                dialog.Filter = "JSON|*.json";
                if (dialog.ShowDialog(this) != true) return;
                // Validate before touching the live config (do not use
                // ConfigStore.Load here: it rewrites corrupt files).
                string json = File.ReadAllText(dialog.FileName);
                using (System.Text.Json.JsonDocument doc =
                    System.Text.Json.JsonDocument.Parse(json))
                {
                    System.Text.Json.JsonElement rootEl = doc.RootElement;
                    System.Text.Json.JsonElement ignored;
                    if (rootEl.ValueKind != System.Text.Json.JsonValueKind.Object ||
                        !rootEl.TryGetProperty("panels", out ignored) ||
                        !rootEl.TryGetProperty("settings", out ignored))
                    {
                        SetStatus(T("settings.importInvalid"));
                        return;
                    }
                }
                try { SnapshotStore.Save(_controller.ConfigPath, "before-import"); } catch { }
                File.Copy(dialog.FileName, _controller.ConfigPath, true);
                _controller.ReloadFromDisk();
                SetStatus(T("settings.imported"));
                RebuildSoon();
            }
            catch (Exception ex) { SetStatus(ex.Message); }
        }

        private static void SelectCombo(ComboBox combo, string tag)
        {
            foreach (object obj in combo.Items)
            {
                ComboBoxItem item = obj as ComboBoxItem;
                if (item != null && string.Equals((string)item.Tag, tag,
                    StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }
    }
}
