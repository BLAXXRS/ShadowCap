using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace ShadowCap
{
    public enum CaptureTargetMode
    {
        Monitor = 0,
        Window = 1
    }

    public enum HudPosition
    {
        TopRight = 0,
        TopLeft = 1,
        BottomRight = 2,
        BottomLeft = 3,
        Hidden = 4
    }

    [DataContract]
    public class HotkeyBinding
    {
        [DataMember] public uint Modifiers { get; set; } // 1=Alt, 2=Ctrl, 4=Shift, 8=Win
        [DataMember] public uint VirtualKey { get; set; }

        public HotkeyBinding() { }
        public HotkeyBinding(uint mod, uint vk)
        {
            Modifiers = mod;
            VirtualKey = vk;
        }

        public HotkeyBinding Clone()
        {
            return new HotkeyBinding(Modifiers, VirtualKey);
        }

        public override string ToString()
        {
            return NativeInterop.FormatHotkey(Modifiers, VirtualKey);
        }
    }

    [DataContract]
    public class AppConfig
    {
        [DataMember] public string OutputDirectory { get; set; }
        [DataMember] public int CaptureMode { get; set; } // 0=Monitor, 1=Window
        [DataMember] public int MonitorIndex { get; set; }
        [DataMember] public string WindowTitleHint { get; set; }
        [DataMember] public string WindowExeHint { get; set; }
        [DataMember] public string Encoder { get; set; } // auto, h264_nvenc, hevc_nvenc, av1_nvenc, h264_qsv, libx264
        [DataMember] public int Fps { get; set; }
        [DataMember] public int ResolutionHeight { get; set; } // 0 = Native
        [DataMember] public int VideoBitrateMbps { get; set; }
        [DataMember] public bool CaptureCursor { get; set; }
        [DataMember] public bool ExcludeOverlayFromCapture { get; set; }

        [DataMember] public bool ReplayEnabledOnStartup { get; set; }
        [DataMember] public int ReplayDurationSeconds { get; set; }

        [DataMember] public bool SystemAudioEnabled { get; set; }
        [DataMember] public int SystemAudioVolume { get; set; } // 0..200
        [DataMember] public bool SystemAudioMuted { get; set; }
        [DataMember] public string SystemDeviceId { get; set; }

        [DataMember] public bool MicAudioEnabled { get; set; }
        [DataMember] public int MicAudioVolume { get; set; } // 0..200
        [DataMember] public bool MicAudioMuted { get; set; }
        [DataMember] public string MicDeviceId { get; set; }
        [DataMember] public bool SeparateAudioTracks { get; set; }
        [DataMember] public bool PushToTalk { get; set; }
        [DataMember] public uint PushToTalkKey { get; set; }

        [DataMember] public int HudPosition { get; set; }
        [DataMember] public bool ShowToasts { get; set; }
        [DataMember] public bool CopyScreenshotToClipboard { get; set; }
        [DataMember] public bool MinimizeToTrayOnClose { get; set; }
        [DataMember] public bool StartWithWindows { get; set; }
        [DataMember] public bool StartupInitialized { get; set; }

        [DataMember] public HotkeyBinding KeyToggleOverlay { get; set; }
        [DataMember] public HotkeyBinding KeyToggleRecord { get; set; }
        [DataMember] public HotkeyBinding KeySaveReplay { get; set; }
        [DataMember] public HotkeyBinding KeyToggleReplay { get; set; }
        [DataMember] public HotkeyBinding KeyScreenshot { get; set; }
        [DataMember] public HotkeyBinding KeyToggleMic { get; set; }

        public static string ConfigPath
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ShadowCap");
                return Path.Combine(dir, "config.json");
            }
        }

        public static AppConfig CreateDefault()
        {
            string videos = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                "ShadowCap");

            AppConfig c = new AppConfig();
            c.OutputDirectory = videos;
            c.CaptureMode = (int)CaptureTargetMode.Monitor;
            c.MonitorIndex = 0;
            c.WindowTitleHint = "";
            c.WindowExeHint = "";
            c.Encoder = "auto";
            c.Fps = 60;
            c.ResolutionHeight = 0;
            c.VideoBitrateMbps = 25;
            c.CaptureCursor = true;
            c.ExcludeOverlayFromCapture = true;

            c.ReplayEnabledOnStartup = false;
            c.ReplayDurationSeconds = 60;

            c.SystemAudioEnabled = true;
            c.SystemAudioVolume = 100;
            c.SystemAudioMuted = false;
            c.SystemDeviceId = "";

            c.MicAudioEnabled = true;
            c.MicAudioVolume = 100;
            c.MicAudioMuted = false;
            c.MicDeviceId = "";
            c.SeparateAudioTracks = false;
            c.PushToTalk = false;
            c.PushToTalkKey = 0x56; // V

            c.HudPosition = (int)ShadowCap.HudPosition.TopRight;
            c.ShowToasts = true;
            c.CopyScreenshotToClipboard = true;
            c.MinimizeToTrayOnClose = true;
            c.StartWithWindows = true;
            c.StartupInitialized = true;

            c.KeyToggleOverlay = new HotkeyBinding(1, 0x5A);       // Alt + Z
            c.KeyToggleRecord = new HotkeyBinding(1, 0x78);        // Alt + F9
            c.KeySaveReplay = new HotkeyBinding(1, 0x79);          // Alt + F10
            c.KeyToggleReplay = new HotkeyBinding(1 | 4, 0x52);    // Alt + Shift + R
            c.KeyScreenshot = new HotkeyBinding(1, 0x70);          // Alt + F1
            c.KeyToggleMic = new HotkeyBinding(1, 0x4D);           // Alt + M
            return c;
        }

        public void EnsureDefaults()
        {
            AppConfig def = CreateDefault();
            if (string.IsNullOrWhiteSpace(OutputDirectory)) OutputDirectory = def.OutputDirectory;
            if (string.IsNullOrWhiteSpace(Encoder)) Encoder = def.Encoder;
            if (Fps <= 0) Fps = 60;
            if (VideoBitrateMbps <= 0) VideoBitrateMbps = 25;
            if (ReplayDurationSeconds <= 0) ReplayDurationSeconds = 60;
            if (SystemAudioVolume < 0 || SystemAudioVolume > 200) SystemAudioVolume = 100;
            if (MicAudioVolume < 0 || MicAudioVolume > 200) MicAudioVolume = 100;
            if (PushToTalkKey == 0) PushToTalkKey = def.PushToTalkKey;
            if (KeyToggleOverlay == null || KeyToggleOverlay.VirtualKey == 0) KeyToggleOverlay = def.KeyToggleOverlay;
            if (KeyToggleRecord == null || KeyToggleRecord.VirtualKey == 0) KeyToggleRecord = def.KeyToggleRecord;
            if (KeySaveReplay == null || KeySaveReplay.VirtualKey == 0) KeySaveReplay = def.KeySaveReplay;
            if (KeyToggleReplay == null || KeyToggleReplay.VirtualKey == 0) KeyToggleReplay = def.KeyToggleReplay;
            if (KeyScreenshot == null || KeyScreenshot.VirtualKey == 0) KeyScreenshot = def.KeyScreenshot;
            if (KeyToggleMic == null || KeyToggleMic.VirtualKey == 0) KeyToggleMic = def.KeyToggleMic;
            if (!StartupInitialized)
            {
                StartWithWindows = true;
                StartupInitialized = true;
            }
        }

        public static AppConfig Load()
        {
            try
            {
                string path = ConfigPath;
                if (File.Exists(path))
                {
                    using (FileStream fs = File.OpenRead(path))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(AppConfig));
                        AppConfig cfg = ser.ReadObject(fs) as AppConfig;
                        if (cfg != null)
                        {
                            cfg.EnsureDefaults();
                            return cfg;
                        }
                    }
                }
            }
            catch { }
            return CreateDefault();
        }

        public void Save()
        {
            try
            {
                string path = ConfigPath;
                string dir = Path.GetDirectoryName(path);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(AppConfig));
                    ser.WriteObject(ms, this);
                    File.WriteAllBytes(path, ms.ToArray());
                }
            }
            catch { }
        }
    }

    public class MonitorInfoItem
    {
        public int Index { get; set; }
        public string Name { get; set; }
        public int Left { get; set; }
        public int Top { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public bool IsPrimary { get; set; }
        public IntPtr HMonitor { get; set; }

        public string DisplayLabel
        {
            get
            {
                string prim = IsPrimary ? " (Primary)" : "";
                return string.Format("Display {0}{1} - {2}x{3}", Index + 1, prim, Width, Height);
            }
        }
    }

    public class WindowTargetItem
    {
        public IntPtr Hwnd { get; set; }
        public string Title { get; set; }
        public string ProcessName { get; set; }

        public string DisplayLabel
        {
            get
            {
                string t = Title ?? "";
                if (t.Length > 48) t = t.Substring(0, 45) + "...";
                return string.Format("[{0}] {1}", ProcessName, t);
            }
        }
    }

    public class AudioDeviceItem
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool IsDefault { get; set; }
        public bool IsRender { get; set; }

        public string DisplayLabel
        {
            get { return string.IsNullOrEmpty(Id) ? "Default System Device" : Name; }
        }
    }

    public class EncoderOption
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public bool IsHardware { get; set; }
    }

    public class ClipItem
    {
        public string FilePath { get; set; }
        public string FileName { get; set; }
        public string Category { get; set; } // Video, Replay, Screenshot
        public DateTime CreatedAt { get; set; }
        public long SizeBytes { get; set; }
        public double DurationSeconds { get; set; }
        public string ThumbnailPath { get; set; }
        public bool IsImage { get; set; }

        public string SizeText
        {
            get
            {
                if (SizeBytes >= 1024L * 1024L * 1024L)
                    return string.Format("{0:0.00} GB", SizeBytes / (1024.0 * 1024.0 * 1024.0));
                if (SizeBytes >= 1024L * 1024L)
                    return string.Format("{0:0.0} MB", SizeBytes / (1024.0 * 1024.0));
                return string.Format("{0:0} KB", SizeBytes / 1024.0);
            }
        }

        public string DurationText
        {
            get
            {
                if (IsImage) return "IMG";
                if (DurationSeconds <= 0) return "--:--";
                TimeSpan ts = TimeSpan.FromSeconds(DurationSeconds);
                if (ts.TotalHours >= 1)
                    return string.Format("{0:00}:{1:00}:{2:00}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
                return string.Format("{0:00}:{1:00}", ts.Minutes, ts.Seconds);
            }
        }
    }
}
