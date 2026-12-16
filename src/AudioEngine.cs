using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;

namespace ShadowCap
{
    public static class WasapiInterop
    {
        public const int CLSCTX_ALL = 23;
        public const int STGM_READ = 0;
        public const uint DEVICE_STATE_ACTIVE = 0x00000001;
        public const uint AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
        public const int AUDCLNT_BUFFERFLAGS_SILENT = 0x2;

        public static readonly Guid CLSID_MMDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        public static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
        public static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317");

        public static readonly Guid KSDATAFORMAT_SUBTYPE_PCM = new Guid("00000001-0000-0010-8000-00aa00389b71");
        public static readonly Guid KSDATAFORMAT_SUBTYPE_IEEE_FLOAT = new Guid("00000003-0000-0010-8000-00aa00389b71");

        public enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
        public enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }
        public enum AUDCLNT_SHAREMODE { AUDCLNT_SHAREMODE_SHARED = 0 }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROPERTYKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        public static readonly PROPERTYKEY PKEY_Device_FriendlyName = new PROPERTYKEY
        {
            fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
            pid = 14
        };

        [StructLayout(LayoutKind.Sequential)]
        public struct PROPVARIANT
        {
            public ushort vt;
            public ushort wReserved1;
            public ushort wReserved2;
            public ushort wReserved3;
            public IntPtr p;
            public IntPtr p2;
        }

        [DllImport("ole32.dll")]
        public static extern int PropVariantClear(ref PROPVARIANT pvar);

