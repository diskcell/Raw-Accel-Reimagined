using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace RawAccelModern
{
    internal static class AppDialog
    {
        internal static MessageBoxResult Show(string message, string title, MessageBoxButton buttons, MessageBoxImage image)
        {
            return Show(Application.Current == null ? null : Application.Current.MainWindow, message, title, buttons, image);
        }

        internal static MessageBoxResult Show(Window owner, string message, string title, MessageBoxButton buttons, MessageBoxImage image)
        {
            MainWindow mainWindow = owner as MainWindow;
            if (mainWindow == null && Application.Current != null) mainWindow = Application.Current.MainWindow as MainWindow;
            bool portuguese = mainWindow != null && mainWindow.IsPortugueseLanguage;
            MessageBoxResult result = MessageBoxResult.None;

            Brush surface = ResourceBrush(owner, "SurfaceBrush", "#0B1627");
            Brush card = ResourceBrush(owner, "CardBrush", "#0E1A2C");
            Brush border = ResourceBrush(owner, "BorderBrush", "#22334D");
            Brush text = ResourceBrush(owner, "TextBrush", "#E7EDF6");
            Brush muted = ResourceBrush(owner, "MutedBrush", "#93A2B8");
            Brush accent = ResourceBrush(owner, "AccentBrush", "#1594FB");
            Brush control = ResourceBrush(owner, "ControlBrush", "#111D31");

            string iconText = "i";
            Color iconColor = Color.FromRgb(21, 148, 251);
            if (image == MessageBoxImage.Question) { iconText = "?"; iconColor = Color.FromRgb(21, 148, 251); }
            else if (image == MessageBoxImage.Warning) { iconText = "!"; iconColor = Color.FromRgb(255, 188, 82); }
            else if (image == MessageBoxImage.Error) { iconText = "×"; iconColor = Color.FromRgb(255, 91, 106); }
            else if (image == MessageBoxImage.Information) { iconText = "i"; iconColor = Color.FromRgb(66, 214, 255); }

            Window dialog = new Window
            {
                Title = String.IsNullOrWhiteSpace(title) ? "Raw Accel Reimagined" : title,
                Width = 620,
                SizeToContent = SizeToContent.Height,
                MaxHeight = 680,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
                Owner = owner,
                FontFamily = new FontFamily("Segoe UI")
            };

            Border shell = new Border
            {
                Background = surface,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16),
                Margin = new Thickness(18),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 8, Opacity = 0.48, Color = Colors.Black }
            };
            dialog.Content = shell;

            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            shell.Child = layout;

            Border accentBar = new Border { Background = new SolidColorBrush(iconColor), CornerRadius = new CornerRadius(16, 16, 0, 0) };
            layout.Children.Add(accentBar);

            Grid header = new Grid { Margin = new Thickness(26, 20, 20, 14) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            Grid.SetRow(header, 1);
            layout.Children.Add(header);

            Border iconCircle = new Border
            {
                Width = 42,
                Height = 42,
                CornerRadius = new CornerRadius(21),
                Background = new SolidColorBrush(Color.FromArgb(35, iconColor.R, iconColor.G, iconColor.B)),
                BorderBrush = new SolidColorBrush(iconColor),
                BorderThickness = new Thickness(1)
            };
            iconCircle.Child = new TextBlock
            {
                Text = iconText,
                Foreground = new SolidColorBrush(iconColor),
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            header.Children.Add(iconCircle);

            TextBlock titleBlock = new TextBlock
            {
                Text = dialog.Title,
                Foreground = text,
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(titleBlock, 1);
            header.Children.Add(titleBlock);

            Button closeButton = CreateButton("×", control, muted, border, false);
            closeButton.Width = 34;
            closeButton.Height = 32;
            closeButton.Padding = new Thickness(0);
            closeButton.Click += delegate { dialog.Close(); };
            Grid.SetColumn(closeButton, 2);
            header.Children.Add(closeButton);

            Border messageCard = new Border
            {
                Background = card,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(18, 15, 18, 15),
                Margin = new Thickness(26, 0, 26, 0),
                MinHeight = 86,
                MaxHeight = 390
            };
            Grid.SetRow(messageCard, 2);
            layout.Children.Add(messageCard);
            ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            messageCard.Child = scroll;
            scroll.Content = new TextBlock
            {
                Text = message ?? String.Empty,
                Foreground = text,
                FontSize = 14,
                LineHeight = 22,
                TextWrapping = TextWrapping.Wrap
            };

            StackPanel actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(26, 18, 26, 24)
            };
            Grid.SetRow(actions, 3);
            layout.Children.Add(actions);

            if (buttons == MessageBoxButton.OK)
                actions.Children.Add(ResultButton("OK", MessageBoxResult.OK, true, dialog, delegate(MessageBoxResult value) { result = value; }, control, text, border, accent));
            else if (buttons == MessageBoxButton.OKCancel)
            {
                actions.Children.Add(ResultButton(portuguese ? "Cancelar" : "Cancel", MessageBoxResult.Cancel, false, dialog, delegate(MessageBoxResult value) { result = value; }, control, text, border, accent));
                actions.Children.Add(ResultButton("OK", MessageBoxResult.OK, true, dialog, delegate(MessageBoxResult value) { result = value; }, control, text, border, accent));
            }
            else if (buttons == MessageBoxButton.YesNo || buttons == MessageBoxButton.YesNoCancel)
            {
                if (buttons == MessageBoxButton.YesNoCancel)
                    actions.Children.Add(ResultButton(portuguese ? "Cancelar" : "Cancel", MessageBoxResult.Cancel, false, dialog, delegate(MessageBoxResult value) { result = value; }, control, text, border, accent));
                actions.Children.Add(ResultButton(portuguese ? "Não" : "No", MessageBoxResult.No, false, dialog, delegate(MessageBoxResult value) { result = value; }, control, text, border, accent));
                actions.Children.Add(ResultButton(portuguese ? "Sim" : "Yes", MessageBoxResult.Yes, true, dialog, delegate(MessageBoxResult value) { result = value; }, control, text, border, accent));
            }

            dialog.PreviewKeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.Key == Key.Escape) { args.Handled = true; dialog.Close(); }
            };
            header.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args)
            {
                if (args.LeftButton == MouseButtonState.Pressed) dialog.DragMove();
            };
            dialog.ShowDialog();
            return result;
        }

        private static Button ResultButton(string label, MessageBoxResult value, bool primary, Window dialog,
            Action<MessageBoxResult> setResult, Brush control, Brush text, Brush border, Brush accent)
        {
            Button button = CreateButton(label, primary ? accent : control, primary ? Brushes.White : text, primary ? accent : border, primary);
            button.MinWidth = 112;
            button.Height = 42;
            button.Margin = new Thickness(10, 0, 0, 0);
            button.IsDefault = primary;
            button.Click += delegate
            {
                setResult(value);
                dialog.Close();
            };
            return button;
        }

        private static Button CreateButton(string label, Brush background, Brush foreground, Brush border, bool bold)
        {
            Button button = new Button
            {
                Content = label,
                Background = background,
                Foreground = foreground,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 8, 14, 8),
                FontSize = 13,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Cursor = Cursors.Hand
            };
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            chrome.AppendChild(content);
            template.VisualTree = chrome;
            button.Template = template;
            button.MouseEnter += delegate { button.Opacity = 0.86; };
            button.MouseLeave += delegate { button.Opacity = 1.0; };
            return button;
        }

        internal static bool ShowPointEditor(Window owner, int pointIndex, int totalPoints, Point currentPoint, double sensitivity, out Point editedPoint, out bool deleteRequested)
        {
            editedPoint = currentPoint;
            deleteRequested = false;

            MainWindow mainWindow = owner as MainWindow;
            if (mainWindow == null && Application.Current != null) mainWindow = Application.Current.MainWindow as MainWindow;

            bool saved = false;
            bool deleted = false;
            double sensMultiplier = Math.Max(0.0001, sensitivity);

            Brush surface = ResourceBrush(owner, "SurfaceBrush", "#0B1627");
            Brush card = ResourceBrush(owner, "CardBrush", "#0E1A2C");
            Brush border = ResourceBrush(owner, "BorderBrush", "#22334D");
            Brush text = ResourceBrush(owner, "TextBrush", "#E7EDF6");
            Brush muted = ResourceBrush(owner, "MutedBrush", "#93A2B8");
            Brush accent = ResourceBrush(owner, "AccentBrush", "#1594FB");
            Brush control = ResourceBrush(owner, "ControlBrush", "#111D31");
            Brush danger = new SolidColorBrush(Color.FromRgb(255, 91, 106));

            Window dialog = new Window
            {
                Title = "Edit LUT Point #" + pointIndex,
                Width = 460,
                SizeToContent = SizeToContent.Height,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowInTaskbar = false,
                WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
                Owner = owner,
                FontFamily = new FontFamily("Segoe UI")
            };

            Border shell = new Border
            {
                Background = surface,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16),
                Margin = new Thickness(18),
                Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 8, Opacity = 0.48, Color = Colors.Black }
            };
            dialog.Content = shell;

            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            shell.Child = layout;

            Border accentBar = new Border { Background = accent, CornerRadius = new CornerRadius(16, 16, 0, 0) };
            layout.Children.Add(accentBar);

            Grid header = new Grid { Margin = new Thickness(24, 18, 18, 12) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
            Grid.SetRow(header, 1);
            layout.Children.Add(header);

            TextBlock titleBlock = new TextBlock
            {
                Text = "Edit LUT Point #" + pointIndex,
                Foreground = text,
                FontSize = 19,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            header.Children.Add(titleBlock);

            Button closeButton = CreateButton("×", control, muted, border, false);
            closeButton.Width = 34;
            closeButton.Height = 32;
            closeButton.Padding = new Thickness(0);
            closeButton.Click += delegate { dialog.Close(); };
            Grid.SetColumn(closeButton, 1);
            header.Children.Add(closeButton);

            Border bodyCard = new Border
            {
                Background = card,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(22, 18, 22, 18),
                Margin = new Thickness(24, 0, 24, 0)
            };
            Grid.SetRow(bodyCard, 2);
            layout.Children.Add(bodyCard);

            StackPanel formPanel = new StackPanel();
            bodyCard.Child = formPanel;

            Grid xGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            xGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            xGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });

            StackPanel xLabelPanel = new StackPanel();
            xLabelPanel.Children.Add(new TextBlock { Text = "Input Speed (X)", Foreground = text, FontSize = 14, FontWeight = FontWeights.SemiBold });
            xLabelPanel.Children.Add(new TextBlock { Text = "Unit: counts/ms (decimals allowed)", Foreground = muted, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
            xGrid.Children.Add(xLabelPanel);

            TextBox xBox = new TextBox
            {
                Text = currentPoint.X.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Height = 38,
                Background = control,
                Foreground = text,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 14,
                VerticalContentAlignment = VerticalAlignment.Center,
                IsEnabled = pointIndex > 0
            };
            Grid.SetColumn(xBox, 1);
            xGrid.Children.Add(xBox);
            formPanel.Children.Add(xGrid);

            double currentRatio = currentPoint.X == 0 ? sensMultiplier : currentPoint.Y / currentPoint.X * sensMultiplier;

            Grid yGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            yGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            yGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });

            StackPanel yLabelPanel = new StackPanel();
            yLabelPanel.Children.Add(new TextBlock { Text = "Output Ratio", Foreground = text, FontSize = 14, FontWeight = FontWeights.SemiBold });
            yLabelPanel.Children.Add(new TextBlock { Text = "e.g. 0.5 for 0.5x, 1.0 for 1.0x (allows < 0)", Foreground = muted, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
            yGrid.Children.Add(yLabelPanel);

            TextBox yBox = new TextBox
            {
                Text = currentRatio.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture),
                Height = 38,
                Background = control,
                Foreground = text,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                FontSize = 14,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(yBox, 1);
            yGrid.Children.Add(yBox);
            formPanel.Children.Add(yGrid);

            TextBlock errorBlock = new TextBlock
            {
                Foreground = danger,
                FontSize = 12,
                Margin = new Thickness(0, 4, 0, 0),
                Visibility = Visibility.Collapsed,
                TextWrapping = TextWrapping.Wrap
            };
            formPanel.Children.Add(errorBlock);

            StackPanel actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(24, 16, 24, 20)
            };
            Grid.SetRow(actions, 3);
            layout.Children.Add(actions);

            if (pointIndex > 0 && pointIndex < totalPoints - 1 && totalPoints > 2)
            {
                Button deleteBtn = CreateButton("Delete Point", control, danger, border, false);
                deleteBtn.Margin = new Thickness(0, 0, 12, 0);
                deleteBtn.Height = 40;
                deleteBtn.Click += delegate
                {
                    deleted = true;
                    dialog.Close();
                };
                actions.Children.Add(deleteBtn);
            }

            Button cancelBtn = CreateButton("Cancel", control, text, border, false);
            cancelBtn.MinWidth = 88;
            cancelBtn.Height = 40;
            cancelBtn.Margin = new Thickness(0, 0, 10, 0);
            cancelBtn.Click += delegate { dialog.Close(); };
            actions.Children.Add(cancelBtn);

            Button saveBtn = CreateButton("Save Point", accent, Brushes.White, accent, true);
            saveBtn.MinWidth = 105;
            saveBtn.Height = 40;
            saveBtn.IsDefault = true;
            Point tempPoint = currentPoint;
            saveBtn.Click += delegate
            {
                double xVal, ratioVal;
                string cleanX = (xBox.Text ?? "").Trim().Replace(',', '.');
                string cleanRatio = (yBox.Text ?? "").Trim().Replace(',', '.');
                if (!Double.TryParse(cleanX, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out xVal) || Double.IsNaN(xVal) || Double.IsInfinity(xVal))
                {
                    errorBlock.Text = "Enter a valid decimal number for X.";
                    errorBlock.Visibility = Visibility.Visible;
                    return;
                }
                if (!Double.TryParse(cleanRatio, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ratioVal) || Double.IsNaN(ratioVal) || Double.IsInfinity(ratioVal))
                {
                    errorBlock.Text = "Enter a valid decimal number for Output Ratio.";
                    errorBlock.Visibility = Visibility.Visible;
                    return;
                }
                if (xVal < 0)
                {
                    errorBlock.Text = "Input speed X cannot be negative.";
                    errorBlock.Visibility = Visibility.Visible;
                    return;
                }

                double rawY = xVal == 0 ? 0 : xVal * ratioVal / sensMultiplier;
                tempPoint = new Point(xVal, rawY);
                saved = true;
                dialog.Close();
            };
            actions.Children.Add(saveBtn);

            dialog.PreviewKeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.Key == Key.Escape) { args.Handled = true; dialog.Close(); }
            };
            header.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args)
            {
                if (args.LeftButton == MouseButtonState.Pressed) dialog.DragMove();
            };

            dialog.ShowDialog();
            editedPoint = tempPoint;
            deleteRequested = deleted;
            return saved || deleted;
        }

        private static Brush ResourceBrush(Window owner, string key, string fallback)
        {
            object resource = owner == null ? null : owner.TryFindResource(key);
            Brush brush = resource as Brush;
            return brush ?? new SolidColorBrush((Color)ColorConverter.ConvertFromString(fallback));
        }
    }
}
