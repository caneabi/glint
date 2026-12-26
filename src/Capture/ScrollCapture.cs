using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using WinOcr = Windows.Media.Ocr;
using WinImg = Windows.Graphics.Imaging;

namespace Glint
{
    static class ScrollCapture
    {
        public static async Task<(Bitmap Image, bool Incomplete)> Run(Rectangle r, int maxHeight)
        {
            var home = Cursor.Position;
            Native.GetAsyncKeyState(0x1B); // forget older presses
            Native.SetCursorPos(r.X + r.Width / 2, r.Y + r.Height / 2);
            using (var st = new Stitcher())
            {
                try
                {
                    st.Add(Imaging.Grab(r));
                    bool incomplete = await Advance(st, maxHeight, () => Imaging.Grab(r),
                        () => Native.mouse_event(0x0800, 0, 0, r.Height < 600 ? -120 : -240, IntPtr.Zero), EscDuring);
                    return (st.Result(), incomplete);
                }
                finally { Native.SetCursorPos(home.X, home.Y); }
            }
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

        // Polls often, a quick tap would slip through otherwise.
        static async Task<bool> EscDuring(int ms)
        {
            for (int t = 0; t < ms; t += 20)
            {
                if (Native.GetAsyncKeyState(0x1B) != 0) return true;
                await Task.Delay(20);
            }
            return false;
        }
    }
}
