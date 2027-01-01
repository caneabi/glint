using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using Windows.Foundation.Metadata;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace Glint
{
    // The free-threaded frame pool owns the window image, including while another app covers it.
    sealed partial class WindowCapture : IDisposable
    {
        const DirectXPixelFormat Format = DirectXPixelFormat.B8G8R8A8UIntNormalized;
        GraphicsCaptureItem item;
        Direct3D11CaptureFramePool pool;
        GraphicsCaptureSession session;
        IDirect3DDevice device;
        IntPtr window;
        Rectangle display, region;
        Size canvas;
        SizeInt32 size;
        bool pending, first = true, reset, hideCursor;
        volatile bool closed;
        internal bool Closed => closed;

        internal void Start(IntPtr handle, Size output, bool cursor, int fps = 30)
        {
            if (!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException();
            window = handle;
            canvas = output;
            frameRate = fps;
            Nv12 = output.Height >= 720 && ((output.Width | output.Height) & 1) == 0;
            var factory = (ICaptureItemInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
            var id = new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
            factory.CreateForWindow(handle, ref id, out var raw);
            StartItem(raw, cursor);
        }

        internal bool StartDisplay(Rectangle area, bool cursor, int fps)
        {
            display = System.Windows.Forms.Screen.FromRectangle(area).Bounds;
            if (!display.Contains(area) || !GraphicsCaptureSession.IsSupported()) return false;
            var monitor = Native.MonitorFromPoint(display.Location, 0);
            if (monitor == IntPtr.Zero) return false;
            region = new Rectangle(area.X - display.X, area.Y - display.Y, area.Width, area.Height);
            canvas = ScreenRecording.FrameSize(area);
            frameRate = fps;
            Nv12 = true;
            var factory = (ICaptureItemInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
            var id = new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
            factory.CreateForMonitor(monitor, ref id, out var raw);
            StartItem(raw, cursor);
            return Nv12;
        }

        void StartItem(IntPtr raw, bool cursor)
        {
            item = Wrap<GraphicsCaptureItem>(raw);
            item.Closed += OnClosed;
            device = CreateDevice();
            hideCursor = !cursor && ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "IsCursorCaptureEnabled");
            if (!display.IsEmpty && (!Nv12 || (!cursor && !hideCursor)))
                throw new NotSupportedException("Display capture settings unavailable");
            StartSession(item.Size);

            // Wait for the first frame before starting the recording clock.
            var timer = Stopwatch.StartNew();
            while (!closed && timer.ElapsedMilliseconds < 2500)
            {
                QueueLatest();
                if (pending) return;
                Thread.Sleep(2);
            }
            throw new TimeoutException("No window frame");
        }

        void OnClosed(GraphicsCaptureItem sender, object args) { closed = true; }

        void EndSession()
        {
            session?.Dispose();
            session = null;
            pool?.Dispose();
            pool = null;
            ReleaseStaging();
        }

        void StartSession(SizeInt32 next)
        {
            if (!display.IsEmpty && (next.Width != display.Width || next.Height != display.Height))
                throw new InvalidOperationException("Display dimensions changed");
            // Recreate alone can leave a static window without a frame until it repaints.
            EndSession();
            pending = reset = false;
            size = next;
            pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device, Format, 2, size);
            session = pool.CreateCaptureSession(item);
            if (hideCursor) session.IsCursorCaptureEnabled = false;
            session.StartCapture();
        }

        internal void Resume()
        {
            if (!first) reset = true;
        }

        void QueueLatest()
        {
            SizeInt32 next;
            using (var a = pool.TryGetNextFrame())
            using (var b = a == null ? null : pool.TryGetNextFrame())
            {
                var frame = b ?? a;
                if (frame == null) return;
                next = frame.ContentSize;
                if (next.Width < 1 || next.Height < 1) return;
                if (next.Width == size.Width && next.Height == size.Height)
                {
                    using (var surface = frame.Surface) CopyTexture(surface);
                    pending = true;
                    return;
                }
            }
            // A resized frame can be clipped to the old texture. Wait for a complete one.
            StartSession(next);
        }

        internal bool TryCopy(Mp4Writer.VideoFrame frame)
        {
            if (closed) return false;
            try
            {
                if (!first && window != IntPtr.Zero && Native.IsIconic(window)) { reset = true; return true; }
                if (reset)
                {
                    // Discard everything queued during a pause or while minimized.
                    var current = item.Size;
                    if (current.Width < 1 || current.Height < 1) return true;
                    StartSession(current);
                }
                if (!pending) QueueLatest();
                if (pending)
                {
                    var data = MapFrame();
                    try { Draw(frame, data); }
                    finally { context.Unmap(staging, 0); }
                    pending = first = false;
                }
                return !first;
            }
            catch (Exception ex) when (closed && (ex is ExternalException || ex is InvalidOperationException ||
                ex is ArgumentException || ex is UnauthorizedAccessException)) { return false; }
        }

        void Draw(Mp4Writer.VideoFrame frame, Mapped data)
        {
            // Odd window dimensions leave a padded edge in the H.264 frame.
            if (Nv12 || size.Width == canvas.Width && size.Height == canvas.Height &&
                canvas.Width == frame.Width && canvas.Height == frame.Height)
            {
                frame.Copy(data.Pixels, data.Pitch);
                return;
            }
            frame.Draw(g =>
            {
                using var source = new Bitmap(size.Width, size.Height, data.Pitch, PixelFormat.Format32bppRgb, data.Pixels);
                double scale = Math.Min((double)canvas.Width / size.Width, (double)canvas.Height / size.Height);
                int w = Math.Max(1, (int)Math.Round(size.Width * scale)), h = Math.Max(1, (int)Math.Round(size.Height * scale));
                g.Clear(Color.Black);
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(source, (canvas.Width - w) / 2, (canvas.Height - h) / 2, w, h);
            });
        }

        public void Dispose()
        {
            if (item != null) { item.Closed -= OnClosed; item = null; }
            EndSession();
            device?.Dispose();
            device = null;
            if (context != null) { Marshal.ReleaseComObject(context); context = null; }
            if (gpu != null) { Marshal.ReleaseComObject(gpu); gpu = null; }
        }
    }
}
