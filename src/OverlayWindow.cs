using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ShadowCap
{
    public class OverlayWindow : Window
    {
        private readonly AppConfig _config;
        private readonly CaptureEngine _engine;

        public event Action ConfigChanged;
        public event Action HotkeysChanged;
        public event Action RequestToggleRecord;
        public event Action RequestToggleReplay;
        public event Action RequestSaveReplay;
        public event Action RequestScreenshot;
        public event Action RequestExitApp;

        // Top Bar & Source Controls
        private ComboBox _sourceCombo;
        private TextBlock _encoderBadgeText;
        private readonly List<object> _sourceTargets = new List<object>();
        private bool _suppressSourceChange;

        // Left Rail Controls
        private CheckBox _replayToggle;
        private bool _suppressReplayToggle;
        private Button _saveReplayBtn;
        private TextBlock _replaySubText;
        private Ellipse _replayLed;

        private Button _recordBtn;
        private TextBlock _recordTimerText;
        private TextBlock _recordSizeText;
        private Ellipse _recordLed;

        private Button _screenshotBtn;

        private CheckBox _sysAudioToggle;
        private Slider _sysVolSlider;
        private TextBlock _sysVolText;
        private Border _sysVuFill;

        private CheckBox _micMuteToggle;
        private Slider _micVolSlider;
        private TextBlock _micVolText;
        private Border _micVuFill;
        private TextBlock _pttBadge;

        // Right Workspace Tabs
        private int _activeTab = 0;
        private readonly List<Button> _tabButtons = new List<Button>();
        private ContentControl _tabContentHost;

        // Gallery State
        private string _galleryFilter = "All";
        private int _galleryLoadSeq = 0;
        private StackPanel _galleryListPanel;
        private Border _trimPanel;
        private ClipItem _trimTarget;
        private TextBox _trimStartBox;
        private TextBox _trimEndBox;
        private TextBlock _trimTitleText;

        // Hotkey capture state
        private Button _capturingHotkeyBtn;
        private Action<HotkeyBinding> _capturingHotkeySetter;
        private HotkeyBinding _capturingCurrent;

        private readonly DispatcherTimer _uiTimer;

        public OverlayWindow(AppConfig config, CaptureEngine engine)
        {
            _config = config;
            _engine = engine;

            Title = "ShadowCap";
            Width = 980;
            Height = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = true;
            ResizeMode = ResizeMode.NoResize;

            BuildUi();
            RefreshSources();
            RefreshUiState();

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _uiTimer.Tick += OnUiTick;

            IsVisibleChanged += delegate
            {
                if (IsVisible)
                {
                    _engine.EnsureMetering(true);
                    _uiTimer.Start();
                    NativeInterop.SetExcludeFromCapture(this, _config.ExcludeOverlayFromCapture);
                    RefreshUiState();
                    if (_activeTab == 0) LoadGalleryAsync();
                }
                else
                {
                    _uiTimer.Stop();
                    _engine.EnsureMetering(false);
                    CancelHotkeyCapture();
                }
            };

            PreviewKeyDown += OnWindowPreviewKeyDown;
        }

        private void BuildUi()
        {
            Border outer = new Border
            {
                Background = Theme.BgWindow,
                BorderBrush = Theme.BorderBright,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(18)
            };

            Grid mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Header Bar
            UIElement header = BuildHeaderBar();
            Grid.SetRow(header, 0);
            mainGrid.Children.Add(header);

            // Body: Left Rail + Right Tabbed Workspace
            Grid bodyGrid = new Grid { Margin = new Thickness(0, 14, 0, 0) };
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(330) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            UIElement leftRail = BuildLeftRail();
            Grid.SetColumn(leftRail, 0);
            bodyGrid.Children.Add(leftRail);

            UIElement rightArea = BuildRightWorkspace();
            Grid.SetColumn(rightArea, 2);
            bodyGrid.Children.Add(rightArea);

            Grid.SetRow(bodyGrid, 1);
            mainGrid.Children.Add(bodyGrid);

            outer.Child = mainGrid;
            Content = outer;
        }

        private UIElement BuildHeaderBar()
        {
            Grid bar = new Grid();
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Drag handle across header
            bar.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed)
                {
                    try { DragMove(); } catch { }
                }
            };

            // Left Brand
            StackPanel brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border logoMark = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(7),
                Background = Theme.NvGreen,
                Margin = new Thickness(0, 0, 10, 0),
                Child = new Ellipse { Width = 10, Height = 10, Fill = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleStack.Children.Add(Theme.MakeLabel("SHADOWCAP", 15, FontWeights.Bold, Theme.TextPrimary));
            titleStack.Children.Add(Theme.MakeLabel("Hardware Capture & Instant Replay", 10.5, FontWeights.Normal, Theme.TextMuted));
            brand.Children.Add(logoMark);
            brand.Children.Add(titleStack);

            Border encBadge = new Border
            {
                Background = Theme.NvGreenDim,
                BorderBrush = Theme.NvGreen,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(14, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _encoderBadgeText = Theme.MakeLabel(_engine.ResolvedEncoderDisplayName, 11, FontWeights.SemiBold, Theme.NvGreenBright);
            encBadge.Child = _encoderBadgeText;
            brand.Children.Add(encBadge);

            Grid.SetColumn(brand, 0);
            bar.Children.Add(brand);

            // Center Target Selector
            StackPanel srcPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 14, 0)
            };
            srcPanel.Children.Add(Theme.MakeLabel("Source:", 12, FontWeights.SemiBold, Theme.TextSecondary));
            _sourceCombo = Theme.MakeComboBox();
            _sourceCombo.Width = 225;
            _sourceCombo.Margin = new Thickness(8, 0, 6, 0);
            _sourceCombo.SelectionChanged += OnSourceSelectionChanged;
            srcPanel.Children.Add(_sourceCombo);

            Button refreshSrcBtn = Theme.MakePillButton("Refresh", Theme.BgCardAlt, Theme.TextSecondary, 11, new Thickness(10, 6, 10, 6));
            refreshSrcBtn.Click += delegate { RefreshSources(); };
            srcPanel.Children.Add(refreshSrcBtn);

            Grid.SetColumn(srcPanel, 1);
            bar.Children.Add(srcPanel);

            // Right Window Actions
            StackPanel winBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button hideBtn = Theme.MakePillButton("Hide (" + _config.KeyToggleOverlay + ")", Theme.BgCardAlt, Theme.TextPrimary, 11.5, new Thickness(11, 6, 11, 6));
            hideBtn.Click += delegate { Hide(); };
            Button exitBtn = Theme.MakePillButton("Quit", Theme.RecRedDim, Theme.RecRed, 11.5, new Thickness(11, 6, 11, 6));
            exitBtn.Margin = new Thickness(8, 0, 0, 0);
            exitBtn.Click += delegate { if (RequestExitApp != null) RequestExitApp(); };

            winBtns.Children.Add(hideBtn);
            winBtns.Children.Add(exitBtn);
            Grid.SetColumn(winBtns, 2);
            bar.Children.Add(winBtns);

            return bar;
        }

        private UIElement BuildLeftRail()
        {
            StackPanel rail = new StackPanel();

            // 1. Instant Replay Card
            StackPanel replayStack = new StackPanel();
            Grid replayTop = new Grid();
            replayTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            replayTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            replayTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _replayLed = new Ellipse { Width = 10, Height = 10, Fill = Theme.TextMuted, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            StackPanel replayTitles = new StackPanel();
            replayTitles.Children.Add(Theme.MakeLabel("Instant Replay", 14, FontWeights.Bold, Theme.TextPrimary));
            _replaySubText = Theme.MakeLabel("Buffer OFF  |  " + _config.ReplayDurationSeconds + "s ring", 11.5, FontWeights.Normal, Theme.TextSecondary);
            replayTitles.Children.Add(_replaySubText);

            _replayToggle = Theme.MakeToggleSwitch(false, delegate(bool on)
            {
                if (_suppressReplayToggle) return;
                if (RequestToggleReplay != null) RequestToggleReplay();
            });

            Grid.SetColumn(_replayLed, 0);
            Grid.SetColumn(replayTitles, 1);
            Grid.SetColumn(_replayToggle, 2);
            replayTop.Children.Add(_replayLed);
            replayTop.Children.Add(replayTitles);
            replayTop.Children.Add(_replayToggle);

            _saveReplayBtn = Theme.MakePillButton("Save Last " + _config.ReplayDurationSeconds + "s  (" + _config.KeySaveReplay + ")", Theme.NvGreen, Brushes.Black, 12.5, new Thickness(12, 9, 12, 9));
            _saveReplayBtn.Margin = new Thickness(0, 12, 0, 0);
            _saveReplayBtn.Click += delegate { if (RequestSaveReplay != null) RequestSaveReplay(); };

            replayStack.Children.Add(replayTop);
            replayStack.Children.Add(_saveReplayBtn);
            Border replayCard = Theme.MakeCard(replayStack);
            replayCard.Margin = new Thickness(0, 0, 0, 10);
            rail.Children.Add(replayCard);

            // 2. Record Card
            StackPanel recStack = new StackPanel();
            Grid recTop = new Grid();
            recTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            recTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            recTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _recordLed = new Ellipse { Width = 10, Height = 10, Fill = Theme.TextMuted, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            StackPanel recTitles = new StackPanel();
            recTitles.Children.Add(Theme.MakeLabel("Record", 14, FontWeights.Bold, Theme.TextPrimary));
            _recordSizeText = Theme.MakeLabel("Ready  |  " + _config.Fps + " FPS", 11.5, FontWeights.Normal, Theme.TextSecondary);
            recTitles.Children.Add(_recordSizeText);

            _recordTimerText = Theme.MakeLabel("00:00", 15, FontWeights.Bold, Theme.TextSecondary);

            Grid.SetColumn(_recordLed, 0);
            Grid.SetColumn(recTitles, 1);
            Grid.SetColumn(_recordTimerText, 2);
            recTop.Children.Add(_recordLed);
            recTop.Children.Add(recTitles);
            recTop.Children.Add(_recordTimerText);

            _recordBtn = Theme.MakePillButton("Start Recording  (" + _config.KeyToggleRecord + ")", Theme.BgCardAlt, Theme.TextPrimary, 12.5, new Thickness(12, 9, 12, 9));
            _recordBtn.Margin = new Thickness(0, 12, 0, 0);
            _recordBtn.Click += delegate { if (RequestToggleRecord != null) RequestToggleRecord(); };

            recStack.Children.Add(recTop);
            recStack.Children.Add(_recordBtn);
            Border recCard = Theme.MakeCard(recStack);
            recCard.Margin = new Thickness(0, 0, 0, 10);
            rail.Children.Add(recCard);

            // 3. Screenshot Button Card
            _screenshotBtn = Theme.MakePillButton("Capture Screenshot  (" + _config.KeyScreenshot + ")", Theme.BgCardAlt, Theme.ShotBlue, 12.5, new Thickness(12, 10, 12, 10));
            _screenshotBtn.Click += delegate { if (RequestScreenshot != null) RequestScreenshot(); };
            Border shotCard = Theme.MakeCard(_screenshotBtn, new Thickness(8));
            shotCard.Margin = new Thickness(0, 0, 0, 10);
            rail.Children.Add(shotCard);

            // 4. Live Audio Mixer Card
            StackPanel audioStack = new StackPanel();
            audioStack.Children.Add(Theme.MakeLabel("LIVE AUDIO MIXER", 11, FontWeights.Bold, Theme.TextMuted));

            // System Audio Row
            Grid sysRow = new Grid { Margin = new Thickness(0, 10, 0, 4) };
            sysRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sysRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sysRow.Children.Add(Theme.MakeLabel("System Audio", 12.5, FontWeights.SemiBold, Theme.TextPrimary));
            _sysAudioToggle = Theme.MakeToggleSwitch(!_config.SystemAudioMuted && _config.SystemAudioEnabled, delegate(bool on)
            {
                _config.SystemAudioMuted = !on;
                if (on && !_config.SystemAudioEnabled) _config.SystemAudioEnabled = true;
                SaveAndApplyConfig();
            });
            Grid.SetColumn(_sysAudioToggle, 1);
            sysRow.Children.Add(_sysAudioToggle);
            audioStack.Children.Add(sysRow);

            Grid sysSliderRow = new Grid { Margin = new Thickness(0, 2, 0, 4) };
            sysSliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sysSliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            _sysVolSlider = Theme.MakeSlider(0, 200, _config.SystemAudioVolume, 5);
            _sysVolText = Theme.MakeLabel(_config.SystemAudioVolume + "%", 11, FontWeights.SemiBold, Theme.TextSecondary);
            _sysVolText.HorizontalAlignment = HorizontalAlignment.Right;
            _sysVolSlider.ValueChanged += delegate
            {
                _config.SystemAudioVolume = (int)_sysVolSlider.Value;
                _sysVolText.Text = _config.SystemAudioVolume + "%";
                _engine.ApplyLiveAudioSettings();
                _config.Save();
            };
            Grid.SetColumn(_sysVolSlider, 0);
            Grid.SetColumn(_sysVolText, 1);
            sysSliderRow.Children.Add(_sysVolSlider);
            sysSliderRow.Children.Add(_sysVolText);
            audioStack.Children.Add(sysSliderRow);

            Border sysVuTrack = new Border { Height = 5, Background = Theme.BgInput, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 0, 12) };
            _sysVuFill = new Border { Height = 5, Width = 0, HorizontalAlignment = HorizontalAlignment.Left, Background = Theme.NvGreenBright, CornerRadius = new CornerRadius(3) };
            sysVuTrack.Child = _sysVuFill;
            audioStack.Children.Add(sysVuTrack);

            // Microphone Row
            Grid micRow = new Grid { Margin = new Thickness(0, 2, 0, 4) };
            micRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            micRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            micRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            micRow.Children.Add(Theme.MakeLabel("Microphone (" + _config.KeyToggleMic + ")", 12.5, FontWeights.SemiBold, Theme.TextPrimary));
            _pttBadge = Theme.MakeLabel("PTT", 10, FontWeights.Bold, Theme.AmberWarn);
            _pttBadge.Margin = new Thickness(0, 0, 8, 0);
            _pttBadge.Visibility = _config.PushToTalk ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetColumn(_pttBadge, 1);
            micRow.Children.Add(_pttBadge);

            _micMuteToggle = Theme.MakeToggleSwitch(!_config.MicAudioMuted && _config.MicAudioEnabled, delegate(bool on)
            {
                _config.MicAudioMuted = !on;
                if (on && !_config.MicAudioEnabled) _config.MicAudioEnabled = true;
                SaveAndApplyConfig();
            });
            Grid.SetColumn(_micMuteToggle, 2);
            micRow.Children.Add(_micMuteToggle);
            audioStack.Children.Add(micRow);

            Grid micSliderRow = new Grid { Margin = new Thickness(0, 2, 0, 4) };
            micSliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            micSliderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            _micVolSlider = Theme.MakeSlider(0, 200, _config.MicAudioVolume, 5);
            _micVolText = Theme.MakeLabel(_config.MicAudioVolume + "%", 11, FontWeights.SemiBold, Theme.TextSecondary);
            _micVolText.HorizontalAlignment = HorizontalAlignment.Right;
            _micVolSlider.ValueChanged += delegate
            {
                _config.MicAudioVolume = (int)_micVolSlider.Value;
                _micVolText.Text = _config.MicAudioVolume + "%";
                _engine.ApplyLiveAudioSettings();
                _config.Save();
            };
            Grid.SetColumn(_micVolSlider, 0);
            Grid.SetColumn(_micVolText, 1);
            micSliderRow.Children.Add(_micVolSlider);
            micSliderRow.Children.Add(_micVolText);
            audioStack.Children.Add(micSliderRow);

            Border micVuTrack = new Border { Height = 5, Background = Theme.BgInput, CornerRadius = new CornerRadius(3) };
            _micVuFill = new Border { Height = 5, Width = 0, HorizontalAlignment = HorizontalAlignment.Left, Background = Theme.NvGreenBright, CornerRadius = new CornerRadius(3) };
            micVuTrack.Child = _micVuFill;
            audioStack.Children.Add(micVuTrack);

            rail.Children.Add(Theme.MakeCard(audioStack));
            return rail;
        }

        private UIElement BuildRightWorkspace()
        {
            Grid ws = new Grid();
            ws.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ws.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Tab Strip
            StackPanel tabBar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
            string[] tabNames = new[] { "Gallery", "Video & Replay", "Audio", "Hotkeys & HUD" };
            for (int i = 0; i < tabNames.Length; i++)
            {
                int idx = i;
                Button tb = Theme.MakePillButton(tabNames[i], Theme.BgCard, Theme.TextSecondary, 12.5, new Thickness(14, 7, 14, 7));
                tb.Margin = new Thickness(0, 0, 8, 0);
                tb.Click += delegate { SwitchTab(idx); };
                _tabButtons.Add(tb);
                tabBar.Children.Add(tb);
            }
            Grid.SetRow(tabBar, 0);
            ws.Children.Add(tabBar);

            _tabContentHost = new ContentControl();
            Border hostCard = Theme.MakeCard(_tabContentHost, new Thickness(14));
            Grid.SetRow(hostCard, 1);
            ws.Children.Add(hostCard);

            SwitchTab(0);
            return ws;
        }

        private void SwitchTab(int idx)
        {
            _activeTab = idx;
            CancelHotkeyCapture();
            for (int i = 0; i < _tabButtons.Count; i++)
            {
                bool active = (i == idx);
                _tabButtons[i].Background = active ? Theme.NvGreen : Theme.BgCard;
                _tabButtons[i].Foreground = active ? Brushes.Black : Theme.TextSecondary;
            }

            switch (idx)
            {
                case 0: _tabContentHost.Content = BuildGalleryTab(); LoadGalleryAsync(); break;
                case 1: _tabContentHost.Content = BuildVideoTab(); break;
                case 2: _tabContentHost.Content = BuildAudioTab(); break;
                case 3: _tabContentHost.Content = BuildHotkeysHudTab(); break;
            }
        }

        private UIElement BuildGalleryTab()
        {
            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Filter & Actions Row
            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel filters = new StackPanel { Orientation = Orientation.Horizontal };
            string[] cats = new[] { "All", "Instant Replay", "Recording", "Screenshot" };
            foreach (string c in cats)
            {
                string cat = c;
                bool active = _galleryFilter == cat;
                Button fb = Theme.MakePillButton(cat, active ? Theme.BgCardAlt : Theme.BgInput, active ? Theme.NvGreenBright : Theme.TextSecondary, 11.5, new Thickness(10, 5, 10, 5));
                fb.Margin = new Thickness(0, 0, 6, 0);
                fb.Click += delegate
                {
                    _galleryFilter = cat;
                    SwitchTab(0);
                };
                filters.Children.Add(fb);
            }
            Grid.SetColumn(filters, 0);
            top.Children.Add(filters);

            StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal };
            Button openDirBtn = Theme.MakePillButton("Open Folder", Theme.BgCardAlt, Theme.TextPrimary, 11.5, new Thickness(10, 5, 10, 5));
            openDirBtn.Click += delegate
            {
                try
                {
                    Directory.CreateDirectory(_config.OutputDirectory);
                    Process.Start("explorer.exe", _config.OutputDirectory);
                }
                catch { }
            };
            Button refBtn = Theme.MakePillButton("Refresh", Theme.BgCardAlt, Theme.TextSecondary, 11.5, new Thickness(10, 5, 10, 5));
            refBtn.Margin = new Thickness(6, 0, 0, 0);
            refBtn.Click += delegate { LoadGalleryAsync(); };
            actions.Children.Add(openDirBtn);
            actions.Children.Add(refBtn);
            Grid.SetColumn(actions, 1);
            top.Children.Add(actions);

            Grid.SetRow(top, 0);
            g.Children.Add(top);

            // Inline Trim Bar (collapsed until Trim clicked)
            _trimPanel = new Border
            {
                Background = Theme.BgCardAlt,
                BorderBrush = Theme.NvGreen,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 10),
                Visibility = Visibility.Collapsed
            };
            StackPanel trimRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _trimTitleText = Theme.MakeLabel("Trim:", 12, FontWeights.SemiBold, Theme.TextPrimary);
            _trimTitleText.Margin = new Thickness(0, 0, 10, 0);
            _trimStartBox = new TextBox { Width = 55, Text = "0", Background = Theme.BgInput, Foreground = Theme.TextPrimary, BorderBrush = Theme.BorderBright, Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(6, 0, 10, 0) };
            _trimEndBox = new TextBox { Width = 55, Text = "10", Background = Theme.BgInput, Foreground = Theme.TextPrimary, BorderBrush = Theme.BorderBright, Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(6, 0, 10, 0) };
            Button doTrimBtn = Theme.MakePillButton("Save Trim", Theme.NvGreen, Brushes.Black, 11.5, new Thickness(10, 5, 10, 5));
            doTrimBtn.Click += OnExecuteTrimClick;
            Button cancelTrimBtn = Theme.MakePillButton("Cancel", Theme.BgInput, Theme.TextSecondary, 11.5, new Thickness(10, 5, 10, 5));
            cancelTrimBtn.Margin = new Thickness(6, 0, 0, 0);
            cancelTrimBtn.Click += delegate { _trimPanel.Visibility = Visibility.Collapsed; _trimTarget = null; };

            trimRow.Children.Add(_trimTitleText);
            trimRow.Children.Add(Theme.MakeLabel("Start(s):", 11.5, FontWeights.Normal, Theme.TextSecondary));
            trimRow.Children.Add(_trimStartBox);
            trimRow.Children.Add(Theme.MakeLabel("End(s):", 11.5, FontWeights.Normal, Theme.TextSecondary));
            trimRow.Children.Add(_trimEndBox);
            trimRow.Children.Add(doTrimBtn);
            trimRow.Children.Add(cancelTrimBtn);
            _trimPanel.Child = trimRow;

            Grid.SetRow(_trimPanel, 1);
            g.Children.Add(_trimPanel);

            // Scrollable Clip List
            _galleryListPanel = new StackPanel();
            ScrollViewer sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _galleryListPanel
            };
            Grid.SetRow(sv, 2);
            g.Children.Add(sv);

            return g;
        }

        public async void LoadGalleryAsync()
        {
            if (_galleryListPanel == null) return;
            int mySeq = ++_galleryLoadSeq;
            _galleryListPanel.Children.Clear();

            try
            {
                List<ClipItem> items = await Task.Run(delegate { return _engine.LoadGalleryItems(); });
                if (mySeq != _galleryLoadSeq) return;

                if (_galleryFilter != "All")
                {
                    items = items.Where(i => i.Category == _galleryFilter).ToList();
                }

                if (items.Count == 0)
                {
                    Dispatcher.Invoke(new Action(delegate
                    {
                        if (mySeq != _galleryLoadSeq) return;
                        _galleryListPanel.Children.Add(Theme.MakeLabel(
                            "No captures yet. Press " + _config.KeyToggleRecord + " to record or enable Instant Replay!",
                            12.5, FontWeights.Normal, Theme.TextMuted));
                    }));
                    return;
                }

                foreach (ClipItem item in items)
                {
                    if (mySeq != _galleryLoadSeq) return;
                    await _engine.PopulateClipMetadataAsync(item);
                    if (mySeq != _galleryLoadSeq) return;
                    ClipItem captured = item;
                    Dispatcher.Invoke(new Action(delegate
                    {
                        if (mySeq == _galleryLoadSeq)
                        {
                            _galleryListPanel.Children.Add(BuildClipRow(captured));
                        }
                    }));
                }
            }
            catch { }
        }

        private UIElement BuildClipRow(ClipItem item)
        {
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border thumbBox = new Border
            {
                Width = 96,
                Height = 54,
                CornerRadius = new CornerRadius(6),
                Background = Theme.BgInput,
                ClipToBounds = true
            };
            if (!string.IsNullOrEmpty(item.ThumbnailPath) && File.Exists(item.ThumbnailPath))
            {
                try
                {
                    BitmapImage bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 192;
                    bmp.UriSource = new Uri(item.ThumbnailPath, UriKind.Absolute);
                    bmp.EndInit();
                    thumbBox.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
                }
                catch { }
            }
            Grid.SetColumn(thumbBox, 0);
            row.Children.Add(thumbBox);

            StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            meta.Children.Add(Theme.MakeLabel(item.FileName, 12.5, FontWeights.SemiBold, Theme.TextPrimary));
            string sub = string.Format("{0}  |  {1}  |  {2}  |  {3:MMM dd HH:mm}",
                item.Category, item.DurationText, item.SizeText, item.CreatedAt);
            Brush catColor = item.Category == "Instant Replay" ? Theme.NvGreenBright : (item.IsImage ? Theme.ShotBlue : Theme.TextSecondary);
            TextBlock subLbl = Theme.MakeLabel(sub, 11, FontWeights.Normal, catColor);
            subLbl.Margin = new Thickness(0, 3, 0, 0);
            meta.Children.Add(subLbl);
            Grid.SetColumn(meta, 1);
            row.Children.Add(meta);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button playBtn = Theme.MakePillButton(item.IsImage ? "View" : "Play", Theme.BgInput, Theme.TextPrimary, 11, new Thickness(10, 5, 10, 5));
            playBtn.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo(item.FilePath) { UseShellExecute = true }); } catch { }
            };
            btns.Children.Add(playBtn);

            if (!item.IsImage)
            {
                Button trimBtn = Theme.MakePillButton("Trim", Theme.BgInput, Theme.NvGreenBright, 11, new Thickness(10, 5, 10, 5));
                trimBtn.Margin = new Thickness(6, 0, 0, 0);
                trimBtn.Click += delegate
                {
                    _trimTarget = item;
                    _trimTitleText.Text = "Trim " + item.FileName + ":";
                    _trimStartBox.Text = "0";
                    _trimEndBox.Text = item.DurationSeconds > 1 ? Math.Round(item.DurationSeconds, 1).ToString(CultureInfo.InvariantCulture) : "10";
                    _trimPanel.Visibility = Visibility.Visible;
                };
                btns.Children.Add(trimBtn);
            }

            Button locBtn = Theme.MakePillButton("Locate", Theme.BgInput, Theme.TextSecondary, 11, new Thickness(10, 5, 10, 5));
            locBtn.Margin = new Thickness(6, 0, 0, 0);
            locBtn.Click += delegate
            {
                try { Process.Start("explorer.exe", "/select,\"" + item.FilePath + "\""); } catch { }
            };
            btns.Children.Add(locBtn);

            Button delBtn = Theme.MakePillButton("Del", Theme.RecRedDim, Theme.RecRed, 11, new Thickness(9, 5, 9, 5));
            delBtn.Margin = new Thickness(6, 0, 0, 0);
            delBtn.Click += delegate
            {
                try
                {
                    if (File.Exists(item.FilePath)) File.Delete(item.FilePath);
                    LoadGalleryAsync();
                }
                catch { }
            };
            btns.Children.Add(delBtn);

            Grid.SetColumn(btns, 2);
            row.Children.Add(btns);

            Border card = new Border
            {
                Background = Theme.BgCardAlt,
                BorderBrush = Theme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 0, 8),
                Child = row
            };
            return card;
        }

        private async void OnExecuteTrimClick(object sender, RoutedEventArgs e)
        {
            if (_trimTarget == null) return;
            double s, end;
            if (!double.TryParse(_trimStartBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out s) ||
                !double.TryParse(_trimEndBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out end) ||
                end <= s)
            {
                MessageBox.Show("Enter valid Start and End times in seconds (End > Start).", "ShadowCap");
                return;
            }
            string path = _trimTarget.FilePath;
            _trimPanel.Visibility = Visibility.Collapsed;
            _trimTarget = null;
            string res = await _engine.TrimClipAsync(path, s, end);
            if (!string.IsNullOrEmpty(res))
            {
                LoadGalleryAsync();
            }
        }

        private UIElement BuildVideoTab()
        {
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel sp = new StackPanel();

            sp.Children.Add(MakeSectionTitle("VIDEO ENCODING"));

            // Encoder
            ComboBox encCb = Theme.MakeComboBox();
            foreach (EncoderOption opt in _engine.AvailableEncoders)
            {
                encCb.Items.Add(new ComboBoxItem { Content = opt.Label, Tag = opt.Id });
                if (opt.Id == _config.Encoder) encCb.SelectedIndex = encCb.Items.Count - 1;
            }
            if (encCb.SelectedIndex < 0 && encCb.Items.Count > 0) encCb.SelectedIndex = 0;
            encCb.SelectionChanged += delegate
            {
                ComboBoxItem sel = encCb.SelectedItem as ComboBoxItem;
                if (sel != null)
                {
                    _config.Encoder = sel.Tag.ToString();
                    SaveAndApplyConfig();
                    _encoderBadgeText.Text = _engine.ResolvedEncoderDisplayName;
                }
            };
            sp.Children.Add(MakeSettingRow("Video Encoder", "Auto selects NVIDIA NVENC when available", encCb));

            // FPS pills
            StackPanel fpsPills = new StackPanel { Orientation = Orientation.Horizontal };
            int[] fpsChoices = new[] { 30, 60, 120 };
            foreach (int f in fpsChoices)
            {
                int val = f;
                bool active = _config.Fps == val;
                Button b = Theme.MakePillButton(val + " FPS", active ? Theme.NvGreen : Theme.BgInput, active ? Brushes.Black : Theme.TextSecondary, 11.5, new Thickness(12, 6, 12, 6));
                b.Margin = new Thickness(6, 0, 0, 0);
                b.Click += delegate { _config.Fps = val; SaveAndApplyConfig(); SwitchTab(1); };
                fpsPills.Children.Add(b);
            }
            sp.Children.Add(MakeSettingRow("Frame Rate", "Higher FPS gives smoother motion", fpsPills));

            // Resolution
            ComboBox resCb = Theme.MakeComboBox();
            var resOptions = new[]
            {
                new { H = 0, Name = "In-Game / Native" },
                new { H = 1440, Name = "1440p QHD" },
                new { H = 1080, Name = "1080p FHD" },
                new { H = 720, Name = "720p HD" }
            };
            foreach (var r in resOptions)
            {
                resCb.Items.Add(new ComboBoxItem { Content = r.Name, Tag = r.H });
                if (r.H == _config.ResolutionHeight) resCb.SelectedIndex = resCb.Items.Count - 1;
            }
            resCb.SelectionChanged += delegate
            {
                ComboBoxItem sel = resCb.SelectedItem as ComboBoxItem;
                if (sel != null) { _config.ResolutionHeight = (int)sel.Tag; SaveAndApplyConfig(); }
            };
            sp.Children.Add(MakeSettingRow("Resolution", "Output video scaling height", resCb));

            // Bitrate
            StackPanel bitPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            TextBlock bitValText = Theme.MakeLabel(_config.VideoBitrateMbps + " Mbps", 12, FontWeights.Bold, Theme.NvGreenBright);
            bitValText.Width = 65;
            Slider bitSlider = Theme.MakeSlider(5, 80, _config.VideoBitrateMbps, 5);
            bitSlider.Width = 170;
            bitSlider.ValueChanged += delegate
            {
                _config.VideoBitrateMbps = (int)bitSlider.Value;
                bitValText.Text = _config.VideoBitrateMbps + " Mbps";
                SaveAndApplyConfig();
            };
            bitPanel.Children.Add(bitValText);
            bitPanel.Children.Add(bitSlider);
            sp.Children.Add(MakeSettingRow("Bitrate", "Higher bitrate increases visual clarity", bitPanel));

            sp.Children.Add(MakeSectionTitle("INSTANT REPLAY & PRIVACY"));

            // Replay Duration
            StackPanel durPills = new StackPanel { Orientation = Orientation.Horizontal };
            int[] durs = new[] { 15, 30, 60, 120, 300 };
            foreach (int d in durs)
            {
                int sec = d;
                string label = sec >= 60 ? (sec / 60) + "m" : sec + "s";
                bool active = _config.ReplayDurationSeconds == sec;
                Button b = Theme.MakePillButton(label, active ? Theme.NvGreen : Theme.BgInput, active ? Brushes.Black : Theme.TextSecondary, 11.5, new Thickness(11, 6, 11, 6));
                b.Margin = new Thickness(5, 0, 0, 0);
                b.Click += delegate
                {
                    _config.ReplayDurationSeconds = sec;
                    SaveAndApplyConfig();
                    RefreshUiState();
                    SwitchTab(1);
                };
                durPills.Children.Add(b);
            }
            sp.Children.Add(MakeSettingRow("Replay Length", "Rolling ring-buffer duration (takes effect on next Replay start)", durPills));

            sp.Children.Add(MakeSettingRow("Capture Mouse Cursor", "Show cursor in recordings and screenshots",
                Theme.MakeToggleSwitch(_config.CaptureCursor, delegate(bool v) { _config.CaptureCursor = v; SaveAndApplyConfig(); })));

            sp.Children.Add(MakeSettingRow("Exclude Overlay from Capture", "Hide ShadowCap UI & HUD from recorded video (Windows 10/11)",
                Theme.MakeToggleSwitch(_config.ExcludeOverlayFromCapture, delegate(bool v)
                {
                    _config.ExcludeOverlayFromCapture = v;
                    NativeInterop.SetExcludeFromCapture(this, v);
                    SaveAndApplyConfig();
                })));

            sp.Children.Add(MakeSettingRow("Start Instant Replay on Launch", "Automatically arm rolling replay buffer when ShadowCap starts",
                Theme.MakeToggleSwitch(_config.ReplayEnabledOnStartup, delegate(bool v) { _config.ReplayEnabledOnStartup = v; SaveAndApplyConfig(); })));

            sv.Content = sp;
            return sv;
        }

        private UIElement BuildAudioTab()
        {
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel sp = new StackPanel();

            sp.Children.Add(MakeSectionTitle("WASAPI AUDIO DEVICES"));

            List<AudioDeviceItem> renderDevs = AudioDeviceManager.GetDevices(true);
            ComboBox sysDevCb = Theme.MakeComboBox();
            sysDevCb.Width = 260;
            foreach (AudioDeviceItem d in renderDevs)
            {
                sysDevCb.Items.Add(new ComboBoxItem { Content = d.DisplayLabel, Tag = d.Id });
                if (d.Id == (_config.SystemDeviceId ?? "")) sysDevCb.SelectedIndex = sysDevCb.Items.Count - 1;
            }
            if (sysDevCb.SelectedIndex < 0 && sysDevCb.Items.Count > 0) sysDevCb.SelectedIndex = 0;
            sysDevCb.SelectionChanged += delegate
            {
                ComboBoxItem sel = sysDevCb.SelectedItem as ComboBoxItem;
                if (sel != null)
                {
                    _config.SystemDeviceId = sel.Tag.ToString();
                    SaveAndApplyConfig();
                    _engine.RestartMetering();
                }
            };
            sp.Children.Add(MakeSettingRow("System Audio Device", "Desktop & game sound captured via WASAPI loopback", sysDevCb));

            List<AudioDeviceItem> micDevs = AudioDeviceManager.GetDevices(false);
            ComboBox micDevCb = Theme.MakeComboBox();
            micDevCb.Width = 260;
            foreach (AudioDeviceItem d in micDevs)
            {
                micDevCb.Items.Add(new ComboBoxItem { Content = d.DisplayLabel, Tag = d.Id });
                if (d.Id == (_config.MicDeviceId ?? "")) micDevCb.SelectedIndex = micDevCb.Items.Count - 1;
            }
            if (micDevCb.SelectedIndex < 0 && micDevCb.Items.Count > 0) micDevCb.SelectedIndex = 0;
            micDevCb.SelectionChanged += delegate
            {
                ComboBoxItem sel = micDevCb.SelectedItem as ComboBoxItem;
                if (sel != null)
                {
                    _config.MicDeviceId = sel.Tag.ToString();
                    SaveAndApplyConfig();
                    _engine.RestartMetering();
                }
            };
            sp.Children.Add(MakeSettingRow("Microphone Device", "Voice input captured via WASAPI", micDevCb));

            sp.Children.Add(MakeSectionTitle("TRACKS & VOICE MODE"));

            sp.Children.Add(MakeSettingRow("Separate Audio Tracks", "Save System Audio (Track 1) and Mic (Track 2) separately in MP4",
                Theme.MakeToggleSwitch(_config.SeparateAudioTracks, delegate(bool v) { _config.SeparateAudioTracks = v; SaveAndApplyConfig(); })));

            sp.Children.Add(MakeSettingRow("Push-to-Talk", "Only record microphone while holding Push-to-Talk key",
                Theme.MakeToggleSwitch(_config.PushToTalk, delegate(bool v)
                {
                    _config.PushToTalk = v;
                    _pttBadge.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
                    SaveAndApplyConfig();
                })));

            Button pttKeyBtn = Theme.MakePillButton(NativeInterop.FormatVirtualKey(_config.PushToTalkKey), Theme.BgInput, Theme.NvGreenBright, 12, new Thickness(14, 6, 14, 6));
            pttKeyBtn.Click += delegate
            {
                StartHotkeyCapture(pttKeyBtn, new HotkeyBinding(0, _config.PushToTalkKey), delegate(HotkeyBinding b)
                {
                    _config.PushToTalkKey = b.VirtualKey;
                    SaveAndApplyConfig();
                });
            };
            sp.Children.Add(MakeSettingRow("Push-to-Talk Key", "Click and press any key to bind PTT", pttKeyBtn));

            sv.Content = sp;
            return sv;
        }

        private UIElement BuildHotkeysHudTab()
        {
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel sp = new StackPanel();

            sp.Children.Add(MakeSectionTitle("GLOBAL SHORTCUTS (Click to Rebind)"));

            AddHotkeyRow(sp, "Open / Hide Overlay", _config.KeyToggleOverlay, delegate(HotkeyBinding b) { _config.KeyToggleOverlay = b; SaveHotkeys(); });
            AddHotkeyRow(sp, "Start / Stop Recording", _config.KeyToggleRecord, delegate(HotkeyBinding b) { _config.KeyToggleRecord = b; SaveHotkeys(); });
            AddHotkeyRow(sp, "Save Instant Replay", _config.KeySaveReplay, delegate(HotkeyBinding b) { _config.KeySaveReplay = b; SaveHotkeys(); });
            AddHotkeyRow(sp, "Toggle Instant Replay", _config.KeyToggleReplay, delegate(HotkeyBinding b) { _config.KeyToggleReplay = b; SaveHotkeys(); });
            AddHotkeyRow(sp, "Take Screenshot", _config.KeyScreenshot, delegate(HotkeyBinding b) { _config.KeyScreenshot = b; SaveHotkeys(); });
            AddHotkeyRow(sp, "Mute / Unmute Microphone", _config.KeyToggleMic, delegate(HotkeyBinding b) { _config.KeyToggleMic = b; SaveHotkeys(); });

            sp.Children.Add(MakeSectionTitle("HUD OVERLAY & OUTPUT"));

            ComboBox hudCb = Theme.MakeComboBox();
            string[] posNames = new[] { "Top Right", "Top Left", "Bottom Right", "Bottom Left", "Hidden" };
            for (int i = 0; i < posNames.Length; i++)
            {
                hudCb.Items.Add(new ComboBoxItem { Content = posNames[i], Tag = i });
                if (_config.HudPosition == i) hudCb.SelectedIndex = i;
            }
            hudCb.SelectionChanged += delegate
            {
                ComboBoxItem sel = hudCb.SelectedItem as ComboBoxItem;
                if (sel != null) { _config.HudPosition = (int)sel.Tag; SaveAndApplyConfig(); }
            };
            sp.Children.Add(MakeSettingRow("Status Indicator Position", "Corner pill showing REPLAY / REC status", hudCb));

            sp.Children.Add(MakeSettingRow("Toast Notifications", "Show brief corner notifications on save",
                Theme.MakeToggleSwitch(_config.ShowToasts, delegate(bool v) { _config.ShowToasts = v; SaveAndApplyConfig(); })));

            sp.Children.Add(MakeSettingRow("Copy Screenshot to Clipboard", "Automatically copy captured PNG to clipboard",
                Theme.MakeToggleSwitch(_config.CopyScreenshotToClipboard, delegate(bool v) { _config.CopyScreenshotToClipboard = v; SaveAndApplyConfig(); })));

            sp.Children.Add(MakeSettingRow("Start with Windows", "Launch ShadowCap minimized in the system tray at login",
                Theme.MakeToggleSwitch(_config.StartWithWindows, delegate(bool v)
                {
                    _config.StartWithWindows = v;
                    _config.StartupInitialized = true;
                    NativeInterop.SetStartWithWindows(v);
                    SaveAndApplyConfig();
                })));

            StackPanel pathPanel = new StackPanel { Orientation = Orientation.Horizontal };
            TextBlock pathLbl = Theme.MakeLabel(_config.OutputDirectory, 11.5, FontWeights.Normal, Theme.TextSecondary);
            pathLbl.MaxWidth = 220;
            pathLbl.TextTrimming = TextTrimming.CharacterEllipsis;
            Button browseBtn = Theme.MakePillButton("Browse...", Theme.BgCardAlt, Theme.TextPrimary, 11.5, new Thickness(10, 5, 10, 5));
            browseBtn.Margin = new Thickness(8, 0, 0, 0);
            browseBtn.Click += delegate
            {
                using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
                {
                    dlg.SelectedPath = _config.OutputDirectory;
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        _config.OutputDirectory = dlg.SelectedPath;
                        pathLbl.Text = _config.OutputDirectory;
                        SaveAndApplyConfig();
                    }
                }
            };
            pathPanel.Children.Add(pathLbl);
            pathPanel.Children.Add(browseBtn);
            sp.Children.Add(MakeSettingRow("Save Location", "Folder for Videos, Replays, and Screenshots", pathPanel));

            sv.Content = sp;
            return sv;
        }

        private void AddHotkeyRow(StackPanel parent, string label, HotkeyBinding current, Action<HotkeyBinding> setter)
        {
            Button btn = Theme.MakePillButton(current.ToString(), Theme.BgInput, Theme.NvGreenBright, 12, new Thickness(14, 6, 14, 6));
            btn.MinWidth = 135;
            btn.Click += delegate
            {
                StartHotkeyCapture(btn, current, setter);
            };
            parent.Children.Add(MakeSettingRow(label, "Press Esc to cancel rebinding", btn));
        }

        private void StartHotkeyCapture(Button btn, HotkeyBinding current, Action<HotkeyBinding> setter)
        {
            CancelHotkeyCapture();
            _capturingHotkeyBtn = btn;
            _capturingCurrent = current;
            _capturingHotkeySetter = setter;
            btn.Content = "Press keys...";
            btn.Background = Theme.NvGreenDim;
        }

        private void CancelHotkeyCapture()
        {
            if (_capturingHotkeyBtn != null)
            {
                _capturingHotkeyBtn.Content = _capturingCurrent != null ? _capturingCurrent.ToString() : "Unset";
                _capturingHotkeyBtn.Background = Theme.BgInput;
                _capturingHotkeyBtn = null;
                _capturingHotkeySetter = null;
            }
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_capturingHotkeyBtn == null)
            {
                if (e.Key == Key.Escape) { Hide(); e.Handled = true; }
                return;
            }

            e.Handled = true;
            Key k = (e.Key == Key.System) ? e.SystemKey : e.Key;
            if (k == Key.Escape)
            {
                CancelHotkeyCapture();
                return;
            }
            if (k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftCtrl || k == Key.RightCtrl ||
                k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin)
            {
                return;
            }

            uint mods = 0;
            if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0) mods |= NativeInterop.MOD_ALT;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) mods |= NativeInterop.MOD_CONTROL;
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) mods |= NativeInterop.MOD_SHIFT;

            uint vk = (uint)KeyInterop.VirtualKeyFromKey(k);
            HotkeyBinding nb = new HotkeyBinding(mods, vk);
            Action<HotkeyBinding> setter = _capturingHotkeySetter;
            _capturingCurrent = nb;
            _capturingHotkeyBtn.Content = nb.ToString();
            _capturingHotkeyBtn.Background = Theme.BgInput;
            _capturingHotkeyBtn = null;
            _capturingHotkeySetter = null;

            if (setter != null) setter(nb);
        }

        private void SaveHotkeys()
        {
            _config.Save();
            if (HotkeysChanged != null) HotkeysChanged();
            RefreshUiState();
        }

        private void SaveAndApplyConfig()
        {
            _config.Save();
            _engine.UpdateConfig(_config);
            if (ConfigChanged != null) ConfigChanged();
        }

        private static UIElement MakeSectionTitle(string text)
        {
            TextBlock tb = Theme.MakeLabel(text, 11, FontWeights.Bold, Theme.TextMuted);
            tb.Margin = new Thickness(0, 6, 0, 8);
            return tb;
        }

        private static UIElement MakeSettingRow(string title, string subtitle, UIElement rightControl)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            left.Children.Add(Theme.MakeLabel(title, 12.5, FontWeights.SemiBold, Theme.TextPrimary));
            if (!string.IsNullOrEmpty(subtitle))
            {
                TextBlock sub = Theme.MakeLabel(subtitle, 11, FontWeights.Normal, Theme.TextSecondary);
                sub.TextWrapping = TextWrapping.Wrap;
                left.Children.Add(sub);
            }
            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            if (rightControl is FrameworkElement)
                ((FrameworkElement)rightControl).VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(rightControl, 1);
            g.Children.Add(rightControl);

            return new Border
            {
                Background = Theme.BgCardAlt,
                BorderBrush = Theme.BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 8),
                Child = g
            };
        }

        public void RefreshSources()
        {
            _suppressSourceChange = true;
            _sourceCombo.Items.Clear();
            _sourceTargets.Clear();

            int selectIdx = 0;
            List<MonitorInfoItem> mons = NativeInterop.GetMonitors();
            foreach (MonitorInfoItem m in mons)
            {
                _sourceTargets.Add(m);
                _sourceCombo.Items.Add(m.DisplayLabel);
                if (_config.CaptureMode == (int)CaptureTargetMode.Monitor && m.Index == _config.MonitorIndex)
                {
                    selectIdx = _sourceCombo.Items.Count - 1;
                }
            }

            List<WindowTargetItem> wins = NativeInterop.GetCapturableWindows();
            foreach (WindowTargetItem w in wins)
            {
                _sourceTargets.Add(w);
                _sourceCombo.Items.Add(w.DisplayLabel);
                if (_config.CaptureMode == (int)CaptureTargetMode.Window &&
                    ((_engine.SelectedWindowHwnd != IntPtr.Zero && w.Hwnd == _engine.SelectedWindowHwnd) ||
                     (!string.IsNullOrEmpty(_config.WindowTitleHint) && w.Title == _config.WindowTitleHint)))
                {
                    selectIdx = _sourceCombo.Items.Count - 1;
                }
            }

            if (_sourceCombo.Items.Count > 0) _sourceCombo.SelectedIndex = selectIdx;
            _suppressSourceChange = false;
        }

        private void OnSourceSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSourceChange) return;
            int idx = _sourceCombo.SelectedIndex;
            if (idx < 0 || idx >= _sourceTargets.Count) return;

            object target = _sourceTargets[idx];
            if (target is MonitorInfoItem)
            {
                MonitorInfoItem m = (MonitorInfoItem)target;
                _config.CaptureMode = (int)CaptureTargetMode.Monitor;
                _config.MonitorIndex = m.Index;
                _engine.SelectedWindowHwnd = IntPtr.Zero;
            }
            else if (target is WindowTargetItem)
            {
                WindowTargetItem w = (WindowTargetItem)target;
                _config.CaptureMode = (int)CaptureTargetMode.Window;
                _config.WindowTitleHint = w.Title;
                _config.WindowExeHint = w.ProcessName;
                _engine.SelectedWindowHwnd = w.Hwnd;
            }
            SaveAndApplyConfig();
        }

        public void RefreshUiState()
        {
            _suppressReplayToggle = true;
            _replayToggle.IsChecked = _engine.IsReplayActive;
            _suppressReplayToggle = false;

            _replayLed.Fill = _engine.IsReplayActive ? Theme.NvGreenBright : Theme.TextMuted;
            _replaySubText.Text = (_engine.IsReplayActive ? "Armed" : "Buffer OFF") + "  |  " + _config.ReplayDurationSeconds + "s ring";
            _saveReplayBtn.IsEnabled = _engine.IsReplayActive;
            _saveReplayBtn.Content = string.Format("Save Last {0}s  ({1})", _config.ReplayDurationSeconds, _config.KeySaveReplay);

            if (_engine.IsRecording)
            {
                _recordLed.Fill = Theme.RecRed;
                _recordBtn.Content = "Stop Recording  (" + _config.KeyToggleRecord + ")";
                _recordBtn.Background = Theme.RecRed;
                _recordBtn.Foreground = Brushes.White;
            }
            else
            {
                _recordLed.Fill = Theme.TextMuted;
                _recordBtn.Content = "Start Recording  (" + _config.KeyToggleRecord + ")";
                _recordBtn.Background = Theme.BgCardAlt;
                _recordBtn.Foreground = Theme.TextPrimary;
                _recordTimerText.Text = "00:00";
                _recordTimerText.Foreground = Theme.TextSecondary;
                _recordSizeText.Text = string.Format("Ready  |  {0} FPS", _config.Fps);
            }

            _screenshotBtn.Content = "Capture Screenshot  (" + _config.KeyScreenshot + ")";
            _encoderBadgeText.Text = _engine.ResolvedEncoderDisplayName;

            _sysAudioToggle.IsChecked = !_config.SystemAudioMuted && _config.SystemAudioEnabled;
            _micMuteToggle.IsChecked = !_config.MicAudioMuted && _config.MicAudioEnabled;
        }

        private void OnUiTick(object sender, EventArgs e)
        {
            if (_engine.IsRecording)
            {
                TimeSpan ts = _engine.RecordingElapsed;
                _recordTimerText.Text = string.Format("{0:00}:{1:00}", (int)ts.TotalMinutes, ts.Seconds);
                _recordTimerText.Foreground = Theme.RecRed;
                double mb = _engine.RecordingFileSizeBytes / (1024.0 * 1024.0);
                _recordSizeText.Text = string.Format("Recording  |  {0:0.0} MB", mb);
            }

            float sysLvl = Math.Min(1f, _engine.GetSystemAudioLevel() * 1.8f);
            float micLvl = Math.Min(1f, _engine.GetMicAudioLevel() * 1.8f);
            double maxBar = 295.0;
            _sysVuFill.Width = sysLvl * maxBar;
            _sysVuFill.Background = sysLvl > 0.85f ? Theme.AmberWarn : Theme.NvGreenBright;
            _micVuFill.Width = micLvl * maxBar;
            _micVuFill.Background = micLvl > 0.85f ? Theme.AmberWarn : Theme.NvGreenBright;
        }
    }
}
