using System;
using System.Runtime.InteropServices;

namespace SharpMemoriesRecorder
{
    /// <summary>
    /// Captures what the default playback device is playing (WASAPI shared-mode loopback), with plain COM
    /// interop and no third-party packages. Delivers raw PCM in the device's mix format
    /// (almost always 32-bit float, 48 kHz, stereo).
    /// </summary>
    internal sealed class WasapiLoopback : IDisposable
    {
        #region COM interfaces

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
            [PreserveSig] int OpenPropertyStore(int access, out IntPtr properties);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, ref Guid audioSessionGuid);
            [PreserveSig] int GetBufferSize(out uint bufferSize);
            [PreserveSig] int GetStreamLatency(out long latency);
            [PreserveSig] int GetCurrentPadding(out uint padding);
            [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
            [PreserveSig] int GetMixFormat(out IntPtr deviceFormat);
            [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr eventHandle);
            [PreserveSig] int GetService(ref Guid interfaceId, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
        }

        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr dataBuffer, out uint numFramesToRead, out uint flags, out ulong devicePosition, out ulong qpcPosition);
            [PreserveSig] int ReleaseBuffer(uint numFramesRead);
            [PreserveSig] int GetNextPacketSize(out uint numFramesInNextPacket);
        }

        #endregion

        private const int CLSCTX_ALL = 23;
        private const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
        private const uint AUDCLNT_BUFFERFLAGS_SILENT = 0x2;
        private const int EDataFlow_eRender = 0;
        private const int ERole_eConsole = 0;

        private static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2");
        private static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317");

        private IAudioClient client;
        private IAudioCaptureClient capture;
        private bool started;

        public int SampleRate { get; private set; }
        public int Channels { get; private set; }
        public bool IsFloat { get; private set; }
        public int BytesPerFrame { get; private set; }

        private static void Check(int hr, string what)
        {
            if (hr < 0) throw new InvalidOperationException(what + " failed (HRESULT 0x" + hr.ToString("X8") + ")");
        }

        public void Open()
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            IMMDevice device;
            Check(enumerator.GetDefaultAudioEndpoint(EDataFlow_eRender, ERole_eConsole, out device), "GetDefaultAudioEndpoint");

            var iid = IID_IAudioClient;
            object obj;
            Check(device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out obj), "Activate(IAudioClient)");
            client = (IAudioClient)obj;

            IntPtr pFormat;
            Check(client.GetMixFormat(out pFormat), "GetMixFormat");
            try
            {
                int tag = (ushort)Marshal.ReadInt16(pFormat, 0);
                Channels = Marshal.ReadInt16(pFormat, 2);
                SampleRate = Marshal.ReadInt32(pFormat, 4);
                int bits = Marshal.ReadInt16(pFormat, 14);

                bool isFloat = tag == 3;
                if (tag == 0xFFFE) // WAVE_FORMAT_EXTENSIBLE: SubFormat GUID starts at offset 24
                {
                    int sub = Marshal.ReadInt32(pFormat, 24);
                    isFloat = sub == 3;
                    if (sub != 3 && sub != 1) throw new NotSupportedException("Unsupported audio sub-format " + sub);
                }
                if (!(isFloat && bits == 32) && !(!isFloat && bits == 16))
                    throw new NotSupportedException("Unsupported mix format (" + bits + " bit, float=" + isFloat + ")");

                IsFloat = isFloat;
                BytesPerFrame = Channels * (bits / 8);

                var session = Guid.Empty;
                // 200 ms buffer, shared mode, loopback of the render endpoint
                Check(client.Initialize(0, AUDCLNT_STREAMFLAGS_LOOPBACK, 2000000, 0, pFormat, ref session), "Initialize(loopback)");
            }
            finally
            {
                Marshal.FreeCoTaskMem(pFormat);
            }

            var cid = IID_IAudioCaptureClient;
            Check(client.GetService(ref cid, out obj), "GetService(IAudioCaptureClient)");
            capture = (IAudioCaptureClient)obj;
        }

        public void Start()
        {
            Check(client.Start(), "Start");
            started = true;
        }

        /// <summary>
        /// Returns everything captured since the last call (null when nothing is playing).
        /// </summary>
        public byte[] ReadAll(out int frames)
        {
            frames = 0;
            byte[] result = null;
            int used = 0;

            uint next;
            if (capture.GetNextPacketSize(out next) < 0) return null;

            while (next > 0)
            {
                IntPtr data;
                uint n, flags;
                ulong devPos, qpcPos;
                if (capture.GetBuffer(out data, out n, out flags, out devPos, out qpcPos) < 0) break;

                int bytes = (int)n * BytesPerFrame;
                if (result == null) result = new byte[Math.Max(bytes, SampleRate / 10 * BytesPerFrame)];
                else if (used + bytes > result.Length) Array.Resize(ref result, Math.Max(result.Length * 2, used + bytes));

                if ((flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0) Array.Clear(result, used, bytes);
                else Marshal.Copy(data, result, used, bytes);

                used += bytes;
                frames += (int)n;
                capture.ReleaseBuffer(n);

                if (capture.GetNextPacketSize(out next) < 0) break;
            }

            if (used == 0) return null;
            if (result.Length != used) Array.Resize(ref result, used);
            return result;
        }

        public void Dispose()
        {
            try { if (started) client.Stop(); } catch { }
            started = false;
            try { if (capture != null) Marshal.ReleaseComObject(capture); } catch { }
            try { if (client != null) Marshal.ReleaseComObject(client); } catch { }
            capture = null;
            client = null;
        }
    }
}
