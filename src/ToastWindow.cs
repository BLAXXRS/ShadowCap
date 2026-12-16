using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ShadowCap
{
    public class ToastWindow : Window
    {
        private readonly Border _accentBar;
        private readonly TextBlock _titleText;
        private readonly TextBlock _subText;
        private readonly DispatcherTimer _hideTimer;

        public ToastWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            IsHitTestVisible = false;

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _accentBar = new Border
            {
                Background = Theme.NvGreenBright,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 2, 10, 2)
            };
            Grid.SetColumn(_accentBar, 0);

            StackPanel textStack = new StackPanel();
            _titleText = Theme.MakeLabel("ShadowCap", 13, FontWeights.Bold, Theme.TextPrimary);
            _subText = Theme.MakeLabel("", 11.5, FontWeights.Normal, Theme.TextSecondary);
            _subText.Margin = new Thickness(0, 2, 0, 0);
            textStack.Children.Add(_titleText);
            textStack.Children.Add(_subText);
            Grid.SetColumn(textStack, 1);

            grid.Children.Add(_accentBar);
            grid.Children.Add(textStack);

            Border card = new Border
            {
                Background = Theme.BrushFromHex("#EB11151D"),
                BorderBrush = Theme.BorderBright,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 16, 10),
                MinWidth = 240,
                MaxWidth = 380,
                Child = grid
            };
            Content = card;

            _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.8) };
            _hideTimer.Tick += delegate
            {
                _hideTimer.Stop();
                Hide();
            };

            SourceInitialized += delegate
            {
                NativeInterop.MakeHudWindow(this, true);
            };
        }

        public void ShowNotification(string title, string subtitle, Brush accent, bool excludeFromCapture)
        {
            _titleText.Text = title;
            _subText.Text = subtitle ?? "";
            _subText.Visibility = string.IsNullOrEmpty(subtitle) ? Visibility.Collapsed : Visibility.Visible;
            _accentBar.Background = accent ?? Theme.NvGreenBright;

            _hideTimer.Stop();
            if (!IsVisible) Show();
            NativeInterop.SetExcludeFromCapture(this, excludeFromCapture);

            UpdateLayout();
            Rect area = SystemParameters.WorkArea;
            double w = ActualWidth > 0 ? ActualWidth : 280;
            Left = area.Right - w - 20;
            Top = area.Top + 60;

            _hideTimer.Start();
        }
    }
}