        [StructLayout(LayoutKind.Sequential)]
        public struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WAVEFORMATEXTENSIBLE
        {
            public WAVEFORMATEX Format;
            public ushort wValidBitsPerSample;
            public uint dwChannelMask;
            public Guid SubFormat;
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(EDataFlow dataFlow, uint dwStateMask, out IMMDeviceCollection ppDevices);
            [PreserveSig]
            int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
            [PreserveSig]
            int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
            [PreserveSig]
            int RegisterEndpointNotificationCallback(IntPtr pClient);
            [PreserveSig]
            int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [ComImport]
        [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDeviceCollection
        {
            [PreserveSig]
            int GetCount(out uint pcDevices);
            [PreserveSig]
            int Item(uint nDevice, out IMMDevice ppDevice);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            [PreserveSig]
            int OpenPropertyStore(int stgmAccess, out IPropertyStore ppProperties);
            [PreserveSig]
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            [PreserveSig]
            int GetState(out uint pdwState);
        }

        [ComImport]
        [Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IPropertyStore
        {
            [PreserveSig]
            int GetCount(out uint cProps);
            [PreserveSig]
            int GetAt(uint iProp, out PROPERTYKEY pkey);
            [PreserveSig]
            int GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
            [PreserveSig]
            int SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
            [PreserveSig]
            int Commit();
        }

        [ComImport]
        [Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioClient
        {
            [PreserveSig]
            int Initialize(AUDCLNT_SHAREMODE ShareMode, uint StreamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr AudioSessionGuid);
            [PreserveSig]
            int GetBufferSize(out uint pNumBufferFrames);
            [PreserveSig]
            int GetStreamLatency(out long phnsLatency);
            [PreserveSig]
            int GetCurrentPadding(out uint pNumPaddingFrames);
            [PreserveSig]
            int IsFormatSupported(AUDCLNT_SHAREMODE ShareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
            [PreserveSig]
            int GetMixFormat(out IntPtr ppDeviceFormat);
            [PreserveSig]
            int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
            [PreserveSig]
            int Start();
            [PreserveSig]
            int Stop();
            [PreserveSig]
            int Reset();
            [PreserveSig]
            int SetEventHandle(IntPtr eventHandle);
            [PreserveSig]
            int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [ComImport]
        [Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioCaptureClient
        {
            [PreserveSig]
            int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);
            [PreserveSig]
            int ReleaseBuffer(uint numFramesRead);
            [PreserveSig]
            int GetNextPacketSize(out uint pNumFramesInNextPacket);
        }

        public static IMMDeviceEnumerator CreateEnumerator()
        {
            Type t = Type.GetTypeFromCLSID(CLSID_MMDeviceEnumerator);
            return (IMMDeviceEnumerator)Activator.CreateInstance(t);
        }

        public static string GetDeviceFriendlyName(IMMDevice dev)
        {
            if (dev == null) return "Unknown Device";
            try
            {
                IPropertyStore store;
                if (dev.OpenPropertyStore(STGM_READ, out store) == 0 && store != null)
                {
                    PROPERTYKEY key = PKEY_Device_FriendlyName;
                    PROPVARIANT pv;
                    if (store.GetValue(ref key, out pv) == 0)
                    {
                        string name = (pv.vt == 31 && pv.p != IntPtr.Zero)
                            ? Marshal.PtrToStringUni(pv.p)
                            : "Audio Device";
                        PropVariantClear(ref pv);
                        return name ?? "Audio Device";
                    }
                }
            }
            catch { }
            return "Audio Device";
        }
    }

    public class WasapiStreamPump : IDisposable
    {
        private readonly bool _isLoopback;
        private readonly string _deviceId;
        private readonly string _pipeName;
        private NamedPipeServerStream _pipe;
        private volatile bool _pipeConnected;
        private Thread _thread;
        private volatile bool _running;

        private readonly object _queueLock = new object();
        private readonly Queue<short> _sampleQueue = new Queue<short>(48000 * 2);

        public volatile float Gain = 1.0f;
        public volatile bool Muted = false;
        public volatile float PeakLevel = 0.0f;
        public string LastError { get; private set; }

        public string PipeName { get { return _pipeName; } }
        public string PipePath { get { return @"\\.\pipe\" + _pipeName; } }

        public WasapiStreamPump(bool isLoopback, string deviceId, bool createPipe)
        {
            _isLoopback = isLoopback;
            _deviceId = deviceId ?? "";
            if (createPipe)
            {
                _pipeName = (isLoopback ? "shadowcap_sys_" : "shadowcap_mic_") + Guid.NewGuid().ToString("N");
                _pipe = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.Out,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    65536,
                    65536);
            }
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(RunLoop);
            _thread.IsBackground = true;
            _thread.Priority = ThreadPriority.AboveNormal;
            _thread.Start();
        }

        private void RunLoop()
        {
            WasapiInterop.IMMDeviceEnumerator enumerator = null;
            WasapiInterop.IMMDevice device = null;
            WasapiInterop.IAudioClient audioClient = null;
            WasapiInterop.IAudioCaptureClient captureClient = null;
            IntPtr formatPtr = IntPtr.Zero;

            try
            {
                enumerator = WasapiInterop.CreateEnumerator();
                WasapiInterop.EDataFlow flow = _isLoopback
                    ? WasapiInterop.EDataFlow.eRender
                    : WasapiInterop.EDataFlow.eCapture;

                int hr;
                if (!string.IsNullOrEmpty(_deviceId))
                    hr = enumerator.GetDevice(_deviceId, out device);
                else
                    hr = enumerator.GetDefaultAudioEndpoint(flow, WasapiInterop.ERole.eMultimedia, out device);

                if (hr != 0 || device == null)
                {
                    LastError = "No audio device available.";
                    RunSilentPump();
                    return;
                }

                Guid iidAudioClient = WasapiInterop.IID_IAudioClient;
                object objClient;
                hr = device.Activate(ref iidAudioClient, WasapiInterop.CLSCTX_ALL, IntPtr.Zero, out objClient);
                if (hr != 0 || objClient == null)
                {
                    LastError = "Failed to activate audio client.";
                    RunSilentPump();
                    return;
                }
                audioClient = (WasapiInterop.IAudioClient)objClient;

                hr = audioClient.GetMixFormat(out formatPtr);
                if (hr != 0 || formatPtr == IntPtr.Zero)
                {
                    LastError = "Failed to read device mix format.";
                    RunSilentPump();
                    return;
                }

                WasapiInterop.WAVEFORMATEX wfx = (WasapiInterop.WAVEFORMATEX)Marshal.PtrToStructure(
                    formatPtr, typeof(WasapiInterop.WAVEFORMATEX));

                bool isFloat = false;
                if (wfx.wFormatTag == 3)
                {
                    isFloat = true;
                }
                else if (wfx.wFormatTag == 0xFFFE)
                {
                    WasapiInterop.WAVEFORMATEXTENSIBLE wfxe = (WasapiInterop.WAVEFORMATEXTENSIBLE)Marshal.PtrToStructure(
                        formatPtr, typeof(WasapiInterop.WAVEFORMATEXTENSIBLE));
                    isFloat = wfxe.SubFormat == WasapiInterop.KSDATAFORMAT_SUBTYPE_IEEE_FLOAT;
                }

                uint flags = _isLoopback ? WasapiInterop.AUDCLNT_STREAMFLAGS_LOOPBACK : 0;
                long hnsBuffer = 1000000; // 100ms
                hr = audioClient.Initialize(WasapiInterop.AUDCLNT_SHAREMODE.AUDCLNT_SHAREMODE_SHARED, flags, hnsBuffer, 0, formatPtr, IntPtr.Zero);
                if (hr != 0)
                {
                    LastError = "IAudioClient.Initialize failed: 0x" + hr.ToString("X8");
                    RunSilentPump();
                    return;
                }

                Guid iidCap = WasapiInterop.IID_IAudioCaptureClient;
                object objCap;
                hr = audioClient.GetService(ref iidCap, out objCap);
                if (hr != 0 || objCap == null)
                {
                    LastError = "Failed to get IAudioCaptureClient.";
                    RunSilentPump();
                    return;
                }
                captureClient = (WasapiInterop.IAudioCaptureClient)objCap;

                if (_pipe != null)
                {
                    IAsyncResult ar = _pipe.BeginWaitForConnection(null, null);
                    while (_running && !ar.AsyncWaitHandle.WaitOne(50)) { }
                    if (!_running) return;
                    _pipe.EndWaitForConnection(ar);
                    _pipeConnected = true;
                }

                audioClient.Start();

                int srcRate = (int)wfx.nSamplesPerSec;
                int srcChannels = Math.Max(1, (int)wfx.nChannels);
                int srcBits = (int)wfx.wBitsPerSample;

                Stopwatch sw = Stopwatch.StartNew();
                long totalFramesWritten = 0;
                double resamplePos = 0.0;
                double resampleStep = (double)srcRate / 48000.0;

                float prevL = 0f, prevR = 0f;
                byte[] outBytes = new byte[48000 * 4];

                while (_running)
                {
                    // Drain all pending WASAPI packets
                    uint packetLen = 0;
                    while (_running && captureClient.GetNextPacketSize(out packetLen) == 0 && packetLen > 0)
                    {
                        IntPtr dataPtr;
                        uint numFrames;
                        uint bufFlags;
                        ulong devPos, qpcPos;
                        if (captureClient.GetBuffer(out dataPtr, out numFrames, out bufFlags, out devPos, out qpcPos) != 0)
                            break;

                        bool silent = (bufFlags & WasapiInterop.AUDCLNT_BUFFERFLAGS_SILENT) != 0 || dataPtr == IntPtr.Zero;
                        int frameCount = (int)numFrames;

                        if (frameCount > 0)
                        {
                            float[] stereoSrc = new float[frameCount * 2];
                            if (!silent)
                            {
                                DecodeToStereoFloat(dataPtr, frameCount, srcChannels, srcBits, isFloat, stereoSrc);
                            }

                            lock (_queueLock)
                            {
                                if (srcRate == 48000)
                                {
                                    for (int i = 0; i < frameCount; i++)
                                    {
                                        EnqueueSamplePair(stereoSrc[i * 2], stereoSrc[i * 2 + 1]);
                                    }
                                }
                                else
                                {
                                    while (resamplePos < frameCount)
                                    {
                                        int idx0 = (int)resamplePos;
                                        double frac = resamplePos - idx0;
                                        float l0 = idx0 == 0 ? prevL : stereoSrc[(idx0 - 1) * 2];
                                        float r0 = idx0 == 0 ? prevR : stereoSrc[(idx0 - 1) * 2 + 1];
                                        float l1 = stereoSrc[idx0 * 2];
                                        float r1 = stereoSrc[idx0 * 2 + 1];
                                        float l = (float)(l0 + (l1 - l0) * frac);
                                        float r = (float)(r0 + (r1 - r0) * frac);
                                        EnqueueSamplePair(l, r);
                                        resamplePos += resampleStep;
                                    }
                                    resamplePos -= frameCount;
                                    prevL = stereoSrc[(frameCount - 1) * 2];
                                    prevR = stereoSrc[(frameCount - 1) * 2 + 1];
                                }

                                // Prevent unbounded latency buildup (>300ms)
                                int maxQueued = 48000 * 2 / 3;
                                while (_sampleQueue.Count > maxQueued)
                                {
                                    _sampleQueue.Dequeue();
                                    if (_sampleQueue.Count > 0) _sampleQueue.Dequeue();
                                }
                            }
                        }

                        captureClient.ReleaseBuffer(numFrames);
                    }

                    // Emit wall-clock paced 48kHz stereo PCM to keep A/V sync rock-solid
                    long targetTotalFrames = (long)(sw.Elapsed.TotalSeconds * 48000.0);
                    int framesToEmit = (int)(targetTotalFrames - totalFramesWritten);
                    if (framesToEmit > 0)
                    {
                        if (framesToEmit > 48000) framesToEmit = 48000;
                        int byteCount = framesToEmit * 4;
                        if (outBytes.Length < byteCount) outBytes = new byte[byteCount];

                        float localGain = Muted ? 0.0f : Gain;
                        float peak = 0.0f;

                        lock (_queueLock)
                        {
                            for (int f = 0; f < framesToEmit; f++)
                            {
                                short sL = 0, sR = 0;
                                if (_sampleQueue.Count >= 2)
                                {
                                    sL = _sampleQueue.Dequeue();
                                    sR = _sampleQueue.Dequeue();
                                }
                                if (Muted)
                                {
                                    sL = 0; sR = 0;
                                }
                                else if (Math.Abs(localGain - 1.0f) > 0.005f)
                                {
                                    int vL = (int)(sL * localGain);
                                    int vR = (int)(sR * localGain);
                                    if (vL > 32767) vL = 32767; else if (vL < -32768) vL = -32768;
                                    if (vR > 32767) vR = 32767; else if (vR < -32768) vR = -32768;
                                    sL = (short)vL;
                                    sR = (short)vR;
                                }

                                float absL = Math.Abs(sL / 32768f);
                                float absR = Math.Abs(sR / 32768f);
                                if (absL > peak) peak = absL;
                                if (absR > peak) peak = absR;

                                int bi = f * 4;
                                outBytes[bi] = (byte)(sL & 0xFF);
                                outBytes[bi + 1] = (byte)((sL >> 8) & 0xFF);
                                outBytes[bi + 2] = (byte)(sR & 0xFF);
                                outBytes[bi + 3] = (byte)((sR >> 8) & 0xFF);
                            }
                        }

                        PeakLevel = peak * 0.65f + PeakLevel * 0.35f;

                        if (_pipeConnected && _pipe != null && _pipe.IsConnected)
                        {
                            try
                            {
                                _pipe.Write(outBytes, 0, byteCount);
                            }
                            catch
                            {
                                _pipeConnected = false;
                                break;
                            }
                        }
                        totalFramesWritten += framesToEmit;
                    }

                    Thread.Sleep(8);
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            finally
            {
                try { if (audioClient != null) audioClient.Stop(); } catch { }
                if (formatPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(formatPtr);
                try { if (captureClient != null) Marshal.ReleaseComObject(captureClient); } catch { }
                try { if (audioClient != null) Marshal.ReleaseComObject(audioClient); } catch { }
                try { if (device != null) Marshal.ReleaseComObject(device); } catch { }
                try { if (enumerator != null) Marshal.ReleaseComObject(enumerator); } catch { }
                ClosePipe();
            }
        }

        private void RunSilentPump()
        {
            if (_pipe == null) return;
            try
            {
                IAsyncResult ar = _pipe.BeginWaitForConnection(null, null);
                while (_running && !ar.AsyncWaitHandle.WaitOne(50)) { }
                if (!_running) return;
                _pipe.EndWaitForConnection(ar);
                _pipeConnected = true;

                byte[] silence = new byte[48000 * 4];
                Stopwatch sw = Stopwatch.StartNew();
                long written = 0;
                while (_running && _pipe.IsConnected)
                {
                    long target = (long)(sw.Elapsed.TotalSeconds * 48000.0);
                    int emit = (int)(target - written);
                    if (emit > 0)
                    {
                        if (emit > 48000) emit = 48000;
                        _pipe.Write(silence, 0, emit * 4);
                        written += emit;
                    }
                    Thread.Sleep(10);
                }
            }
            catch { }
            finally { ClosePipe(); }
        }

        private void EnqueueSamplePair(float l, float r)
        {
            if (l > 1.0f) l = 1.0f; else if (l < -1.0f) l = -1.0f;
            if (r > 1.0f) r = 1.0f; else if (r < -1.0f) r = -1.0f;
            _sampleQueue.Enqueue((short)(l * 32767f));
            _sampleQueue.Enqueue((short)(r * 32767f));
        }

        private static unsafe void DecodeToStereoFloat(IntPtr dataPtr, int frames, int channels, int bits, bool isFloat, float[] dest)
        {
            byte* p = (byte*)dataPtr.ToPointer();
            int bytesPerSample = bits / 8;
            int stride = channels * bytesPerSample;

            for (int f = 0; f < frames; f++)
            {
                byte* fp = p + f * stride;
                float l = 0f, r = 0f;
                if (isFloat && bits == 32)
                {
                    float* fl = (float*)fp;
                    l = fl[0];
                    r = channels > 1 ? fl[1] : fl[0];
                }
                else if (!isFloat && bits == 16)
                {
                    short* s = (short*)fp;
                    l = s[0] / 32768f;
                    r = channels > 1 ? s[1] / 32768f : l;
                }
                else if (!isFloat && bits == 32)
                {
                    int* iv = (int*)fp;
                    l = iv[0] / 2147483648f;
                    r = channels > 1 ? iv[1] / 2147483648f : l;
                }
                else if (!isFloat && bits == 24)
                {
                    l = ReadPcm24(fp);
                    r = channels > 1 ? ReadPcm24(fp + 3) : l;
                }
                dest[f * 2] = l;
                dest[f * 2 + 1] = r;
            }
        }

        private static unsafe float ReadPcm24(byte* b)
        {
            int val = b[0] | (b[1] << 8) | ((sbyte)b[2] << 16);
            return val / 8388608f;
        }

        private void ClosePipe()
        {
            _pipeConnected = false;
            try
            {
                if (_pipe != null)
                {
                    _pipe.Dispose();
                    _pipe = null;
                }
            }
            catch { }
        }

        public void Dispose()
        {
            _running = false;
            ClosePipe();
            if (_thread != null && _thread.IsAlive)
            {
                _thread.Join(500);
            }
        }
    }

    public static class AudioDeviceManager
    {
        public static List<AudioDeviceItem> GetDevices(bool isRender)
        {
            List<AudioDeviceItem> list = new List<AudioDeviceItem>();
            list.Add(new AudioDeviceItem { Id = "", Name = "Default System Device", IsDefault = true, IsRender = isRender });

            WasapiInterop.IMMDeviceEnumerator enumerator = null;
            WasapiInterop.IMMDeviceCollection coll = null;
            try
            {
                enumerator = WasapiInterop.CreateEnumerator();
                WasapiInterop.EDataFlow flow = isRender
                    ? WasapiInterop.EDataFlow.eRender
                    : WasapiInterop.EDataFlow.eCapture;

                if (enumerator.EnumAudioEndpoints(flow, WasapiInterop.DEVICE_STATE_ACTIVE, out coll) == 0 && coll != null)
                {
                    uint count;
                    coll.GetCount(out count);
                    for (uint i = 0; i < count; i++)
                    {
                        WasapiInterop.IMMDevice dev;
                        if (coll.Item(i, out dev) == 0 && dev != null)
                        {
                            string id;
                            dev.GetId(out id);
                            string name = WasapiInterop.GetDeviceFriendlyName(dev);
                            list.Add(new AudioDeviceItem
                            {
                                Id = id,
                                Name = name,
                                IsDefault = false,
                                IsRender = isRender
                            });
                            Marshal.ReleaseComObject(dev);
                        }
                    }
                }
            }
            catch { }
            finally
            {
                try { if (coll != null) Marshal.ReleaseComObject(coll); } catch { }
                try { if (enumerator != null) Marshal.ReleaseComObject(enumerator); } catch { }
            }
            return list;
        }
    }
}
