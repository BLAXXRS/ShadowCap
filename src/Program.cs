using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ShadowCap
{
    public class ShadowCapApp
    {
        private AppConfig _config;
        private CaptureEngine _engine;
        private OverlayWindow _overlay;
        private HudIndicatorWindow _hud;
        private ToastWindow _toast;

        private NotifyIcon _trayIcon;
        private ToolStripMenuItem _trayReplayItem;
        private ToolStripMenuItem _traySaveReplayItem;
        private ToolStripMenuItem _trayRecordItem;

        private HwndSource _hotkeyHwnd;
        private DispatcherTimer _bgTimer;
        private bool _isExiting;

        private const int HK_TOGGLE_OVERLAY = 101;
        private const int HK_TOGGLE_RECORD = 102;
        private const int HK_SAVE_REPLAY = 103;
        private const int HK_TOGGLE_REPLAY = 104;
        private const int HK_SCREENSHOT = 105;
        private const int HK_TOGGLE_MIC = 106;

        [STAThread]
        public static void Main(string[] args)
        {
            NativeInterop.EnableDpiAwareness();

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "ShadowCap_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    System.Windows.MessageBox.Show(
                        "ShadowCap is already running in the system tray (press Alt+Z to open overlay).",
                        "ShadowCap", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                bool startMinimized = false;
                foreach (string a in args)
                {
                    if (string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                    }
                }

                ShadowCapApp controller = new ShadowCapApp();
                controller.Run(startMinimized);
            }
        }

        private void Run(bool startMinimized)
        {
            System.Windows.Application app = new System.Windows.Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                LogCrash(e.ExceptionObject as Exception);
            };
            app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                LogCrash(e.Exception);
                e.Handled = true;
            };

            _config = AppConfig.Load();
            _config.Save();
            NativeInterop.SetStartWithWindows(_config.StartWithWindows);
            _engine = new CaptureEngine(_config);
            _hud = new HudIndicatorWindow();
            _toast = new ToastWindow();
            _overlay = new OverlayWindow(_config, _engine);

            _overlay.Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (!_isExiting && _config.MinimizeToTrayOnClose)
                {
                    e.Cancel = true;
                    _overlay.Hide();
                }
            };

            _overlay.ConfigChanged += delegate
            {
                UpdateTrayLabels();
                UpdateHud();
            };
            _overlay.HotkeysChanged += delegate
            {
                RegisterAllHotkeys();
                UpdateTrayLabels();
            };
            _overlay.RequestToggleRecord += delegate { ToggleRecording(); };
            _overlay.RequestToggleReplay += delegate { ToggleReplayBuffer(); };
            _overlay.RequestSaveReplay += delegate { SaveReplay(); };
            _overlay.RequestScreenshot += delegate { TakeScreenshot(); };
            _overlay.RequestExitApp += delegate { ExitApp(app); };

            _engine.StateChanged += delegate
            {
                app.Dispatcher.BeginInvoke(new Action(delegate
                {
                    _overlay.RefreshUiState();
                    UpdateTrayLabels();
                    UpdateHud();
                }));
            };
            _engine.ErrorOccurred += delegate(string err)
            {
                app.Dispatcher.BeginInvoke(new Action(delegate
                {
                    ShowToast("Capture Error", err, Theme.RecRed);
                }));
            };

            InitHotkeyWindow();
            InitTrayIcon(app);
            RegisterAllHotkeys();

            _bgTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            int hudCounter = 0;
            _bgTimer.Tick += delegate
            {
                _engine.TickPushToTalk();
                hudCounter++;
                if (hudCounter >= 5)
                {
                    hudCounter = 0;
                    UpdateHud();
                }
            };
            _bgTimer.Start();

            app.Startup += delegate
            {
                if (_config.ReplayEnabledOnStartup)
                {
                    _engine.StartReplayBuffer();
                }

                if (!startMinimized)
                {
                    _overlay.Show();
                    _overlay.Activate();
                }
                else
                {
                    ShowToast("ShadowCap Ready", "Press " + _config.KeyToggleOverlay + " to open overlay", Theme.NvGreenBright);
                }
            };

            app.Run();
        }

        private static void LogCrash(Exception ex)
        {
            if (ex == null) return;
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShadowCap");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "crash.log"),
                    DateTime.Now.ToString("u") + Environment.NewLine + ex.ToString() + Environment.NewLine + "---" + Environment.NewLine);
            }
            catch { }
        }

        private void InitHotkeyWindow()
        {
            HwndSourceParameters p = new HwndSourceParameters("ShadowCapHotkeySink");
            p.Width = 0;
            p.Height = 0;
            p.WindowStyle = 0;
            _hotkeyHwnd = new HwndSource(p);
            _hotkeyHwnd.AddHook(HotkeyWndProc);
        }

        private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeInterop.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                handled = true;
                switch (id)
                {
                    case HK_TOGGLE_OVERLAY: ToggleOverlay(); break;
                    case HK_TOGGLE_RECORD: ToggleRecording(); break;
                    case HK_SAVE_REPLAY: SaveReplay(); break;
                    case HK_TOGGLE_REPLAY: ToggleReplayBuffer(); break;
                    case HK_SCREENSHOT: TakeScreenshot(); break;
                    case HK_TOGGLE_MIC: ToggleMicMute(); break;
                }
            }
            return IntPtr.Zero;
        }

        private void RegisterAllHotkeys()
        {
            if (_hotkeyHwnd == null) return;
            IntPtr h = _hotkeyHwnd.Handle;
            UnregisterAllHotkeys();

            RegisterOne(h, HK_TOGGLE_OVERLAY, _config.KeyToggleOverlay);
            RegisterOne(h, HK_TOGGLE_RECORD, _config.KeyToggleRecord);
            RegisterOne(h, HK_SAVE_REPLAY, _config.KeySaveReplay);
            RegisterOne(h, HK_TOGGLE_REPLAY, _config.KeyToggleReplay);
            RegisterOne(h, HK_SCREENSHOT, _config.KeyScreenshot);
            RegisterOne(h, HK_TOGGLE_MIC, _config.KeyToggleMic);
        }

        private static void RegisterOne(IntPtr h, int id, HotkeyBinding b)
        {
            if (b == null || b.VirtualKey == 0) return;
            NativeInterop.RegisterHotKey(h, id, b.Modifiers | NativeInterop.MOD_NOREPEAT, b.VirtualKey);
        }

        private void UnregisterAllHotkeys()
        {
            if (_hotkeyHwnd == null) return;
            IntPtr h = _hotkeyHwnd.Handle;
            int[] ids = new[] { HK_TOGGLE_OVERLAY, HK_TOGGLE_RECORD, HK_SAVE_REPLAY, HK_TOGGLE_REPLAY, HK_SCREENSHOT, HK_TOGGLE_MIC };
            foreach (int id in ids) NativeInterop.UnregisterHotKey(h, id);
        }

        private void InitTrayIcon(System.Windows.Application app)
        {
            _trayIcon = new NotifyIcon
            {
                Icon = CreateAppIcon(),
                Text = "ShadowCap (" + _config.KeyToggleOverlay + ")",
                Visible = true
            };

            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem openItem = new ToolStripMenuItem("Open Overlay (" + _config.KeyToggleOverlay + ")");
            openItem.Click += delegate { ToggleOverlay(); };

            _trayReplayItem = new ToolStripMenuItem("Enable Instant Replay");
            _trayReplayItem.Click += delegate { ToggleReplayBuffer(); };

            _traySaveReplayItem = new ToolStripMenuItem("Save Instant Replay (" + _config.KeySaveReplay + ")");
            _traySaveReplayItem.Click += delegate { SaveReplay(); };

            _trayRecordItem = new ToolStripMenuItem("Start Recording (" + _config.KeyToggleRecord + ")");
            _trayRecordItem.Click += delegate { ToggleRecording(); };

            ToolStripMenuItem shotItem = new ToolStripMenuItem("Screenshot (" + _config.KeyScreenshot + ")");
            shotItem.Click += delegate { TakeScreenshot(); };

            ToolStripMenuItem folderItem = new ToolStripMenuItem("Open Captures Folder");
            folderItem.Click += delegate
            {
                try
                {
                    Directory.CreateDirectory(_config.OutputDirectory);
                    Process.Start("explorer.exe", _config.OutputDirectory);
                }
                catch { }
            };

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit ShadowCap");
            exitItem.Click += delegate { ExitApp(app); };

            menu.Items.Add(openItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_trayReplayItem);
            menu.Items.Add(_traySaveReplayItem);
            menu.Items.Add(_trayRecordItem);
            menu.Items.Add(shotItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(folderItem);
            menu.Items.Add(exitItem);

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += delegate { ToggleOverlay(); };
            UpdateTrayLabels();
        }

        private void UpdateTrayLabels()
        {
            if (_trayIcon == null) return;
            _trayReplayItem.Text = (_engine.IsReplayActive ? "Disable Instant Replay" : "Enable Instant Replay") + " (" + _config.KeyToggleReplay + ")";
            _traySaveReplayItem.Text = "Save Last " + _config.ReplayDurationSeconds + "s (" + _config.KeySaveReplay + ")";
            _traySaveReplayItem.Enabled = _engine.IsReplayActive;
            _trayRecordItem.Text = (_engine.IsRecording ? "Stop Recording" : "Start Recording") + " (" + _config.KeyToggleRecord + ")";
        }

        private void UpdateHud()
        {
            _hud.UpdateStatus(_config, _engine.IsRecording, _engine.RecordingElapsed, _engine.IsReplayActive);
        }

        private void ToggleOverlay()
        {
            if (_overlay.IsVisible)
            {
                _overlay.Hide();
            }
            else
            {
                _overlay.RefreshSources();
                _overlay.Show();
                _overlay.Activate();
            }
        }

        private async void ToggleRecording()
        {
            if (_engine.IsRecording)
            {
                string saved = await _engine.StopRecordingAsync();
                if (!string.IsNullOrEmpty(saved))
                {
                    ShowToast("Recording Saved", Path.GetFileName(saved), Theme.NvGreenBright);
                    if (_overlay.IsVisible) _overlay.LoadGalleryAsync();
                }
            }
            else
            {
                if (_engine.StartRecording())
                {
                    ShowToast("Recording Started", _engine.ResolvedEncoderDisplayName + " | " + _config.Fps + " FPS", Theme.RecRed);
                }
            }
        }

        private async void ToggleReplayBuffer()
        {
            if (_engine.IsReplayActive)
            {
                await _engine.StopReplayBufferAsync();
                ShowToast("Instant Replay OFF", "Rolling buffer stopped", Theme.TextSecondary);
            }
            else
            {
                if (_engine.StartReplayBuffer())
                {
                    ShowToast("Instant Replay ON", "Buffering last " + _config.ReplayDurationSeconds + "s (" + _config.KeySaveReplay + " to save)", Theme.NvGreenBright);
                }
            }
        }

        private async void SaveReplay()
        {
            if (!_engine.IsReplayActive)
            {
                ShowToast("Instant Replay is OFF", "Enable Instant Replay first to buffer gameplay", Theme.AmberWarn);
                return;
            }
            string saved = await _engine.SaveInstantReplayAsync();
            if (!string.IsNullOrEmpty(saved))
            {
                ShowToast("Instant Replay Saved (" + _config.ReplayDurationSeconds + "s)", Path.GetFileName(saved), Theme.NvGreenBright);
                if (_overlay.IsVisible) _overlay.LoadGalleryAsync();
            }
            else
            {
                ShowToast("Buffering...", "Wait a couple seconds for initial segments to fill", Theme.AmberWarn);
            }
        }

        private async void TakeScreenshot()
        {
            string saved = await _engine.CaptureScreenshotAsync();
            if (!string.IsNullOrEmpty(saved))
            {
                if (_config.CopyScreenshotToClipboard)
                {
                    try
                    {
                        BitmapImage bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.UriSource = new Uri(saved, UriKind.Absolute);
                        bmp.EndInit();
                        System.Windows.Clipboard.SetImage(bmp);
                    }
                    catch { }
                }
                ShowToast("Screenshot Saved", Path.GetFileName(saved), Theme.ShotBlue);
                if (_overlay.IsVisible) _overlay.LoadGalleryAsync();
            }
            else
            {
                ShowToast("Screenshot Failed", "Unable to capture target source", Theme.RecRed);
            }
        }

        private void ToggleMicMute()
        {
            _config.MicAudioMuted = !_config.MicAudioMuted;
            _config.Save();
            _engine.ApplyLiveAudioSettings();
            _overlay.RefreshUiState();
            UpdateHud();
            ShowToast(
                _config.MicAudioMuted ? "Microphone Muted" : "Microphone Active",
                "Shortcut: " + _config.KeyToggleMic,
                _config.MicAudioMuted ? Theme.AmberWarn : Theme.NvGreenBright);
        }

        private void ShowToast(string title, string sub, System.Windows.Media.Brush accent)
        {
            if (!_config.ShowToasts) return;
            _toast.ShowNotification(title, sub, accent, _config.ExcludeOverlayFromCapture);
        }

        private void ExitApp(System.Windows.Application app)
        {
            _isExiting = true;
            try { if (_bgTimer != null) _bgTimer.Stop(); } catch { }
            UnregisterAllHotkeys();
            if (_hotkeyHwnd != null) { try { _hotkeyHwnd.Dispose(); } catch { } }
            if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
            _engine.Dispose();
            try { _hud.Close(); } catch { }
            try { _toast.Close(); } catch { }
            try { _overlay.Close(); } catch { }
            app.Shutdown();
        }

        private static Icon CreateAppIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(255, 18, 22, 29)))
                    using (SolidBrush green = new SolidBrush(Color.FromArgb(255, 118, 185, 0)))
                    {
                        g.FillEllipse(bg, 1, 1, 30, 30);
                        g.FillEllipse(green, 5, 5, 22, 22);
                        g.FillEllipse(bg, 11, 11, 10, 10);
                    }
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
    }
}
