using System;
using System.Runtime.InteropServices;

namespace Glint
{
    sealed partial class WindowCapture
    {
        internal bool Nv12 { get; private set; }
        int frameRate;
        IntPtr processor, formats, converted, outputView;

        void PrepareProcessor(IVideoDevice video, IVideoContext commands)
        {
            int width = display.IsEmpty ? size.Width : canvas.Width;
            int height = display.IsEmpty ? size.Height : canvas.Height;
            var desc = new Content {
                InWidth = width, InHeight = height, OutWidth = canvas.Width, OutHeight = canvas.Height,
                RateIn = frameRate, RateOut = frameRate, DenIn = 1, DenOut = 1
            };
            video.CreateVideoProcessorEnumerator(ref desc, out formats);
            video.CreateVideoProcessor(formats, 0, out processor);
            var tex = new Texture {
                Width = canvas.Width, Height = canvas.Height, Mips = 1, ArraySize = 1, Samples = 1,
                Format = 103, Bind = 32 // DXGI_FORMAT_NV12, D3D11_BIND_RENDER_TARGET
            };
            gpu.CreateTexture2D(ref tex, IntPtr.Zero, out converted);
            var view = new OutputView { Dimension = 1 };
            video.CreateVideoProcessorOutputView(converted, formats, ref view, out outputView);
            tex.Bind = 0;
            tex.Usage = 3;
            tex.CpuAccess = 0x20000;
            gpu.CreateTexture2D(ref tex, IntPtr.Zero, out staging);

            // Full-range desktop RGB to studio-range BT.709, without driver enhancements.
            int rgb = 2 << 4, yuv = (1 << 4) | 4;
            commands.SetStreamColorSpace(processor, 0, ref rgb);
            commands.SetOutputColorSpace(processor, ref yuv);
            commands.SetAutoProcessing(processor, 0, 0);
            double scale = Math.Min((double)canvas.Width / width, (double)canvas.Height / height);
            int w = Math.Max(2, (int)Math.Round(width * scale) & ~1);
            int h = Math.Max(2, (int)Math.Round(height * scale) & ~1);
            int x = (canvas.Width - w) / 2 & ~1, y = (canvas.Height - h) / 2 & ~1;
            var dest = new Bounds { Left = x, Top = y, Right = x + w, Bottom = y + h };
            commands.SetDestination(processor, 0, 1, ref dest);
        }

        void ConvertFrame(IntPtr texture)
        {
            var video = (IVideoDevice)gpu;
            var commands = (IVideoContext)context;
            if (processor == IntPtr.Zero)
            {
                try { PrepareProcessor(video, commands); }
                catch { ReleaseStaging(); throw; }
            }
            var view = new InputView { Dimension = 1 };
            video.CreateVideoProcessorInputView(texture, formats, ref view, out var input);
            try
            {
                var stream = new VideoStream { Enabled = 1, Input = input };
                commands.VideoProcessorBlt(processor, outputView, 0, 1, ref stream);
                context.CopyResource(staging, converted);
            }
            finally { Marshal.Release(input); }
        }

        void ReleaseProcessor()
        {
            if (outputView != IntPtr.Zero) Marshal.Release(outputView);
            if (converted != IntPtr.Zero) Marshal.Release(converted);
            if (processor != IntPtr.Zero) Marshal.Release(processor);
            if (formats != IntPtr.Zero) Marshal.Release(formats);
            outputView = converted = processor = formats = IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Content { public int Format, RateIn, DenIn, InWidth, InHeight, RateOut, DenOut, OutWidth, OutHeight, Usage; }
        [StructLayout(LayoutKind.Sequential)]
        struct InputView { public int FourCC, Dimension, Mip, Slice; }
        [StructLayout(LayoutKind.Sequential)]
        struct OutputView { public int Dimension, Mip, Slice, Count; }
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct VideoStream
        {
            public int Enabled, Index, Field, PastCount, FutureCount;
            public IntPtr Past, Input, Future, PastRight, InputRight, FutureRight;
        }

        [ComImport, Guid("10ec4d5b-975a-4689-b9e4-d0aac30fe333"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVideoDevice
        {
            void _VtblGap1_1();
            void CreateVideoProcessor(IntPtr formats, int index, out IntPtr processor);
            void _VtblGap2_3();
            void CreateVideoProcessorInputView(IntPtr resource, IntPtr formats, ref InputView desc, out IntPtr view);
            void CreateVideoProcessorOutputView(IntPtr resource, IntPtr formats, ref OutputView desc, out IntPtr view);
            void CreateVideoProcessorEnumerator(ref Content desc, out IntPtr formats);
        }

        [ComImport, Guid("61f21c45-3c0e-4a74-9cea-67100d9ad5e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVideoContext
        {
            void _VtblGap1_12();
            [PreserveSig] void SetOutputColorSpace(IntPtr processor, ref int color);
            void _VtblGap2_12();
            [PreserveSig] void SetStreamColorSpace(IntPtr processor, int stream, ref int color);
            void _VtblGap3_2();
            [PreserveSig] void SetDestination(IntPtr processor, int stream, int enabled, ref Bounds rect);
            void _VtblGap4_5();
            [PreserveSig] void SetAutoProcessing(IntPtr processor, int stream, int enabled);
            void _VtblGap5_15();
            void VideoProcessorBlt(IntPtr processor, IntPtr output, int frame, int count, ref VideoStream stream);
        }
    }
}
