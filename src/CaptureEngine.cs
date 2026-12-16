using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ShadowCap
{
    public class CaptureEngine : IDisposable
    {
        private AppConfig _config;
        private readonly object _stateLock = new object();

        // FFmpeg binary paths
        public string FfmpegPath { get; private set; }
        public string FfprobePath { get; private set; }
        public List<EncoderOption> AvailableEncoders { get; private set; }
        public string ResolvedEncoder { get; private set; }

        // Recording state
        private Process _recProcess;
        private WasapiStreamPump _recSysPump;
        private WasapiStreamPump _recMicPump;
        private DateTime _recStartTime;
        private string _recOutputPath;
        private StringBuilder _recErrorLog = new StringBuilder();
        public bool IsRecording { get; private set; }

        // Instant Replay state
        private Process _replayProcess;
        private WasapiStreamPump _replaySysPump;
        private WasapiStreamPump _replayMicPump;
        private string _replayBufferDir;
        private DateTime _replayStartTime;
        private StringBuilder _replayErrorLog = new StringBuilder();
        public bool IsReplayActive { get; private set; }

        // Idle meter pumps (active when overlay is open and not capturing)
        private WasapiStreamPump _meterSysPump;
        private WasapiStreamPump _meterMicPump;

        // Current target window (for Window capture mode)
        public IntPtr SelectedWindowHwnd { get; set; }

        public event Action StateChanged;
        public event Action<string> ErrorOccurred;

        public CaptureEngine(AppConfig config)
        {
            _config = config;
            AvailableEncoders = new List<EncoderOption>();
            LocateBinaries();
            ProbeEncoders();
        }

        public void UpdateConfig(AppConfig config)
        {
            _config = config;
            ResolveEncoder();
            ApplyLiveAudioSettings();
        }

        private void LocateBinaries()
        {
            FfmpegPath = FindExecutable("ffmpeg.exe", new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Links\ffmpeg.exe"),
                @"C:\ffmpeg\bin\ffmpeg.exe"
            });
            FfprobePath = FindExecutable("ffprobe.exe", new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Links\ffprobe.exe"),
                @"C:\ffmpeg\bin\ffprobe.exe"
            });
        }

        private static string FindExecutable(string name, string[] extraPaths)
        {
            string appDir = AppDomain.CurrentDomain.BaseDirectory;
            string local = Path.Combine(appDir, name);
            if (File.Exists(local)) return local;

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string dir in pathEnv.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string candidate = Path.Combine(dir.Trim(), name);
                    if (File.Exists(candidate)) return candidate;
                }
                catch { }
            }

            foreach (string p in extraPaths)
            {
                if (File.Exists(p)) return p;
            }
            return name;
        }

        private void ProbeEncoders()
        {
            AvailableEncoders.Clear();
            AvailableEncoders.Add(new EncoderOption { Id = "auto", Label = "Auto (Best Hardware)", IsHardware = true });

            string output = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = FfmpegPath,
                    Arguments = "-hide_banner -encoders",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                }
            }
            catch { }

            AddIfPresentNoBlock(output, "h264_nvenc", "NVIDIA NVENC H.264", true);
            AddIfPresentNoBlock(output, "hevc_nvenc", "NVIDIA NVENC HEVC", true);
            AddIfPresentNoBlock(output, "h264_qsv", "Intel QuickSync H.264", true);
            AddIfPresentNoBlock(output, "h264_amf", "AMD AMF H.264", true);
            AddIfPresentNoBlock(output, "libx264", "CPU x264 (Software)", false);

            if (AvailableEncoders.Count == 1)
            {
                AvailableEncoders.Add(new EncoderOption { Id = "libx264", Label = "CPU x264 (Software)", IsHardware = false });
            }

            ResolveEncoder();

            // Verify hardware encoders in the background so GUI opens instantaneously
            Task.Run(delegate
            {
                List<EncoderOption> current = AvailableEncoders;
                List<EncoderOption> verified = new List<EncoderOption>();
                bool changed = false;
                foreach (EncoderOption opt in current)
                {
                    if (!opt.IsHardware || opt.Id == "auto" || TestEncoderWorks(opt.Id))
                    {
                        verified.Add(opt);
                    }
                    else
                    {
                        changed = true;
                    }
                }
                if (changed)
                {
                    AvailableEncoders = verified;
                    ResolveEncoder();
                    RaiseStateChanged();
                }
            });
        }

        private void AddIfPresentNoBlock(string ffmpegEncodersOut, string id, string label, bool hw)
        {
            if (ffmpegEncodersOut.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                AvailableEncoders.Add(new EncoderOption { Id = id, Label = label, IsHardware = hw });
            }
        }

        private bool TestEncoderWorks(string encoderId)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = FfmpegPath,
                    Arguments = string.Format("-hide_banner -loglevel error -f lavfi -i color=c=black:s=256x256:r=30 -frames:v 1 -c:v {0} -f null -", encoderId),
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit(3500);
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        private void ResolveEncoder()
        {
            string requested = (_config.Encoder ?? "auto").ToLowerInvariant();
            if (requested != "auto" && AvailableEncoders.Any(e => e.Id == requested))
            {
                ResolvedEncoder = requested;
                return;
            }
            string[] priority = new[] { "h264_nvenc", "hevc_nvenc", "h264_qsv", "h264_amf", "libx264" };
            foreach (string id in priority)
            {
                if (AvailableEncoders.Any(e => e.Id == id))
                {
                    ResolvedEncoder = id;
                    return;
                }
            }
            ResolvedEncoder = "libx264";
        }

        public string ResolvedEncoderDisplayName
        {
            get
            {
                EncoderOption opt = AvailableEncoders.FirstOrDefault(e => e.Id == ResolvedEncoder);
                return opt != null ? opt.Label : ResolvedEncoder;
            }
        }

        public void EnsureMetering(bool active)
        {
            if (active && !IsRecording && !IsReplayActive)
            {
                if (_meterSysPump == null)
                {
                    _meterSysPump = new WasapiStreamPump(true, _config.SystemDeviceId, false);
                    ApplyPumpSettings(_meterSysPump, true);
                    _meterSysPump.Start();
                }
                if (_meterMicPump == null)
                {
                    _meterMicPump = new WasapiStreamPump(false, _config.MicDeviceId, false);
                    ApplyPumpSettings(_meterMicPump, false);
                    _meterMicPump.Start();
                }
            }
            else
            {
                StopMetering();
            }
        }

        public void RestartMetering()
        {
            StopMetering();
            EnsureMetering(true);
        }

        private void StopMetering()
        {
            if (_meterSysPump != null) { _meterSysPump.Dispose(); _meterSysPump = null; }
            if (_meterMicPump != null) { _meterMicPump.Dispose(); _meterMicPump = null; }
        }

        public float GetSystemAudioLevel()
        {
            if (_recSysPump != null) return _recSysPump.PeakLevel;
            if (_replaySysPump != null) return _replaySysPump.PeakLevel;
            if (_meterSysPump != null) return _meterSysPump.PeakLevel;
            return 0f;
        }

        public float GetMicAudioLevel()
        {
            if (_recMicPump != null) return _recMicPump.PeakLevel;
            if (_replayMicPump != null) return _replayMicPump.PeakLevel;
            if (_meterMicPump != null) return _meterMicPump.PeakLevel;
            return 0f;
        }

        public void ApplyLiveAudioSettings()
        {
            ApplyPumpSettings(_recSysPump, true);
            ApplyPumpSettings(_replaySysPump, true);
            ApplyPumpSettings(_meterSysPump, true);

            ApplyPumpSettings(_recMicPump, false);
            ApplyPumpSettings(_replayMicPump, false);
            ApplyPumpSettings(_meterMicPump, false);
        }

        public void TickPushToTalk()
        {
            if (!_config.PushToTalk) return;
            bool pttDown = NativeInterop.IsKeyDown(_config.PushToTalkKey);
            bool micMuted = _config.MicAudioMuted || !_config.MicAudioEnabled || !pttDown;
            if (_recMicPump != null) _recMicPump.Muted = micMuted;
            if (_replayMicPump != null) _replayMicPump.Muted = micMuted;
            if (_meterMicPump != null) _meterMicPump.Muted = micMuted;
        }

        private void ApplyPumpSettings(WasapiStreamPump pump, bool isSystem)
        {
            if (pump == null) return;
            if (isSystem)
            {
                pump.Gain = _config.SystemAudioVolume / 100f;
                pump.Muted = _config.SystemAudioMuted || !_config.SystemAudioEnabled;
            }
            else
            {
                pump.Gain = _config.MicAudioVolume / 100f;
                bool pttBlocked = _config.PushToTalk && !NativeInterop.IsKeyDown(_config.PushToTalkKey);
                pump.Muted = _config.MicAudioMuted || !_config.MicAudioEnabled || pttBlocked;
            }
        }

        private string BuildGfxCaptureSource()
        {
            int fps = Math.Max(15, Math.Min(120, _config.Fps));
            string cursor = _config.CaptureCursor ? "1" : "0";

            if (_config.CaptureMode == (int)CaptureTargetMode.Window)
            {
                IntPtr hwnd = SelectedWindowHwnd;
                if (hwnd != IntPtr.Zero)
                {
                    return string.Format("gfxcapture=hwnd={0}:max_framerate={1}:capture_cursor={2}:display_border=false",
                        hwnd.ToInt64(), fps, cursor);
                }
                if (!string.IsNullOrWhiteSpace(_config.WindowTitleHint))
                {
                    string escaped = _config.WindowTitleHint.Replace(":", "\\:").Replace("'", "\\'");
                    return string.Format("gfxcapture=window_title='{0}':max_framerate={1}:capture_cursor={2}:display_border=false",
                        escaped, fps, cursor);
                }
            }

            int monIdx = Math.Max(0, _config.MonitorIndex);
            return string.Format("gfxcapture=monitor_idx={0}:max_framerate={1}:capture_cursor={2}:display_border=false",
                monIdx, fps, cursor);
        }

        private string BuildVideoFilterChain()
        {
            StringBuilder vf = new StringBuilder("hwdownload,format=bgra");
            if (_config.ResolutionHeight > 0)
            {
                vf.AppendFormat(",scale=-2:{0}:flags=lanczos", _config.ResolutionHeight);
            }
            else
            {
                vf.Append(",scale=trunc(iw/2)*2:trunc(ih/2)*2");
            }
            vf.Append(",format=yuv420p");
            return vf.ToString();
        }

        private string BuildVideoEncoderArgs()
        {
            string enc = ResolvedEncoder ?? "libx264";
            int kbps = Math.Max(2000, _config.VideoBitrateMbps * 1000);
            int maxrate = (int)(kbps * 1.25);
            int bufsize = kbps * 2;
            int fps = Math.Max(15, Math.Min(120, _config.Fps));

            if (enc == "h264_nvenc" || enc == "hevc_nvenc")
            {
                return string.Format("-c:v {0} -preset p4 -tune hq -rc vbr -b:v {1}k -maxrate {2}k -bufsize {3}k -r {4} -g {5}",
                    enc, kbps, maxrate, bufsize, fps, fps * 2);
            }
            if (enc == "h264_qsv")
            {
                return string.Format("-c:v h264_qsv -preset veryfast -b:v {0}k -maxrate {1}k -bufsize {2}k -r {3} -g {4}",
                    kbps, maxrate, bufsize, fps, fps * 2);
            }
            if (enc == "h264_amf")
            {
                return string.Format("-c:v h264_amf -quality balanced -b:v {0}k -maxrate {1}k -bufsize {2}k -r {3} -g {4}",
                    kbps, maxrate, bufsize, fps, fps * 2);
            }
            return string.Format("-c:v libx264 -preset veryfast -tune zerolatency -b:v {0}k -maxrate {1}k -bufsize {2}k -r {3} -g {4}",
                kbps, maxrate, bufsize, fps, fps * 2);
        }

        private void BuildFfmpegCommand(
            string outputArgs,
            bool forReplaySegment,
            out string args,
            out WasapiStreamPump sysPump,
            out WasapiStreamPump micPump)
        {
            sysPump = null;
            micPump = null;

            bool useSys = _config.SystemAudioEnabled;
            bool useMic = _config.MicAudioEnabled;

            if (useSys)
            {
                sysPump = new WasapiStreamPump(true, _config.SystemDeviceId, true);
                ApplyPumpSettings(sysPump, true);
            }
            if (useMic)
            {
                micPump = new WasapiStreamPump(false, _config.MicDeviceId, true);
                ApplyPumpSettings(micPump, false);
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("-y -hide_banner -loglevel warning ");

            // Input 0: Video
            sb.AppendFormat("-f lavfi -i \"{0}\" ", BuildGfxCaptureSource());

            // Audio Pipe Inputs
            if (useSys)
                sb.AppendFormat("-f s16le -ar 48000 -ac 2 -i \"{0}\" ", sysPump.PipePath);
            if (useMic)
                sb.AppendFormat("-f s16le -ar 48000 -ac 2 -i \"{0}\" ", micPump.PipePath);

            // Filter & Stream Mapping
            string vf = BuildVideoFilterChain();
            if (useSys && useMic)
            {
                if (_config.SeparateAudioTracks)
                {
                    sb.AppendFormat("-vf \"{0}\" -map 0:v -map 1:a -map 2:a ", vf);
                }
                else
                {
                    sb.AppendFormat("-filter_complex \"[0:v]{0}[vout];[1:a][2:a]amix=inputs=2:duration=longest:dropout_transition=0:normalize=0[aout]\" -map \"[vout]\" -map \"[aout]\" ", vf);
                }
            }
            else if (useSys || useMic)
            {
                sb.AppendFormat("-vf \"{0}\" -map 0:v -map 1:a ", vf);
            }
            else
            {
                sb.AppendFormat("-vf \"{0}\" -map 0:v ", vf);
            }

            // Video encoder
            sb.Append(BuildVideoEncoderArgs());
            sb.Append(" ");

            if (forReplaySegment)
            {
                sb.Append("-force_key_frames \"expr:gte(t,n_forced*2)\" ");
            }

            // Audio encoder
            if (useSys || useMic)
            {
                sb.Append("-c:a aac -b:a 192k ");
                if (useSys && useMic && _config.SeparateAudioTracks && !forReplaySegment)
                {
                    sb.Append("-metadata:s:a:0 title=\"System Audio\" -metadata:s:a:1 title=\"Microphone\" ");
                }
            }

            sb.Append(outputArgs);
            args = sb.ToString();
        }

        public TimeSpan RecordingElapsed
        {
            get { return IsRecording ? (DateTime.UtcNow - _recStartTime) : TimeSpan.Zero; }
        }

        public long RecordingFileSizeBytes
        {
            get
            {
                if (!IsRecording || string.IsNullOrEmpty(_recOutputPath)) return 0;
                try
                {
                    if (File.Exists(_recOutputPath)) return new FileInfo(_recOutputPath).Length;
                }
                catch { }
                return 0;
            }
        }

        public string CurrentRecordingPath { get { return _recOutputPath; } }

        public bool StartRecording()
        {
            lock (_stateLock)
            {
                if (IsRecording) return true;
                StopMetering();

                try
                {
                    string videosDir = Path.Combine(_config.OutputDirectory, "Videos");
                    Directory.CreateDirectory(videosDir);
                    string fileName = string.Format("ShadowCap_{0:yyyy-MM-dd_HH-mm-ss}.mp4", DateTime.Now);
                    _recOutputPath = Path.Combine(videosDir, fileName);

                    string outArgs = string.Format("-movflags +frag_keyframe+empty_moov+default_base_moof \"{0}\"", _recOutputPath);
                    string args;
                    WasapiStreamPump sysPump, micPump;
                    BuildFfmpegCommand(outArgs, false, out args, out sysPump, out micPump);

                    _recSysPump = sysPump;
                    _recMicPump = micPump;
                    _recErrorLog.Clear();

                    if (_recSysPump != null) _recSysPump.Start();
                    if (_recMicPump != null) _recMicPump.Start();

                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = FfmpegPath,
                        Arguments = args,
                        UseShellExecute = false,
                        RedirectStandardInput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };

                    _recProcess = new Process();
                    _recProcess.StartInfo = psi;
                    _recProcess.EnableRaisingEvents = true;
                    _recProcess.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrEmpty(e.Data)) _recErrorLog.AppendLine(e.Data);
                    };
                    _recProcess.Exited += OnRecordingProcessExited;
                    _recProcess.Start();
                    _recProcess.BeginErrorReadLine();

                    _recStartTime = DateTime.UtcNow;
                    IsRecording = true;
                    RaiseStateChanged();
                    return true;
                }
                catch (Exception ex)
                {
                    CleanupRecordingPumps();
                    RaiseError("Failed to start recording: " + ex.Message);
                    return false;
                }
            }
        }

        private void OnRecordingProcessExited(object sender, EventArgs e)
        {
            bool unexpected = false;
            lock (_stateLock)
            {
                if (IsRecording && _recProcess != null && sender == _recProcess)
                {
                    unexpected = true;
                    IsRecording = false;
                    CleanupRecordingPumps();
                }
            }
            if (unexpected)
            {
                string err = _recErrorLog.ToString().Trim();
                RaiseStateChanged();
                if (!string.IsNullOrEmpty(err)) RaiseError("Recording stopped: " + err);
            }
        }

        public async Task<string> StopRecordingAsync()
        {
            Process proc;
            string outPath;
            lock (_stateLock)
            {
                if (!IsRecording) return null;
                IsRecording = false;
                proc = _recProcess;
                _recProcess = null;
                outPath = _recOutputPath;
            }

            await Task.Run(delegate
            {
                try
                {
                    if (proc != null && !proc.HasExited)
                    {
                        try
                        {
                            proc.StandardInput.WriteLine("q");
                            proc.StandardInput.Flush();
                        }
                        catch { }

                        if (!proc.WaitForExit(5000))
                        {
                            try { proc.Kill(); } catch { }
                        }
                    }
                }
                catch { }
                finally
                {
                    CleanupRecordingPumps();
                    if (proc != null) { try { proc.Dispose(); } catch { } }
                }
            });

            RaiseStateChanged();
            return File.Exists(outPath) ? outPath : null;
        }

        private void CleanupRecordingPumps()
        {
            if (_recSysPump != null) { _recSysPump.Dispose(); _recSysPump = null; }
            if (_recMicPump != null) { _recMicPump.Dispose(); _recMicPump = null; }
        }

        public bool StartReplayBuffer()
        {
            lock (_stateLock)
            {
                if (IsReplayActive) return true;
                StopMetering();

                try
                {
                    _replayBufferDir = Path.Combine(
                        Path.GetTempPath(),
                        "ShadowCap",
                        "Buffer_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    Directory.CreateDirectory(_replayBufferDir);

                    int segSeconds = 2;
                    int wrapCount = Math.Max(5, (_config.ReplayDurationSeconds / segSeconds) + 4);
                    string segPattern = Path.Combine(_replayBufferDir, "seg_%04d.ts");
                    string outArgs = string.Format("-f segment -segment_time {0} -segment_wrap {1} -reset_timestamps 1 \"{2}\"",
                        segSeconds, wrapCount, segPattern);

                    string args;
                    WasapiStreamPump sysPump, micPump;
                    BuildFfmpegCommand(outArgs, true, out args, out sysPump, out micPump);

                    _replaySysPump = sysPump;
                    _replayMicPump = micPump;
                    _replayErrorLog.Clear();

                    if (_replaySysPump != null) _replaySysPump.Start();
                    if (_replayMicPump != null) _replayMicPump.Start();

                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = FfmpegPath,
                        Arguments = args,
                        UseShellExecute = false,
                        RedirectStandardInput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };

                    _replayProcess = new Process();
                    _replayProcess.StartInfo = psi;
                    _replayProcess.EnableRaisingEvents = true;
                    _replayProcess.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (!string.IsNullOrEmpty(e.Data)) _replayErrorLog.AppendLine(e.Data);
                    };
                    _replayProcess.Exited += OnReplayProcessExited;
                    _replayProcess.Start();
                    _replayProcess.BeginErrorReadLine();

                    _replayStartTime = DateTime.UtcNow;
                    IsReplayActive = true;
                    RaiseStateChanged();
                    return true;
                }
                catch (Exception ex)
                {
                    CleanupReplayPumps();
                    RaiseError("Failed to start Instant Replay: " + ex.Message);
                    return false;
                }
            }
        }

        private void OnReplayProcessExited(object sender, EventArgs e)
        {
            bool unexpected = false;
            lock (_stateLock)
            {
                if (IsReplayActive && _replayProcess != null && sender == _replayProcess)
                {
                    unexpected = true;
                    IsReplayActive = false;
                    CleanupReplayPumps();
                }
            }
            if (unexpected)
            {
                string err = _replayErrorLog.ToString().Trim();
                RaiseStateChanged();
                if (!string.IsNullOrEmpty(err)) RaiseError("Instant Replay stopped: " + err);
            }
        }

        public async Task StopReplayBufferAsync()
        {
            Process proc;
            string bufDir;
            lock (_stateLock)
            {
                if (!IsReplayActive) return;
                IsReplayActive = false;
                proc = _replayProcess;
                _replayProcess = null;
                bufDir = _replayBufferDir;
                _replayBufferDir = null;
            }

            await Task.Run(delegate
            {
                try
                {
                    if (proc != null && !proc.HasExited)
                    {
                        try
                        {
                            proc.StandardInput.WriteLine("q");
                            proc.StandardInput.Flush();
                        }
                        catch { }
                        if (!proc.WaitForExit(3500))
                        {
                            try { proc.Kill(); } catch { }
                        }
                    }
                }
                catch { }
                finally
                {
                    CleanupReplayPumps();
                    if (proc != null) { try { proc.Dispose(); } catch { } }
                    if (!string.IsNullOrEmpty(bufDir))
                    {
                        try { if (Directory.Exists(bufDir)) Directory.Delete(bufDir, true); } catch { }
                    }
                }
            });

            RaiseStateChanged();
        }

        private void CleanupReplayPumps()
        {
            if (_replaySysPump != null) { _replaySysPump.Dispose(); _replaySysPump = null; }
            if (_replayMicPump != null) { _replayMicPump.Dispose(); _replayMicPump = null; }
        }

        public async Task<string> SaveInstantReplayAsync()
        {
            if (!IsReplayActive || string.IsNullOrEmpty(_replayBufferDir))
                return null;

            string bufferDir = _replayBufferDir;
            int targetSec = _config.ReplayDurationSeconds;
            string replaysDir = Path.Combine(_config.OutputDirectory, "Replays");
            Directory.CreateDirectory(replaysDir);
            string outPath = Path.Combine(replaysDir, string.Format("Replay_{0:yyyy-MM-dd_HH-mm-ss}.mp4", DateTime.Now));

            return await Task.Run(delegate
            {
                string snapDir = Path.Combine(Path.GetTempPath(), "ShadowCap", "Snap_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                try
                {
                    Directory.CreateDirectory(snapDir);
                    DirectoryInfo di = new DirectoryInfo(bufferDir);
                    FileInfo[] files = di.GetFiles("seg_*.ts")
                        .Where(f => f.Length > 1024)
                        .OrderBy(f => f.LastWriteTimeUtc)
                        .ToArray();

                    if (files.Length == 0) return null;

                    // Skip the active tail segment if it was just opened/written within 250ms and we have >1 segments
                    int usableCount = files.Length;
                    if (files.Length > 1 && (DateTime.UtcNow - files[files.Length - 1].LastWriteTimeUtc).TotalMilliseconds < 250)
                    {
                        usableCount = files.Length - 1;
                    }

                    int neededSegs = Math.Max(1, (int)Math.Ceiling(targetSec / 2.0));
                    int startIdx = Math.Max(0, usableCount - neededSegs);

                    List<string> concatLines = new List<string>();
                    for (int i = startIdx; i < usableCount; i++)
                    {
                        string destSeg = Path.Combine(snapDir, string.Format("part_{0:0000}.ts", i));
                        using (FileStream src = new FileStream(files[i].FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (FileStream dst = new FileStream(destSeg, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            src.CopyTo(dst);
                        }
                        if (new FileInfo(destSeg).Length > 1024)
                        {
                            concatLines.Add("file '" + destSeg.Replace("'", "'\\''") + "'");
                        }
                    }

                    if (concatLines.Count == 0) return null;

                    string listPath = Path.Combine(snapDir, "concat.txt");
                    File.WriteAllLines(listPath, concatLines.ToArray(), new UTF8Encoding(false));

                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = FfmpegPath,
                        Arguments = string.Format("-y -hide_banner -loglevel error -f concat -safe 0 -i \"{0}\" -c copy -movflags +faststart \"{1}\"",
                            listPath, outPath),
                        UseShellExecute = false,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };

                    using (Process p = Process.Start(psi))
                    {
                        p.WaitForExit(15000);
                        if (p.ExitCode == 0 && File.Exists(outPath))
                        {
                            return outPath;
                        }
                    }
                    return null;
                }
                catch
                {
                    return null;
                }
                finally
                {
                    try { if (Directory.Exists(snapDir)) Directory.Delete(snapDir, true); } catch { }
                }
            });
        }

        public async Task<string> CaptureScreenshotAsync()
        {
            string shotsDir = Path.Combine(_config.OutputDirectory, "Screenshots");
            Directory.CreateDirectory(shotsDir);
            string outPath = Path.Combine(shotsDir, string.Format("Screenshot_{0:yyyy-MM-dd_HH-mm-ss}.png", DateTime.Now));

            string src = BuildGfxCaptureSource();
            bool ok = await Task.Run(delegate
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = FfmpegPath,
                        Arguments = string.Format("-y -hide_banner -loglevel error -f lavfi -i \"{0}\" -frames:v 1 -vf \"hwdownload,format=bgra\" \"{1}\"",
                            src, outPath),
                        UseShellExecute = false,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };
                    using (Process p = Process.Start(psi))
                    {
                        p.WaitForExit(6000);
                        if (p.ExitCode == 0 && File.Exists(outPath)) return true;
                    }
                }
                catch { }

                // Fallback to GDI screen capture of target monitor
                try
                {
                    List<MonitorInfoItem> mons = NativeInterop.GetMonitors();
                    MonitorInfoItem m = (_config.MonitorIndex >= 0 && _config.MonitorIndex < mons.Count)
                        ? mons[_config.MonitorIndex]
                        : mons.FirstOrDefault();
                    if (m != null)
                    {
                        using (Bitmap bmp = new Bitmap(m.Width, m.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics g = Graphics.FromImage(bmp))
                            {
                                g.CopyFromScreen(m.Left, m.Top, 0, 0, new Size(m.Width, m.Height));
                            }
                            bmp.Save(outPath, ImageFormat.Png);
                            return true;
                        }
                    }
                }
                catch { }
                return false;
            });

            return ok ? outPath : null;
        }

        public List<ClipItem> LoadGalleryItems()
        {
            List<ClipItem> items = new List<ClipItem>();
            if (string.IsNullOrEmpty(_config.OutputDirectory) || !Directory.Exists(_config.OutputDirectory))
                return items;

            string[] exts = new[] { ".mp4", ".mkv", ".png", ".jpg" };
            try
            {
                foreach (string file in Directory.EnumerateFiles(_config.OutputDirectory, "*.*", SearchOption.AllDirectories))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (!exts.Contains(ext)) continue;
                    if (IsRecording && string.Equals(file, _recOutputPath, StringComparison.OrdinalIgnoreCase)) continue;

                    FileInfo fi = new FileInfo(file);
                    bool isImg = ext == ".png" || ext == ".jpg";
                    string cat = isImg ? "Screenshot" :
                        (file.IndexOf("Replays", StringComparison.OrdinalIgnoreCase) >= 0 || fi.Name.StartsWith("Replay_", StringComparison.OrdinalIgnoreCase)
                            ? "Instant Replay" : "Recording");

                    ClipItem item = new ClipItem
                    {
                        FilePath = file,
                        FileName = fi.Name,
                        Category = cat,
                        CreatedAt = fi.CreationTime,
                        SizeBytes = fi.Length,
                        IsImage = isImg,
                        ThumbnailPath = isImg ? file : GetCachedThumbPath(fi)
                    };
                    items.Add(item);
                }
            }
            catch { }

            return items.OrderByDescending(i => i.CreatedAt).Take(60).ToList();
        }

        private static string GetCachedThumbPath(FileInfo fi)
        {
            string thumbDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ShadowCap", "Thumbs");
            Directory.CreateDirectory(thumbDir);
            string key = Math.Abs((fi.FullName + "_" + fi.Length + "_" + fi.LastWriteTimeUtc.Ticks).GetHashCode()).ToString();
            return Path.Combine(thumbDir, key + ".jpg");
        }

        public async Task PopulateClipMetadataAsync(ClipItem item)
        {
            if (item == null || item.IsImage) return;
            await Task.Run(delegate
            {
                try
                {
                    // Duration via ffprobe
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = FfprobePath,
                        Arguments = string.Format("-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"{0}\"", item.FilePath),
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        CreateNoWindow = true
                    };
                    using (Process p = Process.Start(psi))
                    {
                        string outStr = p.StandardOutput.ReadToEnd().Trim();
                        p.WaitForExit(2500);
                        double dur;
                        if (double.TryParse(outStr, NumberStyles.Any, CultureInfo.InvariantCulture, out dur))
                            item.DurationSeconds = dur;
                    }
                }
                catch { }

                try
                {
                    if (!File.Exists(item.ThumbnailPath))
                    {
                        double seek = item.DurationSeconds > 2.0 ? 1.0 : 0.0;
                        ProcessStartInfo tpsi = new ProcessStartInfo
                        {
                            FileName = FfmpegPath,
                            Arguments = string.Format(CultureInfo.InvariantCulture,
                                "-y -hide_banner -loglevel error -ss {0:0.0} -i \"{1}\" -frames:v 1 -vf \"scale=320:-1\" \"{2}\"",
                                seek, item.FilePath, item.ThumbnailPath),
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        using (Process tp = Process.Start(tpsi))
                        {
                            tp.WaitForExit(3500);
                        }
                    }
                }
                catch { }
            });
        }

        public async Task<string> TrimClipAsync(string inputPath, double startSeconds, double endSeconds)
        {
            if (string.IsNullOrEmpty(inputPath) || !File.Exists(inputPath) || endSeconds <= startSeconds)
                return null;

            string dir = Path.GetDirectoryName(inputPath);
            string baseName = Path.GetFileNameWithoutExtension(inputPath);
            string outPath = Path.Combine(dir, string.Format("{0}_trim_{1:HHmmss}.mp4", baseName, DateTime.Now));

            return await Task.Run(delegate
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo
                    {
                        FileName = FfmpegPath,
                        Arguments = string.Format(CultureInfo.InvariantCulture,
                            "-y -hide_banner -loglevel error -ss {0:0.###} -to {1:0.###} -i \"{2}\" -c copy -avoid_negative_ts make_zero -movflags +faststart \"{3}\"",
                            startSeconds, endSeconds, inputPath, outPath),
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    using (Process p = Process.Start(psi))
                    {
                        p.WaitForExit(15000);
                        if (p.ExitCode == 0 && File.Exists(outPath)) return outPath;
                    }
                }
                catch { }
                return null;
            });
        }

        private void RaiseStateChanged()
        {
            Action h = StateChanged;
            if (h != null) h();
        }

        private void RaiseError(string msg)
        {
            Action<string> h = ErrorOccurred;
            if (h != null) h(msg);
        }

        public void Dispose()
        {
            StopMetering();
            if (IsRecording)
            {
                try { StopRecordingAsync().Wait(3000); } catch { }
            }
            if (IsReplayActive)
            {
                try { StopReplayBufferAsync().Wait(3000); } catch { }
            }
        }
    }
}
