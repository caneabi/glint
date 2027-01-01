using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Glint
{
    // The encoder opens in parallel with capture. Only the capture thread submits samples.
    sealed class Mp4Writer : IDisposable
    {
        const int AudioRate = AudioMixer.Rate, BlockSize = 2 * sizeof(short);
        internal VideoFrame Frame { get; }
        readonly Queue<IMFSample> firstFrames = new Queue<IMFSample>();
        Task opening;
        int videoStream;
        readonly int[] audioStreams;
        readonly string file;
        readonly string[] trackNames;
        IMFSinkWriter writer;
        IMFSample pending;
        long start;
        bool started;

        internal bool Opening => opening != null && !opening.IsCompleted;

        internal Mp4Writer(string path, int width, int height, int fps, bool audio = false)
            : this(path, width, height, fps, audio ? new[] { "Mix" } : null) { }

        internal Mp4Writer(string path, int width, int height, int fps, string[] audioTracks)
            : this(path, width, height, fps, audioTracks, false) { }

        internal Mp4Writer(string path, int width, int height, int fps, string[] audioTracks, bool nv12)
        {
            if (width <= 0 || height <= 0 || ((width | height) & 1) != 0 || fps <= 0)
                throw new ArgumentException("H.264 requires even frame dimensions and a positive frame rate.");

            Frame = new VideoFrame(width, height, nv12);
            file = path;
            trackNames = audioTracks;
            audioStreams = new int[trackNames?.Length ?? 0];
            MFStartup(0x20070, 1); // MF_VERSION, MFSTARTUP_NOSOCKET
            started = true;
            try
            {
                MFCreateSinkWriterFromURL(path, IntPtr.Zero, IntPtr.Zero, out writer);
                opening = Task.Run(() => OpenStreams(fps));
            }
            catch { Dispose(); throw; }
        }

        void OpenStreams(int fps)
        {
            videoStream = AddStream((input, output) =>
            {
                ConfigureVideo(output, H264, fps);
                int rate = (int)Math.Min(32000000, Math.Max(500000, (long)Frame.Width * Frame.Height * fps / 8));
                output.SetUINT32(Bitrate, rate);
                ConfigureVideo(input, Frame.Nv12 ? Nv12 : Rgb32, fps);
                input.SetUINT32(DefaultStride, Frame.Stride);
            }, video: true);
            // Media Foundation enumerates the last audio stream first on playback.
            for (int i = audioStreams.Length - 1; i >= 0; i--)
                audioStreams[i] = AddStream(ConfigureAudio);
            writer.BeginWriting();
        }

        void EnsureReady()
        {
            if (opening == null) return;
            try { opening.GetAwaiter().GetResult(); }
            finally { opening = null; }
            while (firstFrames.Count > 0)
            {
                SubmitVideo(firstFrames.Peek());
                Marshal.ReleaseComObject(firstFrames.Dequeue());
            }
        }

        int AddStream(Action<IMFMediaType, IMFMediaType> configure, bool video = false)
        {
            IMFMediaType output = null, input = null;
            IMFAttributes options = null;
            try
            {
                MFCreateMediaType(out output);
                MFCreateMediaType(out input);
                configure(input, output);
                writer.AddStream(output, out int index);
                if (video)
                {
                    // Bound the number of full-size frames buffered by the H.264 encoder.
                    MFCreateAttributes(out options, 2);
                    options.SetUINT32(WorkerThreads, Math.Min(8, Environment.ProcessorCount));
                    options.SetUINT32(LowLatency, 1);
                }
                int result = writer.SetInputMediaType(index, input, options);
                // Some encoders only accept their default settings.
                if (result < 0 && options != null)
                    result = writer.SetInputMediaType(index, input, null);
                Marshal.ThrowExceptionForHR(result);
                return index;
            }
            finally
            {
                if (options != null) Marshal.ReleaseComObject(options);
                if (input != null) Marshal.ReleaseComObject(input);
                if (output != null) Marshal.ReleaseComObject(output);
            }
        }

        static void ConfigureAudio(IMFMediaType input, IMFMediaType output)
        {
            foreach (var type in new[] { input, output })
            {
                type.SetGUID(MajorType, Audio);
                type.SetUINT32(Channels, 2);
                type.SetUINT32(SampleRate, AudioRate);
                type.SetUINT32(BitsPerSample, 16);
            }
            input.SetGUID(Subtype, Pcm);
            input.SetUINT32(BlockAlignment, BlockSize);
            input.SetUINT32(BytesPerSecond, AudioRate * BlockSize);
            output.SetGUID(Subtype, Aac);
            output.SetUINT32(BytesPerSecond, 24000); // AAC-LC, 192 kbps
        }

        void ConfigureVideo(IMFMediaType type, Guid format, int fps)
        {
            if (Frame.Nv12)
            {
                type.SetUINT32(new Guid("3e23d450-2c75-4d25-a00e-b91670d12327"), 1); // BT.709
                type.SetUINT32(new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11"), 2); // 16–235
            }
            type.SetGUID(MajorType, Video);
            type.SetGUID(Subtype, format);
            type.SetUINT32(Interlace, 2); // Progressive
            type.SetUINT64(FrameSize, ((long)Frame.Width << 32) | (uint)Frame.Height);
            type.SetUINT64(FrameRate, ((long)fps << 32) | 1);
            type.SetUINT64(PixelAspect, (1L << 32) | 1);
        }

        void SubmitVideo(IMFSample sample)
        {
            // A second of queued video frames can cost almost a GiB at 4K.
            // Let the encoder catch up, but keep servicing audio if it stalls.
            var stats = new SinkStatistics { Size = 112 };
            int since = Environment.TickCount;
            while (writer.GetStatistics(videoStream, ref stats) >= 0 &&
                stats.QueuedBytes >= 2L * Frame.Bytes && unchecked(Environment.TickCount - since) < 40)
                Thread.Sleep(1);
            writer.WriteSample(videoStream, sample);
        }

        // The next capture (or Stop) tells us how long the previous frame was visible.
        void Flush(long end)
        {
            if (pending == null) return;
            pending.SetSampleDuration(Math.Max(1, end - start));
            // Keep the first frames while H.264 starts, up to 64 MiB or eight frames.
            if (Opening && firstFrames.Count < Math.Min(8, 64 * 1024 * 1024 / Frame.Bytes))
                firstFrames.Enqueue(pending);
            else
            {
                EnsureReady();
                SubmitVideo(pending);
                Marshal.ReleaseComObject(pending);
            }
            pending = null;
        }

        internal void Write(long timestamp)
        {
            Flush(timestamp);
            pending = CreateSample(Frame.Buffer, timestamp);
            start = timestamp;
        }

        internal void WriteAudio(short[] interleaved, int frames, long firstFrame)
        {
            WriteAudio(0, interleaved, frames, firstFrame);
        }

        internal void WriteAudio(int track, short[] interleaved, int frames, long firstFrame)
        {
            if ((uint)track >= audioStreams.Length) throw new ArgumentOutOfRangeException(nameof(track));
            if (firstFrame < 0) throw new ArgumentOutOfRangeException(nameof(firstFrame));
            if (frames < 0 || frames > interleaved.Length / 2) throw new ArgumentOutOfRangeException(nameof(frames));
            if (frames == 0) return;
            EnsureReady();

            // Convert both endpoints independently to avoid accumulating rounding errors.
            long timestamp = firstFrame * TimeSpan.TicksPerSecond / AudioRate;
            long end = (firstFrame + frames) * TimeSpan.TicksPerSecond / AudioRate;
            var buffer = CreateBuffer(checked(frames * BlockSize),
                dest => Marshal.Copy(interleaved, 0, dest, frames * 2));
            IMFSample sample;
            try { sample = CreateSample(buffer, timestamp); }
            finally { Marshal.ReleaseComObject(buffer); }
            try
            {
                sample.SetSampleDuration(end - timestamp);
                writer.WriteSample(audioStreams[track], sample);
            }
            finally { Marshal.ReleaseComObject(sample); }
        }

        // A sample retains its pixels until the encoder releases it. Unchanged
        // windows can share those pixels across samples with different timestamps.
        internal sealed class VideoFrame : IDisposable
        {
            internal readonly int Width, Height, Stride, Bytes;
            internal IMFMediaBuffer Buffer { get; private set; }

            internal readonly bool Nv12;

            internal VideoFrame(int width, int height, bool nv12 = false)
            {
                Width = width;
                Height = height;
                Nv12 = nv12;
                Stride = nv12 ? width : checked(width * 4);
                Bytes = checked(Stride * (nv12 ? height + height / 2 : height));
            }

            internal void Copy(IntPtr pixels, int pitch)
            {
                if (pitch < Stride) throw new ArgumentOutOfRangeException(nameof(pitch));
                // Both NV12 planes have the same row pitch. UV follows the last Y row.
                Replace(dest => Native.MFCopyImage(dest, Stride, pixels, pitch, Stride, Bytes / Stride));
            }

            internal void Draw(Action<Graphics> draw)
            {
                if (Nv12) throw new InvalidOperationException("GDI requires an RGB frame.");
                Replace(dest =>
                {
                    using (var bitmap = new Bitmap(Width, Height, Stride, PixelFormat.Format32bppRgb, dest))
                    using (var g = Graphics.FromImage(bitmap))
                        draw(g);
                });
            }

            void Replace(Action<IntPtr> fill)
            {
                var next = CreateBuffer(Bytes, fill);
                if (Buffer != null) Marshal.ReleaseComObject(Buffer);
                Buffer = next;
            }

            public void Dispose()
            {
                if (Buffer != null) Marshal.ReleaseComObject(Buffer);
                Buffer = null;
            }
        }

        static IMFMediaBuffer CreateBuffer(int size, Action<IntPtr> fill)
        {
            MFCreateMemoryBuffer(size, out var buffer);
            try
            {
                buffer.Lock(out var dest, IntPtr.Zero, IntPtr.Zero);
                try { fill(dest); }
                finally { buffer.Unlock(); }
                buffer.SetCurrentLength(size);
                return buffer;
            }
            catch
            {
                Marshal.ReleaseComObject(buffer);
                throw;
            }
        }

        static IMFSample CreateSample(IMFMediaBuffer buffer, long timestamp)
        {
            IMFSample sample = null;
            try
            {
                MFCreateSample(out sample);
                sample.AddBuffer(buffer);
                sample.SetSampleTime(timestamp);
                return sample;
            }
            catch
            {
                if (sample != null) Marshal.ReleaseComObject(sample);
                throw;
            }
        }

        internal void Finish(long end)
        {
            EnsureReady();
            Flush(end);
            writer.Complete();
            if (audioStreams.Length > 1)
            {
                Marshal.ReleaseComObject(writer);
                writer = null;
                try { Mp4Tracks.Label(file, trackNames); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // Track labels are optional. Keep the finished recording if the file is locked.
                    Log.Error("Labeling MP4 tracks", ex);
                }
            }
        }

        public void Dispose()
        {
            if (!started) return;
            started = false;
            // An early cancel or unavailable device can close the file during initialization.
            try { opening?.GetAwaiter().GetResult(); }
            catch (Exception ex) { Log.Error("Opening recording encoder", ex); }
            while (firstFrames.Count > 0) Marshal.ReleaseComObject(firstFrames.Dequeue());
            if (pending != null) Marshal.ReleaseComObject(pending);
            Frame.Dispose();
            if (writer != null) Marshal.ReleaseComObject(writer);
            MFShutdown();
        }

        static readonly Guid MajorType = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        static readonly Guid Video = new Guid("73646976-0000-0010-8000-00aa00389b71");
        static readonly Guid Subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        static readonly Guid H264 = new Guid("34363248-0000-0010-8000-00aa00389b71");
        static readonly Guid Nv12 = new Guid("3231564e-0000-0010-8000-00aa00389b71");
        static readonly Guid Rgb32 = new Guid("00000016-0000-0010-8000-00aa00389b71");
        static readonly Guid Audio = new Guid("73647561-0000-0010-8000-00aa00389b71");
        static readonly Guid Pcm = new Guid("00000001-0000-0010-8000-00aa00389b71");
        static readonly Guid Aac = new Guid("00001610-0000-0010-8000-00aa00389b71");
        static readonly Guid Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        static readonly Guid SampleRate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        static readonly Guid BitsPerSample = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        static readonly Guid BlockAlignment = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d");
        static readonly Guid BytesPerSecond = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        static readonly Guid FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        static readonly Guid FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        static readonly Guid PixelAspect = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        static readonly Guid Interlace = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        static readonly Guid Bitrate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        static readonly Guid DefaultStride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        static readonly Guid WorkerThreads = new Guid("b0c8bf60-16f7-4951-a30b-1db1609293d6");
        static readonly Guid LowLatency = new Guid("9c27891a-ed7a-40e1-88e8-b22727a024ee");

        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateAttributes(out IMFAttributes attributes, int size);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateMediaType(out IMFMediaType type);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateSample(out IMFSample sample);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateMemoryBuffer(int bytes, out IMFMediaBuffer buffer);
        [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void MFCreateSinkWriterFromURL(string path, IntPtr stream, IntPtr attributes, out IMFSinkWriter writer);

        // Gaps skip unused COM methods in the Windows SDK's mfobjects.h and mfreadwrite.h.
        [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFAttributes
        {
            void _VtblGap1_18();
            void SetUINT32(in Guid key, int value);
        }

        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFMediaType
        {
            void _VtblGap1_18();
            void SetUINT32(in Guid key, int value);
            void SetUINT64(in Guid key, long value);
            void _VtblGap2_1();
            void SetGUID(in Guid key, in Guid value);
        }

        [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMFMediaBuffer
        {
            void Lock(out IntPtr data, IntPtr capacity, IntPtr length);
            void Unlock();
            void _VtblGap1_1();
            void SetCurrentLength(int bytes);
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSample
        {
            void _VtblGap1_33();
            void SetSampleTime(long time);
            void _VtblGap2_1();
            void SetSampleDuration(long duration);
            void _VtblGap3_3();
            void AddBuffer(IMFMediaBuffer buffer);
        }

        // MF_SINK_WRITER_STATISTICS in mfreadwrite.h.
        [StructLayout(LayoutKind.Explicit, Size = 112)]
        struct SinkStatistics
        {
            [FieldOffset(0)] internal int Size;
            [FieldOffset(80)] internal uint QueuedBytes;
        }

        [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMFSinkWriter
        {
            void AddStream(IMFMediaType type, out int stream);
            [PreserveSig] int SetInputMediaType(int stream, IMFMediaType type, IMFAttributes parameters);
            void BeginWriting();
            void WriteSample(int stream, IMFSample sample);
            void _VtblGap1_4();
            void Complete(); // IMFSinkWriter::Finalize
            void _VtblGap2_1();
            [PreserveSig] int GetStatistics(int stream, ref SinkStatistics statistics);
        }
    }
}
