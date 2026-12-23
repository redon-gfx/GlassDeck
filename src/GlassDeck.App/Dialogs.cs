using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GlassDeck.App
{
    internal static class Dialogs
    {
        /// <summary>Small modal text prompt. Returns null when cancelled.</summary>
        public static string Prompt(Window owner, Palette palette, string title, string initial,
            string okText, string cancelText)
        {
            Window w = MakeWindow(owner, palette, title, 360, 150);
            StackPanel root = new StackPanel { Margin = new Thickness(16) };
            TextBlock label = new TextBlock
            {
                Text = title,
                Foreground = palette.Text,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            };
            TextBox box = new TextBox
            {
                Text = initial ?? "",
                FontSize = 13,
                Padding = new Thickness(8, 6, 8, 6),
                Background = palette.Input,
                Foreground = palette.Text,
                BorderBrush = palette.Border,
                CaretBrush = palette.Text
            };
            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };
            string result = null;
            Button ok = MakeButton(palette, okText, true);
            Button cancel = MakeButton(palette, cancelText, false);
            ok.Click += delegate { result = box.Text; w.DialogResult = true; };
            cancel.Click += delegate { w.DialogResult = false; };
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            root.Children.Add(label);
            root.Children.Add(box);
            root.Children.Add(buttons);
            w.Content = Wrap(palette, root);
            w.Loaded += delegate { box.Focus(); box.SelectAll(); };
            box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { result = box.Text; w.DialogResult = true; }
            };
            bool? shown = w.ShowDialog();
            return shown == true ? result : null;
        }

        public static bool Confirm(Window owner, Palette palette, string title, string message,
            string okText, string cancelText)
        {
            Window w = MakeWindow(owner, palette, title, 380, 170);
            StackPanel root = new StackPanel { Margin = new Thickness(16) };
            root.Children.Add(new TextBlock
            {
                Text = message,
                Foreground = palette.Text,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap
            });
            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };
            Button ok = MakeButton(palette, okText, true);
            Button cancel = MakeButton(palette, cancelText, false);
            ok.Click += delegate { w.DialogResult = true; };
            cancel.Click += delegate { w.DialogResult = false; };
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            root.Children.Add(buttons);
            w.Content = Wrap(palette, root);
            return w.ShowDialog() == true;
        }

        public static void Info(Window owner, Palette palette, string title, string message, string okText)
        {
            Confirm(owner, palette, title, message, okText, okText);
        }

        private static Window MakeWindow(Window owner, Palette palette, string title, double width, double height)
        {
            Window w = new Window
            {
                Title = title,
                Width = width,
                Height = height,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                WindowStartupLocation = owner != null
                    ? WindowStartupLocation.CenterOwner
                    : WindowStartupLocation.CenterScreen,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI")
            };
            if (owner != null) w.Owner = owner;
            w.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) w.DialogResult = false;
            };
            return w;
        }

        private static Border Wrap(Palette palette, UIElement child)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = palette.Background,
                BorderBrush = palette.Border,
                BorderThickness = new Thickness(1),
                Child = child
            };
        }

        internal static Button MakeButton(Palette palette, string text, bool primary)
        {
            Button b = new Button
            {
                Content = text,
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(8, 0, 0, 0),
                FontSize = 13,
                Cursor = Cursors.Hand,
                Foreground = primary ? Brushes.White : palette.Text,
                Background = primary ? palette.Accent : palette.Hover,
                BorderBrush = palette.Border,
                BorderThickness = new Thickness(1)
            };
            return b;
        }
    }
}
