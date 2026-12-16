using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Ellipse = System.Windows.Shapes.Ellipse;
using Microsoft.Win32;

namespace ShadowCapSetup
{
    public class SetupProgram
    {
        public const string AppVersion = "1.0.0";
        private const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ShadowCap";
        private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        [STAThread]
        public static int Main(string[] args)
        {
            bool uninstall = false;
            bool silent = false;
            string customDir = null;

            string exeName = Path.GetFileNameWithoutExtension(Assembly.GetExecutingAssembly().Location);
            if (string.Equals(exeName, "Uninstall", StringComparison.OrdinalIgnoreCase))
            {
                uninstall = true;
            }

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "/uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    uninstall = true;
                }
                else if (string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(a, "/S", StringComparison.OrdinalIgnoreCase))
                {
                    silent = true;
                }
                else if (a.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase))
                {
                    customDir = a.Substring(6).Trim('"');
                }
            }

            if (silent)
            {
                if (uninstall)
                {
                    string dir = customDir ?? Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                    PerformUninstall(dir, true);
                    return 0;
                }
                else
                {
                    string dir = customDir ?? GetDefaultInstallDir();
                    PerformInstall(dir, true, true, true, false);
                    return 0;
                }
            }

            Application app = new Application();
            SetupWindow win = new SetupWindow(uninstall, customDir ?? (uninstall ? Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) : GetDefaultInstallDir()));
            app.Run(win);
            return 0;
        }

        public static string GetDefaultInstallDir()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs", "ShadowCap");
        }

        public static string FindFfmpeg()
        {
            string[] extra = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Links\ffmpeg.exe"),
                @"C:\ffmpeg\bin\ffmpeg.exe"
            };
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string c = Path.Combine(dir.Trim(), "ffmpeg.exe");
                    if (File.Exists(c)) return c;
                }
                catch { }
            }
            foreach (string p in extra)
            {
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static void StopRunningShadowCap()
        {
            try
            {
                foreach (Process p in Process.GetProcessesByName("ShadowCap"))
                {
                    try
                    {
                        p.Kill();
                        p.WaitForExit(3000);
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            Thread.Sleep(250);
        }

        public static void PerformInstall(string installDir, bool desktopShortcut, bool startMenuShortcut, bool startWithWindows, bool launchAfter)
        {
            StopRunningShadowCap();

            Directory.CreateDirectory(installDir);
            string exeDest = Path.Combine(installDir, "ShadowCap.exe");
            string uninstDest = Path.Combine(installDir, "Uninstall.exe");

            // Extract embedded ShadowCap.exe resource
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream res = asm.GetManifestResourceStream("ShadowCap.exe"))
            {
                if (res == null) throw new InvalidOperationException("Embedded ShadowCap.exe payload missing.");
                using (FileStream fs = new FileStream(exeDest, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    res.CopyTo(fs);
                }
            }

            // Copy setup executable as Uninstall.exe
            string selfPath = asm.Location;
            if (!string.Equals(Path.GetFullPath(selfPath), Path.GetFullPath(uninstDest), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfPath, uninstDest, true);
            }

            // Shortcuts
            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string desktopLnk = Path.Combine(desktopDir, "ShadowCap.lnk");
            if (desktopShortcut)
            {
                CreateShortcut(desktopLnk, exeDest, "", installDir, "ShadowCap - Lightweight Hardware Screen Recorder");
            }
            else
            {
                try { if (File.Exists(desktopLnk)) File.Delete(desktopLnk); } catch { }
            }

            string startMenuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                "ShadowCap");
            if (startMenuShortcut)
            {
                Directory.CreateDirectory(startMenuDir);
                CreateShortcut(Path.Combine(startMenuDir, "ShadowCap.lnk"), exeDest, "", installDir, "ShadowCap");
                CreateShortcut(Path.Combine(startMenuDir, "Uninstall ShadowCap.lnk"), uninstDest, "--uninstall", installDir, "Uninstall ShadowCap");
            }
            else
            {
                try { if (Directory.Exists(startMenuDir)) Directory.Delete(startMenuDir, true); } catch { }
            }

            // Start with Windows
            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.CreateSubKey(RunRegPath))
                {
                    if (runKey != null)
                    {
                        if (startWithWindows)
                            runKey.SetValue("ShadowCap", "\"" + exeDest + "\" --tray");
                        else
                            runKey.DeleteValue("ShadowCap", false);
                    }
                }
            }
            catch { }

            // Windows Apps & Features Uninstall Entry
            try
            {
                long sizeKb = new FileInfo(exeDest).Length / 1024;
                using (RegistryKey uKey = Registry.CurrentUser.CreateSubKey(UninstallRegPath))
                {
                    if (uKey != null)
                    {
                        uKey.SetValue("DisplayName", "ShadowCap");
                        uKey.SetValue("DisplayVersion", AppVersion);
                        uKey.SetValue("Publisher", "ShadowCap");
                        uKey.SetValue("InstallLocation", installDir);
                        uKey.SetValue("DisplayIcon", exeDest + ",0");
                        uKey.SetValue("UninstallString", "\"" + uninstDest + "\" --uninstall");
                        uKey.SetValue("QuietUninstallString", "\"" + uninstDest + "\" --uninstall --silent");
                        uKey.SetValue("NoModify", 1, RegistryValueKind.DWord);
                        uKey.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                        uKey.SetValue("EstimatedSize", (int)Math.Max(150, sizeKb * 2), RegistryValueKind.DWord);
                    }
                }
            }
            catch { }

            if (launchAfter && File.Exists(exeDest))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(exeDest) { WorkingDirectory = installDir, UseShellExecute = true });
                }
                catch { }
            }
        }

        public static void PerformUninstall(string installDir, bool scheduleSelfDelete)
        {
            StopRunningShadowCap();

            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                {
                    if (runKey != null) runKey.DeleteValue("ShadowCap", false);
                }
            }
            catch { }

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallRegPath, false);
            }
            catch { }

            try
            {
                string desktopLnk = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "ShadowCap.lnk");
                if (File.Exists(desktopLnk)) File.Delete(desktopLnk);
            }
            catch { }

            try
            {
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    "ShadowCap");
                if (Directory.Exists(startMenuDir)) Directory.Delete(startMenuDir, true);
            }
            catch { }

            try
            {
                string exePath = Path.Combine(installDir, "ShadowCap.exe");
                if (File.Exists(exePath)) File.Delete(exePath);
            }
            catch { }

            if (scheduleSelfDelete && !string.IsNullOrEmpty(installDir) && Directory.Exists(installDir))
            {
                try
                {
                    string cmdArgs = string.Format("/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{0}\"", installDir);
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "cmd.exe",
                        Arguments = cmdArgs,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    });
                }
                catch { }
            }
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string args, string workingDir, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { shortcutPath });
            Type scType = shortcut.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
            scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { args ?? "" });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath + ",0" });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }
    }

    public class SetupWindow : Window
    {
        private static readonly SolidColorBrush BgWin = BrushHex("#FF0D0F14");
        private static readonly SolidColorBrush BgCard = BrushHex("#FF161A22");
        private static readonly SolidColorBrush BgInput = BrushHex("#FF11141B");
        private static readonly SolidColorBrush BorderCol = BrushHex("#FF2A3140");
        private static readonly SolidColorBrush NvGreen = BrushHex("#FF76B900");
        private static readonly SolidColorBrush NvGreenBright = BrushHex("#FF8EE000");
        private static readonly SolidColorBrush RecRed = BrushHex("#FFEF4444");
        private static readonly SolidColorBrush Amber = BrushHex("#FFF59E0B");
        private static readonly SolidColorBrush TextPrim = BrushHex("#FFF3F4F6");
        private static readonly SolidColorBrush TextSec = BrushHex("#FF9CA3AF");

        private readonly bool _isUninstall;
        private readonly string _initialDir;
        private TextBox _dirBox;
        private CheckBox _chkDesktop;
        private CheckBox _chkStartMenu;
        private CheckBox _chkStartup;
        private CheckBox _chkLaunch;
        private TextBlock _ffmpegStatus;
        private Button _installFfmpegBtn;
        private Button _primaryBtn;
        private TextBlock _statusText;
        private StackPanel _bodyPanel;

        public SetupWindow(bool isUninstall, string initialDir)
        {
            _isUninstall = isUninstall;
            _initialDir = initialDir;

            Title = isUninstall ? "Uninstall ShadowCap" : "ShadowCap Setup";
            Width = 540;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;

            BuildUi();
        }

        private static SolidColorBrush BrushHex(string hex)
        {
            SolidColorBrush b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        private void BuildUi()
        {
            Border outer = new Border
            {
                Background = BgWin,
                BorderBrush = BrushHex("#FF374151"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(22)
            };

            StackPanel root = new StackPanel();

            // Header
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.LeftButton == MouseButtonState.Pressed) { try { DragMove(); } catch { } }
            };

            StackPanel brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border badge = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(8),
                Background = _isUninstall ? RecRed : NvGreen,
                Margin = new Thickness(0, 0, 12, 0),
                Child = new Ellipse { Width = 12, Height = 12, Fill = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            StackPanel titles = new StackPanel();
            titles.Children.Add(MakeText(_isUninstall ? "Uninstall ShadowCap" : "ShadowCap Installer", 16, FontWeights.Bold, TextPrim));
            titles.Children.Add(MakeText("Version " + SetupProgram.AppVersion + "  |  Hardware Screen & Replay Recorder", 11.5, FontWeights.Normal, TextSec));
            brand.Children.Add(badge);
            brand.Children.Add(titles);
            header.Children.Add(brand);

            Button closeBtn = MakeButton("X", BgCard, TextSec, new Thickness(10, 5, 10, 5));
            closeBtn.Click += delegate { Close(); };
            Grid.SetColumn(closeBtn, 1);
            header.Children.Add(closeBtn);
            root.Children.Add(header);

            _bodyPanel = new StackPanel();
            if (_isUninstall)
                BuildUninstallBody();
            else
                BuildInstallBody();

            root.Children.Add(_bodyPanel);
            outer.Child = root;
            Content = outer;
        }

        private void BuildInstallBody()
        {
            // FFmpeg status card
            Grid ffGrid = new Grid();
            ffGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ffGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _ffmpegStatus = MakeText("Checking FFmpeg...", 12, FontWeights.SemiBold, TextPrim);
            _installFfmpegBtn = MakeButton("Install FFmpeg (winget)", BgInput, NvGreenBright, new Thickness(10, 5, 10, 5));
            _installFfmpegBtn.Visibility = Visibility.Collapsed;
            _installFfmpegBtn.Click += OnInstallFfmpegClick;
            Grid.SetColumn(_installFfmpegBtn, 1);
            ffGrid.Children.Add(_ffmpegStatus);
            ffGrid.Children.Add(_installFfmpegBtn);

            Border ffCard = new Border
            {
                Background = BgCard,
                BorderBrush = BorderCol,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 14),
                Child = ffGrid
            };
            _bodyPanel.Children.Add(ffCard);
            RefreshFfmpegStatus();

            // Install path
            _bodyPanel.Children.Add(MakeText("INSTALL LOCATION", 11, FontWeights.Bold, TextSec));
            Grid pathGrid = new Grid { Margin = new Thickness(0, 6, 0, 14) };
            pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pathGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _dirBox = new TextBox
            {
                Text = _initialDir,
                Background = BgInput,
                Foreground = TextPrim,
                CaretBrush = TextPrim,
                BorderBrush = BorderCol,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                FontSize = 12.5
            };
            Button browseBtn = MakeButton("Browse...", BgCard, TextPrim, new Thickness(12, 7, 12, 7));
            browseBtn.Margin = new Thickness(8, 0, 0, 0);
            browseBtn.Click += delegate
            {
                using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
                {
                    dlg.SelectedPath = _dirBox.Text;
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        string sel = dlg.SelectedPath;
                        if (!sel.EndsWith("ShadowCap", StringComparison.OrdinalIgnoreCase))
                            sel = System.IO.Path.Combine(sel, "ShadowCap");
                        _dirBox.Text = sel;
                    }
                }
            };
            Grid.SetColumn(browseBtn, 1);
            pathGrid.Children.Add(_dirBox);
            pathGrid.Children.Add(browseBtn);
            _bodyPanel.Children.Add(pathGrid);

            // Options card
            StackPanel opts = new StackPanel();
            _chkDesktop = MakeOptionCheck("Create Desktop shortcut", true);
            _chkStartMenu = MakeOptionCheck("Create Start Menu shortcuts", true);
            _chkStartup = MakeOptionCheck("Start ShadowCap with Windows (minimized to tray)", true);
            _chkLaunch = MakeOptionCheck("Launch ShadowCap after installation", true);

            opts.Children.Add(_chkDesktop);
            opts.Children.Add(_chkStartMenu);
            opts.Children.Add(_chkStartup);
            opts.Children.Add(_chkLaunch);

            _bodyPanel.Children.Add(new Border
            {
                Background = BgCard,
                BorderBrush = BorderCol,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 0, 0, 16),
                Child = opts
            });

            // Footer
            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _statusText = MakeText("Ready to install (~136 KB)", 11.5, FontWeights.Normal, TextSec);
            _primaryBtn = MakeButton("Install ShadowCap", NvGreen, Brushes.Black, new Thickness(18, 9, 18, 9));
            _primaryBtn.FontSize = 13;
            _primaryBtn.Click += OnInstallClick;
            Grid.SetColumn(_primaryBtn, 1);
            footer.Children.Add(_statusText);
            footer.Children.Add(_primaryBtn);
            _bodyPanel.Children.Add(footer);
        }

        private void BuildUninstallBody()
        {
            Border infoCard = new Border
            {
                Background = BgCard,
                BorderBrush = BorderCol,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 16),
                Child = MakeText(
                    "This will stop ShadowCap, remove shortcuts, remove the Windows startup entry, and delete program files from:\n\n" + _initialDir + "\n\nYour recorded videos and screenshots will NOT be deleted.",
                    12.5, FontWeights.Normal, TextPrim)
            };
            _bodyPanel.Children.Add(infoCard);

            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _statusText = MakeText("", 11.5, FontWeights.Normal, TextSec);
            _primaryBtn = MakeButton("Uninstall ShadowCap", RecRed, Brushes.White, new Thickness(18, 9, 18, 9));
            _primaryBtn.FontSize = 13;
            _primaryBtn.Click += OnUninstallClick;
            Grid.SetColumn(_primaryBtn, 1);
            footer.Children.Add(_statusText);
            footer.Children.Add(_primaryBtn);
            _bodyPanel.Children.Add(footer);
        }

        private void RefreshFfmpegStatus()
        {
            string ff = SetupProgram.FindFfmpeg();
            if (!string.IsNullOrEmpty(ff))
            {
                _ffmpegStatus.Text = "FFmpeg detected: Ready for hardware capture";
                _ffmpegStatus.Foreground = NvGreenBright;
                _installFfmpegBtn.Visibility = Visibility.Collapsed;
            }
            else
            {
                _ffmpegStatus.Text = "FFmpeg not found (required for recording)";
                _ffmpegStatus.Foreground = Amber;
                _installFfmpegBtn.Visibility = Visibility.Visible;
            }
        }

        private async void OnInstallFfmpegClick(object sender, RoutedEventArgs e)
        {
            _installFfmpegBtn.IsEnabled = false;
            _ffmpegStatus.Text = "Installing FFmpeg via winget...";
            _ffmpegStatus.Foreground = TextPrim;
            await Task.Run(delegate
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = "winget",
                        Arguments = "install -e --id Gyan.FFmpeg --accept-package-agreements --accept-source-agreements",
                        UseShellExecute = true
                    };
                    using (Process p = Process.Start(psi))
                    {
                        p.WaitForExit();
                    }
                }
                catch { }
            });
            _installFfmpegBtn.IsEnabled = true;
            RefreshFfmpegStatus();
        }

        private async void OnInstallClick(object sender, RoutedEventArgs e)
        {
            string dir = _dirBox.Text.Trim();
            if (string.IsNullOrEmpty(dir)) return;

            bool desktop = _chkDesktop.IsChecked == true;
            bool startMenu = _chkStartMenu.IsChecked == true;
            bool startup = _chkStartup.IsChecked == true;
            bool launch = _chkLaunch.IsChecked == true;

            _primaryBtn.IsEnabled = false;
            _statusText.Text = "Installing ShadowCap...";

            try
            {
                await Task.Run(delegate
                {
                    SetupProgram.PerformInstall(dir, desktop, startMenu, startup, launch);
                });
                _statusText.Text = "Installation complete!";
                _statusText.Foreground = NvGreenBright;
                _primaryBtn.Content = "Finish";
                _primaryBtn.IsEnabled = true;
                _primaryBtn.Click -= OnInstallClick;
                _primaryBtn.Click += delegate { Close(); };
            }
            catch (Exception ex)
            {
                _statusText.Text = "Install failed: " + ex.Message;
                _statusText.Foreground = RecRed;
                _primaryBtn.IsEnabled = true;
            }
        }

        private async void OnUninstallClick(object sender, RoutedEventArgs e)
        {
            _primaryBtn.IsEnabled = false;
            _statusText.Text = "Removing ShadowCap...";
            try
            {
                await Task.Run(delegate
                {
                    SetupProgram.PerformUninstall(_initialDir, true);
                });
                _statusText.Text = "Uninstalled successfully.";
                _statusText.Foreground = NvGreenBright;
                _primaryBtn.Content = "Close";
                _primaryBtn.IsEnabled = true;
                _primaryBtn.Background = BgCard;
                _primaryBtn.Click -= OnUninstallClick;
                _primaryBtn.Click += delegate { Close(); };
            }
            catch (Exception ex)
            {
                _statusText.Text = "Uninstall failed: " + ex.Message;
                _statusText.Foreground = RecRed;
                _primaryBtn.IsEnabled = true;
            }
        }

        private static TextBlock MakeText(string text, double size, FontWeight weight, Brush fg)
        {
            return new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = size,
                FontWeight = weight,
                Foreground = fg,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static CheckBox MakeOptionCheck(string label, bool isChecked)
        {
            return new CheckBox
            {
                Content = label,
                IsChecked = isChecked,
                Foreground = TextPrim,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12.5,
                Margin = new Thickness(0, 4, 0, 4),
                Cursor = Cursors.Hand
            };
        }

        private static Button MakeButton(string text, Brush bg, Brush fg, Thickness pad)
        {
            Button b = new Button
            {
                Content = text,
                Background = bg,
                Foreground = fg,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                Padding = pad,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            b.Template = tpl;
            return b;
        }
    }
}
