using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Glint
{
    sealed class AudioSourceException : Exception
    {
        internal bool Loopback { get; private set; }

        internal AudioSourceException(bool loopback, Exception error)
            : base(loopback ? "Playback device unavailable" : "Microphone unavailable", error)
        {
            Loopback = loopback;
        }
    }

    // Keep the client and its capture service on the recording thread.
    sealed class AudioSource : IDisposable
    {
        const int Rate = AudioMixer.Rate;
        const int DeviceActive = 1;
        const uint Loopback = 0x20000, AutoConvertPcm = 0x80000000, SrcDefaultQuality = 0x8000000;
        enum Stream { Microphone, SystemAudio, Playback }
        const int Discontinuity = 1, Silent = 2, TimestampError = 4;
        readonly bool loopback;
        IAudioClient client;
        IAudioCaptureClient capture;
        short[] samples = new short[0];
        long next;
        bool running;

        internal static List<KeyValuePair<string, string>> Devices(bool loopback)
        {
            var result = new List<KeyValuePair<string, string>>();
            IMMDeviceEnumerator devices = null;
            IMMDeviceCollection list = null;
            try
            {
                devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                devices.EnumAudioEndpoints(loopback ? 0 : 1, DeviceActive, out list);
                list.GetCount(out int count);
                for (int i = 0; i < count; i++)
                {
                    IMMDevice device = null;
                    IPropertyStore properties = null;
                    try
                    {
                        list.Item(i, out device);
                        device.GetId(out string id);
                        device.OpenPropertyStore(0, out properties);
                        string name = Name(properties, 14) ?? Name(properties, 2); // FriendlyName, DeviceDesc
                        result.Add(new KeyValuePair<string, string>(id, name ?? id));
                    }
                    catch (COMException) { } // An endpoint can disappear while the menu opens.
                    finally
                    {
                        if (properties != null) Marshal.ReleaseComObject(properties);
                        if (device != null) Marshal.ReleaseComObject(device);
                    }
                }
            }
            catch (Exception ex) { throw new AudioSourceException(loopback, ex); }
            finally
            {
                if (list != null) Marshal.ReleaseComObject(list);
                if (devices != null) Marshal.ReleaseComObject(devices);
            }
            result.Sort((a, b) =>
            {
                int order = StringComparer.CurrentCultureIgnoreCase.Compare(a.Value, b.Value);
                return order != 0 ? order : string.CompareOrdinal(a.Key, b.Key);
            });
            return result;
        }

        static string Name(IPropertyStore properties, int id)
        {
            var key = new PropertyKey { Format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = id };
            properties.GetValue(ref key, out var value);
            try
            {
                string text = value.Type == 31 ? Marshal.PtrToStringUni(value.Text) : null; // VT_LPWSTR
                return string.IsNullOrWhiteSpace(text) ? null : text;
            }
            finally { PropVariantClear(ref value); }
        }

        internal AudioSource(bool loopback, string deviceId = null)
        {
            this.loopback = loopback;
            try
            {
                client = OpenClient(deviceId, loopback ? Stream.SystemAudio : Stream.Microphone);
                var id = typeof(IAudioCaptureClient).GUID;
                client.GetService(ref id, out object service);
                capture = (IAudioCaptureClient)service;
            }
            catch (Exception ex)
            {
                Dispose();
                throw new AudioSourceException(loopback, ex);
            }
        }

        static IAudioClient OpenClient(string deviceId, Stream stream)
        {
            IMMDeviceEnumerator devices = null;
            IMMDevice device = null;
            IAudioClient client = null;
            try
            {
                devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                int flow = stream == Stream.Microphone ? 1 : 0; // eCapture/eRender
                if (string.IsNullOrEmpty(deviceId)) devices.GetDefaultAudioEndpoint(flow, 0, out device);
                else
                {
                    devices.GetDevice(deviceId, out device);
                    device.GetState(out int state);
                    ((IMMEndpoint)device).GetDataFlow(out int actual);
                    if (state != DeviceActive || actual != flow) throw new InvalidOperationException("Invalid audio endpoint");
                }
                Guid id = typeof(IAudioClient).GUID;
                device.Activate(ref id, 23, IntPtr.Zero, out client); // CLSCTX_ALL

                var format = new WaveFormat {
                    Tag = 1, Channels = 2, SamplesPerSec = Rate, BytesPerSec = Rate * 4,
                    BlockAlign = 4, BitsPerSample = 16
                };
                uint flags = AutoConvertPcm | SrcDefaultQuality | (stream == Stream.SystemAudio ? Loopback : 0);
                client.Initialize(0, flags, TimeSpan.TicksPerSecond, 0, ref format, IntPtr.Zero);
                return client;
            }
            catch
            {
                if (client != null) Marshal.ReleaseComObject(client);
                throw;
            }
            finally
            {
                if (device != null) Marshal.ReleaseComObject(device);
                if (devices != null) Marshal.ReleaseComObject(devices);
            }
        }

        // A cue fits in one shared buffer. Only its playback worker waits for the device.
        internal static void PlayCue(string deviceId, short[] samples, Func<bool> current)
        {
            var client = OpenClient(deviceId, Stream.Playback);
            IAudioRenderClient render = null;
            try
            {
                var id = typeof(IAudioRenderClient).GUID;
                client.GetService(ref id, out object service);
                render = (IAudioRenderClient)service;
                int frames = samples.Length / 2;
                render.GetBuffer(frames, out IntPtr data);
                Marshal.Copy(samples, 0, data, samples.Length);
                render.ReleaseBuffer(frames, 0);
                if (!current()) return;
                client.Start();
                var timer = Stopwatch.StartNew();
                while (current() && timer.ElapsedMilliseconds < 1000)
                {
                    client.GetCurrentPadding(out int pending);
                    if (pending == 0) break;
                    Thread.Sleep(5);
                }
                client.Stop();
            }
            finally
            {
                if (render != null) Marshal.ReleaseComObject(render);
                Marshal.ReleaseComObject(client);
            }
        }

        internal static long Now()
        {
            long qpc = Stopwatch.GetTimestamp();
            return qpc / Stopwatch.Frequency * TimeSpan.TicksPerSecond +
                qpc % Stopwatch.Frequency * TimeSpan.TicksPerSecond / Stopwatch.Frequency;
        }

        internal void Start()
        {
            if (running) return;
            next = 0;
            try
            {
                // Allow a final drain after Stop, then flush any unread packets before resuming.
                client.Reset();
                client.Start();
            }
            catch (Exception ex) { throw new AudioSourceException(loopback, ex); }
            running = true;
        }

        internal void Stop()
        {
            if (!running) return;
            try { client.Stop(); }
            catch (Exception ex) { throw new AudioSourceException(loopback, ex); }
            running = false;
        }

        internal void Drain(Action<short[], int, long> packet)
        {
            while (true)
            {
                int frames, flags;
                long timestamp;
                try
                {
                    IntPtr data;
                    capture.GetBuffer(out data, out frames, out flags, IntPtr.Zero, out timestamp);
                    if (frames == 0) return;
                    try
                    {
                        if ((flags & Silent) == 0)
                        {
                            int count = checked(frames * 2);
                            if (samples.Length < count) samples = new short[count];
                            Marshal.Copy(data, samples, 0, count);
                        }
                    }
                    finally { capture.ReleaseBuffer(frames); }
                }
                catch (Exception ex) { throw new AudioSourceException(loopback, ex); }

                // WASAPI reports the first sample's QPC in 100 ns units.
                long duration = frames * TimeSpan.TicksPerSecond / Rate;
                if ((flags & TimestampError) != 0 || timestamp <= 0)
                    timestamp = next != 0 && (flags & Discontinuity) == 0 ? next : Now() - duration;
                else if (next != 0 && (flags & Discontinuity) == 0 && Math.Abs(timestamp - next) < 5000)
                    timestamp = next; // Ignore sub-millisecond jitter between adjacent packets.
                next = timestamp + duration;
                if ((flags & Silent) == 0) packet(samples, frames, timestamp);
            }
        }

        public void Dispose()
        {
            running = false;
            if (capture != null) { Marshal.ReleaseComObject(capture); capture = null; }
            if (client != null) { Marshal.ReleaseComObject(client); client = null; }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct WaveFormat
        {
            public ushort Tag, Channels;
            public uint SamplesPerSec, BytesPerSec;
            public ushort BlockAlign, BitsPerSample, ExtraSize;
        }

        [ComImport, Guid("bcde0395-e52f-467c-8e3d-c4579291692e")]
        class MMDeviceEnumerator { }

        [ComImport, Guid("a95664d2-9614-4f35-a746-de8db63617e6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection devices);
            void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        }

        [ComImport, Guid("0bd7a1be-7a1a-44db-8397-cc5392387b5e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            void GetCount(out int count);
            void Item(int index, out IMMDevice device);
        }

        [ComImport, Guid("d666063f-1587-4e43-81f1-b948e807363f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            void Activate(ref Guid id, int context, IntPtr parameters, out IAudioClient client);
            void OpenPropertyStore(int mode, out IPropertyStore properties);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            void GetState(out int state);
        }

        [ComImport, Guid("1be09788-6894-4089-8586-9a2a6c265ac5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMEndpoint
        {
            void GetDataFlow(out int flow);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey { public Guid Format; public int Id; }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct PropVariant
        {
            [FieldOffset(0)] public ushort Type;
            [FieldOffset(8)] public IntPtr Text;
        }

        [DllImport("ole32")] static extern int PropVariantClear(ref PropVariant value);

        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void _VtblGap1_2();
            void GetValue(ref PropertyKey key, out PropVariant value);
        }

        [ComImport, Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            void Initialize(int mode, uint flags, long duration, long period, ref WaveFormat format, IntPtr session);
            void _VtblGap1_2();
            void GetCurrentPadding(out int frames);
            void _VtblGap2_3();
            void Start();
            void Stop();
            void Reset();
            void _VtblGap3_1();
            void GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }

        [ComImport, Guid("f294acfc-3146-4483-a7bf-addca7c260e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioRenderClient
        {
            void GetBuffer(int frames, out IntPtr data);
            void ReleaseBuffer(int frames, int flags);
        }

        [ComImport, Guid("c8adbd64-e71e-48a0-a4de-185c395cd317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCaptureClient
        {
            void GetBuffer(out IntPtr data, out int frames, out int flags, IntPtr position, out long timestamp);
            void ReleaseBuffer(int frames);
        }
    }
}
