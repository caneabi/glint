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
    // Owns every frame passed to Add.
    class Stitcher : IDisposable
    {
        readonly List<Bitmap> strips = new List<Bitmap>();
        Bitmap first, last;
        int[] prev;
        int top = -1, bot = -1, initialFooter, height;
        public int Height { get { return height; } }

        static int[] Hashes(Bitmap b)
        {
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var res = new int[b.Height];
                int from = b.Width / 10, to = b.Width - b.Width / 10; // skip scrollbars
                var row = new int[to - from];
                for (int y = 0; y < b.Height; y++)
                {
                    Marshal.Copy(d.Scan0 + y * d.Stride + from * 4, row, 0, row.Length);
                    int h = 17;
                    foreach (var v in row) h = unchecked(h * 31 + v);
                    res[y] = h;
                }
                return res;
            }
            finally { b.UnlockBits(d); }
        }

        public enum Match { Added, Unchanged, NoOverlap }
        public bool Add(Bitmap b) { return TryAdd(b) == Match.Added; }

        // Rejected frames must not change the last good anchor or its fixed margins.
        public Match TryAdd(Bitmap b)
        {
            var cur = Hashes(b);
            if (first == null) { first = last = b; prev = cur; height = b.Height; return Match.Added; }
            int h = cur.Length, t = 0, u = 0;
            while (t < h && cur[t] == prev[t]) t++;
            if (t == h) { b.Dispose(); return Match.Unchanged; }
            while (u < h - t && cur[h - 1 - u] == prev[h - 1 - u]) u++;
            int a = top < 0 ? t : Math.Min(top, t);
            int z = bot < 0 ? u : Math.Min(bot, u);
            int m = h - a - z;
            int bestDy = -1, bestScore = 0;
            int minimum = Math.Max(8, Math.Min(64, m / 5));
            for (int dy = 1; dy <= m - minimum; dy++)
            {
                int overlap = m - dy, hits = 0, moved = 0;
                for (int i = a; i < a + overlap; i++)
                {
                    if (prev[i + dy] == cur[i])
                    {
                        hits++;
                        // Blank space alone is not evidence of movement.
                        if (cur[i] != prev[i] && i > 0 && cur[i] != cur[i - 1]) moved++;
                    }
                    if (i - a + 1 - hits > overlap / 5) break;
                }
                int score = hits + 3 * moved;
                if (moved >= 3 && hits * 5 >= overlap * 4 && score > bestScore)
                { bestScore = score; bestDy = dy; }
            }
            if (bestDy < 0) { b.Dispose(); return Match.NoOverlap; }
            if (top < 0)
            {
                top = t; initialFooter = bot = u;
            }
            // Blank rows can initially look like part of the fixed footer.
            // Recover them from the previous frame when the margin shrinks.
            if (z < bot)
                strips.Add(Imaging.Crop(last, new Rectangle(0, h - bot, b.Width, bot - z)));
            top = a;
            bot = z;
            strips.Add(Imaging.Crop(b, new Rectangle(0, h - z - bestDy, b.Width, bestDy)));
            height += bestDy;
            prev = cur;
            if (last != first) last.Dispose();
            last = b;
            return Match.Added;
        }

        public void Dispose()
        {
            foreach (var s in strips) s.Dispose();
            strips.Clear();
            if (last != null && last != first) last.Dispose();
            if (first != null) first.Dispose();
            first = last = null;
        }

        public Bitmap Result()
        {
            if (first == null) return null;
            if (strips.Count == 0) return Imaging.Crop(first, new Rectangle(0, 0, first.Width, first.Height));
            int footer = Math.Max(bot, 0);
            var r = new Bitmap(first.Width, height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(r))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                int y = first.Height - initialFooter;
                g.DrawImage(first, new Rectangle(0, 0, first.Width, y), new Rectangle(0, 0, first.Width, y), GraphicsUnit.Pixel);
                foreach (var s in strips) { g.DrawImageUnscaled(s, 0, y); y += s.Height; }
                if (footer > 0) g.DrawImage(last, new Rectangle(0, y, first.Width, footer), new Rectangle(0, last.Height - footer, first.Width, footer), GraphicsUnit.Pixel);
            }
            return r;
        }
    }
}
