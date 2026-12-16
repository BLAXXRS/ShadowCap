using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ShadowCap
{
    public class HudIndicatorWindow : Window
    {
        private readonly Border _pill;
        private readonly Ellipse _replayDot;
        private readonly TextBlock _replayText;
        private readonly StackPanel _replayPanel;

        private readonly Ellipse _recDot;
        private readonly TextBlock _recText;
        private readonly StackPanel _recPanel;

        private readonly TextBlock _micMutedBadge;
        private bool _pulseState;

        public HudIndicatorWindow()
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

            StackPanel root = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _replayPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            _replayDot = new Ellipse { Width = 9, Height = 9, Fill = Theme.NvGreenBright, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            _replayText = Theme.MakeLabel("REPLAY", 11.5, FontWeights.Bold, Theme.TextPrimary);
            _replayPanel.Children.Add(_replayDot);
            _replayPanel.Children.Add(_replayText);

            _recPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            _recDot = new Ellipse { Width = 9, Height = 9, Fill = Theme.RecRed, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            _recText = Theme.MakeLabel("REC 00:00", 11.5, FontWeights.Bold, Theme.TextPrimary);
            _recPanel.Children.Add(_recDot);
            _recPanel.Children.Add(_recText);

            _micMutedBadge = Theme.MakeLabel("MIC OFF", 10.5, FontWeights.SemiBold, Theme.AmberWarn);
            _micMutedBadge.Visibility = Visibility.Collapsed;

            root.Children.Add(_replayPanel);
            root.Children.Add(_recPanel);
            root.Children.Add(_micMutedBadge);

            _pill = new Border
            {
                Background = Theme.BrushFromHex("#CC0E1117"),
                BorderBrush = Theme.BrushFromHex("#FF2D3545"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(11, 6, 11, 6),
                Child = root
            };

            Content = _pill;

            SourceInitialized += delegate
            {
                NativeInterop.MakeHudWindow(this, true);
            };
        }

        public void UpdateStatus(AppConfig cfg, bool isRecording, TimeSpan recElapsed, bool isReplay)
        {
            if (cfg.HudPosition == (int)HudPosition.Hidden || (!isRecording && !isReplay))
            {
                if (IsVisible) Hide();
                return;
            }

            _replayPanel.Visibility = isReplay ? Visibility.Visible : Visibility.Collapsed;
            _replayText.Text = string.Format("REPLAY {0}s", cfg.ReplayDurationSeconds);

            _recPanel.Visibility = isRecording ? Visibility.Visible : Visibility.Collapsed;
            if (isRecording)
            {
                _recText.Text = string.Format("REC {0:00}:{1:00}", (int)recElapsed.TotalMinutes, recElapsed.Seconds);
                _pulseState = !_pulseState;
                _recDot.Opacity = _pulseState ? 1.0 : 0.35;
            }

            bool micOff = !cfg.MicAudioEnabled || cfg.MicAudioMuted;
            _micMutedBadge.Visibility = micOff ? Visibility.Visible : Visibility.Collapsed;

            if (!IsVisible) Show();
            NativeInterop.SetExcludeFromCapture(this, cfg.ExcludeOverlayFromCapture);
            Reposition((HudPosition)cfg.HudPosition);
        }

        private void Reposition(HudPosition pos)
        {
            Rect area = SystemParameters.WorkArea;
            UpdateLayout();
            double w = ActualWidth > 0 ? ActualWidth : 150;
            double h = ActualHeight > 0 ? ActualHeight : 32;
            const double pad = 18;

            switch (pos)
            {
                case HudPosition.TopLeft:
                    Left = area.Left + pad;
                    Top = area.Top + pad;
                    break;
                case HudPosition.BottomLeft:
                    Left = area.Left + pad;
                    Top = area.Bottom - h - pad;
                    break;
                case HudPosition.BottomRight:
                    Left = area.Right - w - pad;
                    Top = area.Bottom - h - pad;
                    break;
                default:
                    Left = area.Right - w - pad;
                    Top = area.Top + pad;
                    break;
            }
        }
    }
}
