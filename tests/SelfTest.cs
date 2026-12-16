using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace ShadowCap
{
    public class SelfTest
    {
        public static int Main(string[] args)
        {
            NativeInterop.EnableDpiAwareness();
            string tempOut = Path.Combine(Path.GetTempPath(), "ShadowCap_Test_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(tempOut);
            try
            {
                Console.WriteLine("=== ShadowCap End-to-End Self-Test ===");

                List<MonitorInfoItem> mons = NativeInterop.GetMonitors();
                Console.WriteLine("Monitors found: " + mons.Count);
                foreach (MonitorInfoItem m in mons) Console.WriteLine("  " + m.DisplayLabel);

                List<WindowTargetItem> wins = NativeInterop.GetCapturableWindows();
                Console.WriteLine("Capturable windows found: " + wins.Count);

                List<AudioDeviceItem> renderDevs = AudioDeviceManager.GetDevices(true);
                List<AudioDeviceItem> micDevs = AudioDeviceManager.GetDevices(false);
                Console.WriteLine("Playback devices: " + renderDevs.Count + ", Mic devices: " + micDevs.Count);

                AppConfig cfg = AppConfig.CreateDefault();
                cfg.OutputDirectory = tempOut;
                cfg.ReplayDurationSeconds = 6;
                cfg.Fps = 30;

                using (CaptureEngine engine = new CaptureEngine(cfg))
                {
                    engine.ErrorOccurred += delegate(string err) { Console.WriteLine("ENGINE ERROR: " + err); };
                    Console.WriteLine("Resolved encoder: " + engine.ResolvedEncoder + " (" + engine.ResolvedEncoderDisplayName + ")");
                    Console.WriteLine("Available encoders: " + engine.AvailableEncoders.Count);

                    // 1. Screenshot test
                    Console.WriteLine("[1/4] Testing Screenshot...");
                    string shot = engine.CaptureScreenshotAsync().GetAwaiter().GetResult();
                    Console.WriteLine("Screenshot: " + (shot ?? "NULL") + " size=" + (shot != null && File.Exists(shot) ? new FileInfo(shot).Length : 0));
                    if (string.IsNullOrEmpty(shot) || !File.Exists(shot)) return 2;

                    // 2. Manual Recording test (Video + System WASAPI + Mic WASAPI)
                    Console.WriteLine("[2/4] Testing Recording (3.5s)...");
                    if (!engine.StartRecording()) return 3;
                    System.Threading.Thread.Sleep(3500);
                    string recPath = engine.StopRecordingAsync().GetAwaiter().GetResult();
                    Console.WriteLine("Recording: " + (recPath ?? "NULL") + " size=" + (recPath != null && File.Exists(recPath) ? new FileInfo(recPath).Length : 0));
                    if (string.IsNullOrEmpty(recPath) || !File.Exists(recPath) || new FileInfo(recPath).Length < 10000) return 4;
                    ProbeFile(engine.FfprobePath, recPath);

                    // 3. Trim test
                    Console.WriteLine("[3/4] Testing Fast Trim...");
                    string trimPath = engine.TrimClipAsync(recPath, 0.5, 2.5).GetAwaiter().GetResult();
                    Console.WriteLine("Trimmed: " + (trimPath ?? "NULL") + " size=" + (trimPath != null && File.Exists(trimPath) ? new FileInfo(trimPath).Length : 0));
                    if (string.IsNullOrEmpty(trimPath) || !File.Exists(trimPath)) return 5;
                    ProbeFile(engine.FfprobePath, trimPath);

                    // 4. Instant Replay ring buffer test
                    Console.WriteLine("[4/4] Testing Instant Replay (5.5s buffer -> Save)...");
                    if (!engine.StartReplayBuffer()) return 6;
                    System.Threading.Thread.Sleep(5500);
                    string repPath = engine.SaveInstantReplayAsync().GetAwaiter().GetResult();
                    Console.WriteLine("Replay saved: " + (repPath ?? "NULL") + " size=" + (repPath != null && File.Exists(repPath) ? new FileInfo(repPath).Length : 0));
                    engine.StopReplayBufferAsync().GetAwaiter().GetResult();
                    if (string.IsNullOrEmpty(repPath) || !File.Exists(repPath) || new FileInfo(repPath).Length < 10000) return 7;
                    ProbeFile(engine.FfprobePath, repPath);
                }

                Console.WriteLine("=== ALL TESTS PASSED ===");
                return 0;
            }
            finally
            {
                try { if (Directory.Exists(tempOut)) Directory.Delete(tempOut, true); } catch { }
            }
        }

        private static void ProbeFile(string ffprobe, string path)
        {
            ProcessStartInfo psi = new ProcessStartInfo
            {
                FileName = ffprobe,
                Arguments = "-v error -show_entries stream=codec_type,codec_name,width,height,sample_rate -show_entries format=duration -of compact \"" + path + "\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using (Process p = Process.Start(psi))
            {
                Console.WriteLine(p.StandardOutput.ReadToEnd().Trim());
                p.WaitForExit(3000);
            }
        }
    }
}
