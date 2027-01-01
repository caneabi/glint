using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Glint
{
    sealed class ScrollCapture
    {
        bool stopped;
        public void Stop() => stopped = true;

        public async Task<(Bitmap Image, bool Incomplete)> Run(Rectangle r, int maxHeight, bool manual)
        {
            var home = Cursor.Position;
            Native.GetAsyncKeyState(0x1B); // forget older presses
            using (CaptureFrame.ShowAround(r))
            using (Toast.CaptureHint(r, manual ? L.T("Scroll down at your own pace. Press Esc to finish.") : L.T("Scrolling starts, Esc stops")))
            using (var st = new Stitcher())
            {
                try
                {
                    if (!manual) Native.SetCursorPos(r.X + r.Width / 2, r.Y + r.Height / 2);
                    Native.DwmFlush();
                    Bitmap Grab() => Imaging.Grab(r);
                    st.Add(Grab());
                    bool incomplete = false;
                    if (manual) incomplete = await Follow(st, maxHeight, Grab, EscDuring);
                    else if (!await EscDuring(500))
                    {
                        void Wheel() => Native.mouse_event(0x0800, 0, 0, r.Height < 600 ? -120 : -240, IntPtr.Zero);
                        incomplete = await Advance(st, maxHeight, Grab, Wheel, EscDuring);
                    }
                    return (st.Result(), incomplete);
                }
                finally { if (!manual) Native.SetCursorPos(home.X, home.Y); }
            }
        }

        internal static async Task<bool> Follow(Stitcher st, int maxHeight, Func<Bitmap> grab, Func<int, Task<bool>> cancelDuring)
        {
            st.LimitHeight(maxHeight);
            int idle = 0;
            while (!st.Full)
            {
                bool finish = await cancelDuring(idle >= 6 ? 160 : 60);
                // Sample once more on Esc. A pause or a temporary jump back up never replaces the last good frame.
                var match = st.TryAdd(grab());
                if (finish) return match == Stitcher.Match.NoOverlap;
                idle = match == Stitcher.Match.Unchanged ? idle + 1 : 0;
            }
            return false;
        }

        // Returns true only for alignment failure. Never scroll past an unmatched frame.
        internal static async Task<bool> Advance(Stitcher st, int maxHeight, Func<Bitmap> grab,
            Action wheel, Func<int, Task<bool>> cancelDuring)
        {
            st.LimitHeight(maxHeight);
            int unchanged = 0;
            int[] delays = { 320, 140, 260, 480 };
            while (!st.Full)
            {
                wheel();
                var match = Stitcher.Match.Unchanged;
                foreach (int delay in delays)
                {
                    if (await cancelDuring(delay)) return false;
                    match = st.TryAdd(grab());
                    if (match == Stitcher.Match.Added) break;
                }
                if (match == Stitcher.Match.NoOverlap) return true;
                if (match == Stitcher.Match.Added) unchanged = 0;
                else if (++unchanged >= 2) break;
            }
            return false;
        }

        // Poll as a fallback if Windows did not install the keyboard hook.
        async Task<bool> EscDuring(int ms)
        {
            for (int t = 0; ; t += 20)
            {
                if (stopped || Native.GetAsyncKeyState(0x1B) != 0) return true;
                if (t >= ms) return false;
                await Task.Delay(20);
            }
        }
    }
}
