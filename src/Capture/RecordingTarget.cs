using System;
using System.Drawing;

namespace Glint
{
    sealed class RecordingTarget : IDisposable
    {
        readonly IntPtr window;
        readonly uint thread;
        readonly Rectangle area;
        WindowCapture capture;
#if CHECKS
        internal static Action<Graphics> TestFrame;
#endif

        internal RecordingTarget(IntPtr window, Rectangle area)
        {
            this.window = window;
            this.area = area;
            if (window != IntPtr.Zero) thread = Native.GetWindowThreadProcessId(window, out _);
        }

        internal static bool TryArea(IntPtr window, out Rectangle area)
        {
            area = Native.IsShown(window) ? Native.WindowBounds(window) : Rectangle.Empty;
            return area.Width > 0 && area.Height > 0 && !Native.IsDesktop(window);
        }

        internal bool IsWindow => window != IntPtr.Zero;
        internal bool WindowClosed => IsWindow && (capture?.Closed == true || thread == 0 ||
            Native.GetWindowThreadProcessId(window, out _) != thread);

        internal void Start(bool cursor)
        {
            if (!IsWindow) return;
            try
            {
                if (WindowClosed) throw new InvalidOperationException("Window closed");
                capture = new WindowCapture();
                capture.Start(window, area.Size, cursor);
            }
            catch (Exception ex) { throw new WindowCaptureException(ex); }
        }

        internal void Resume() => capture?.Resume();

        internal bool TryCopy(Mp4Writer.VideoFrame frame, bool cursor)
        {
            if (IsWindow) return capture != null && !WindowClosed && capture.TryCopy(frame);
            frame.Draw(g =>
            {
                if (frame.Width != area.Width || frame.Height != area.Height)
                    g.Clear(Color.Black);
#if CHECKS
                if (TestFrame != null) { TestFrame(g); return; }
#endif
                Imaging.CopyScreen(g, area, cursor);
            });
            return true;
        }

        public void Dispose() => capture?.Dispose();
    }

    sealed class WindowCaptureException : Exception
    {
        internal WindowCaptureException(Exception cause) : base("Window capture unavailable", cause) { }
    }
}
