using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RawAccelUpdater
{
    internal static class UpdaterDialog
    {
        private const string Title = "Raw Accel Reimagined Updater";
        private const string Heading = "Raw Accel Reimagined could not be updated.";

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBox(IntPtr owner, string text, string caption, uint type);

        internal static void ShowError(string logPath, string error)
        {
            string details = error + "\n\nLog: " + logPath;
            try
            {
                ShowThemedError(details);
            }
            catch
            {
                // A failure in the UI must not prevent the updater from logging or returning its error code.
                try { MessageBox(IntPtr.Zero, Heading + "\n\n" + details, Title, 0x10); }
                catch { }
            }
        }

        private static void ShowThemedError(string details)
        {
            Brush surface = new SolidColorBrush(Color.FromRgb(11, 22, 39));
            Brush card = new SolidColorBrush(Color.FromRgb(14, 26, 44));
            Brush border = new SolidColorBrush(Color.FromRgb(34, 51, 77));
            Brush text = new SolidColorBrush(Color.FromRgb(231, 237, 246));
            Brush error = new SolidColorBrush(Color.FromRgb(255, 91, 106));
            Brush accent = new SolidColorBrush(Color.FromRgb(21, 148, 251));

            Rect workArea = SystemParameters.WorkArea;
            Window dialog = new Window
            {
                Title = Title,
                Width = Math.Min(560, workArea.Width),
                MaxHeight = workArea.Height,
                SizeToContent = SizeToContent.Height,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Background = surface,
                Foreground = text,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14
            };
            DockPanel content = new DockPanel();
            dialog.Content = new Border { BorderBrush = border, BorderThickness = new Thickness(1), Child = content };

            Border stripe = new Border { Background = error, Height = 5 };
            DockPanel.SetDock(stripe, Dock.Top);
            content.Children.Add(stripe);

            TextBlock heading = new TextBlock
            {
                Text = Heading,
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(24, 18, 24, 14)
            };
            heading.MouseLeftButtonDown += delegate { dialog.DragMove(); };
            DockPanel.SetDock(heading, Dock.Top);
            content.Children.Add(heading);

            Button ok = new Button
            {
                Content = "OK",
                IsDefault = true,
                IsCancel = true,
                MinWidth = 88,
                Padding = new Thickness(16, 6, 16, 6),
                Margin = new Thickness(24, 14, 24, 18),
                HorizontalAlignment = HorizontalAlignment.Right,
                Background = accent,
                Foreground = new SolidColorBrush(Color.FromRgb(7, 17, 31)),
                BorderBrush = accent
            };
            DockPanel.SetDock(ok, Dock.Bottom);
            content.Children.Add(ok);

            ScrollViewer message = new ScrollViewer
            {
                MaxHeight = Math.Min(320, workArea.Height * 0.5),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap }
            };
            content.Children.Add(new Border
            {
                Background = card,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16),
                Margin = new Thickness(24, 0, 24, 0),
                Child = message
            });

            dialog.Loaded += delegate { ok.Focus(); };
            dialog.ShowDialog();
        }
    }
}
