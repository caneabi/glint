using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Glint
{
    // Owns every frame passed to Add.
    class Stitcher : IDisposable
    {
        readonly List<Bitmap> strips = new List<Bitmap>();
        Bitmap first, last;
        int[][] prev;
        int top = -1, bot = -1, initialFooter, height;
        int maxHeight = int.MaxValue;
        public int Height { get { return height; } }
        public bool Full => height >= maxHeight;

        internal void LimitHeight(int limit)
        {
            maxHeight = Math.Max(1, limit);
            if (strips.Count == 0) height = Math.Min(height, maxHeight);
        }

        static int[][] Hashes(Bitmap b)
        {
            var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int bands = Math.Min(8, Math.Max(1, b.Width / 12));
                var res = new int[bands + 1][];
                for (int j = 0; j <= bands; j++) res[j] = new int[b.Height];
                int from = b.Width / 10, to = b.Width - b.Width / 10; // skip scrollbars
                var row = new int[to - from];
                for (int y = 0; y < b.Height; y++)
                {
                    Marshal.Copy(d.Scan0 + y * d.Stride + from * 4, row, 0, row.Length);
                    int full = 17, x = 0;
                    for (int j = 1; j <= bands; j++)
                    {
                        int hash = 17, end = row.Length * j / bands;
                        while (x < end) hash = unchecked(hash * 31 + (row[x++] & 0xffffff));
                        res[j][y] = hash;
                        full = unchecked(full * 31 + hash);
                    }
                    res[0][y] = full;
                }
                return res;
            }
            finally { b.UnlockBits(d); }
        }

        // A row that occurs only once in each frame can vote for a displacement.
        // Ignore repeated rows so blank space and identical result cards don't win.
        static void IndexRows(Dictionary<int, int> index, int[] rows)
        {
            index.Clear();
            for (int y = 0; y < rows.Length; y++)
                index[rows[y]] = index.ContainsKey(rows[y]) ? -1 : y;
        }

        int BandOffset(int[][] cur, out int t, out int u)
        {
            int h = cur[0].Length;
            var before = new Dictionary<int, int>(h);
            var after = new Dictionary<int, int>(h);
            int[] votes = new int[h], tops = new int[h], bottoms = new int[h], low = new int[h], high = new int[h];
            int best = 0, total = 0, stationary = 0;
            var margins = new int[cur.Length];
            t = u = 0;
            for (int j = 1; j < cur.Length; j++)
            {
                var old = prev[j];
                var next = cur[j];
                int start = 0, end = 0;
                while (start < h && old[start] == next[start]) start++;
                if (start == h)
                {
                    int changes = 0;
                    for (int y = 1; y < h; y++)
                        if (next[y] != next[y - 1]) changes++;
                    if (changes >= 8) stationary++;
                    continue;
                }
                while (end < h - start && old[h - end - 1] == next[h - end - 1]) end++;
                margins[j] = end;
                IndexRows(before, old);
                IndexRows(after, next);
                foreach (var row in after)
                {
                    int y = row.Value, source;
                    if (y < start || !before.TryGetValue(row.Key, out source) || source <= y || source >= h - end) continue;
                    int dy = source - y;
                    if (h - start - end - dy < 8) continue;
                    low[dy] = votes[dy] == 0 ? y : Math.Min(low[dy], y);
                    high[dy] = Math.Max(high[dy], y);
                    tops[dy] = votes[dy] == 0 ? start : Math.Min(tops[dy], start);
                    bottoms[dy] = votes[dy] == 0 ? end : Math.Min(bottoms[dy], end);
                    if (++votes[dy] > votes[best]) best = dy;
                    total++;
                }
            }
            if (total == 0 && stationary * 2 >= cur.Length - 1) return 0;
            if (votes[best] < 6 || votes[best] * 2 <= total || high[best] - low[best] < 8) return -1;
            t = tops[best];
            u = bottoms[best];
            // A band straddling a sticky panel and the page can underestimate the footer.
            int agreeing = 0, candidate = 0;
            for (int j = 1; j < cur.Length; j++)
            {
                if (margins[j] <= u || margins[j] + t + best >= h) continue;
                int n = 0;
                for (int k = 1; k < cur.Length; k++) if (margins[k] == margins[j]) n++;
                if (n > agreeing) { candidate = margins[j]; agreeing = n; }
            }
            if (agreeing * 2 >= cur.Length - 1) u = candidate;
            return best;
        }

        int Align(int[] prev, int[] cur, out int t, out int u)
        {
            int h = cur.Length;
            t = u = 0;
            while (t < h && cur[t] == prev[t]) t++;
            if (t == h) return 0;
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
            return bestDy;
        }

        public enum Match { Added, Unchanged, NoOverlap }
        public bool Add(Bitmap b) { return TryAdd(b) == Match.Added; }

        // Rejected frames must not change the last good anchor or its fixed margins.
        public Match TryAdd(Bitmap b)
        {
            if (Full) { b.Dispose(); return Match.Unchanged; }
            if (first != null && b.Size != first.Size) { b.Dispose(); return Match.NoOverlap; }
            var cur = Hashes(b);
            if (first == null) { first = last = b; prev = cur; height = Math.Min(b.Height, maxHeight); return Match.Added; }
            int t, u;
            int bestDy = BandOffset(cur, out t, out u);
            if (bestDy <= 0)
            {
                int full = Align(prev[0], cur[0], out t, out u);
                if (full >= 0 || bestDy < 0) bestDy = full;
            }
            if (bestDy == 0) { b.Dispose(); return Match.Unchanged; }
            int h = b.Height, a = top < 0 ? t : Math.Min(top, t), z = bot < 0 ? u : Math.Min(bot, u);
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
            // Keep the start of the new content. The fixed footer is drawn separately.
            int rows = Math.Min(bestDy, maxHeight - height);
            strips.Add(Imaging.Crop(b, new Rectangle(0, h - z - bestDy, b.Width, rows)));
            height += rows;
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

        // A sticky panel may move once as the page header disappears. Keep that
        // initial movement, then extend the panel background instead of its controls.
        void DrawSidebar(Graphics g, bool right)
        {
            int w = first.Width, h = first.Height, limit = w * 2 / 5;
            if (limit < 32 || h < 100) return;
            int x = right ? w - limit : 0;
            int[] a = EdgePixels(first, x, limit), b = EdgePixels(last, x, limit);
            int block = Math.Max(8, w / 64), shift = -1, width = 0, evidence = 0;
            var old = new int[h];
            var current = new int[h];
            var index = new Dictionary<int, int>(h);
            int[] votes = new int[Math.Min(h / 4, height - h - 1) + 1];
            for (int i = 0; i + block <= limit; i += block)
            {
                int start = right ? limit - i - block : i;
                for (int y = 0; y < h; y++)
                {
                    int p = y * limit + start, u = 17, v = 17;
                    for (int j = p; j < p + block; j++)
                    {
                        u = unchecked(u * 31 + a[j]);
                        v = unchecked(v * 31 + b[j]);
                    }
                    old[y] = u;
                    current[y] = v;
                }
                IndexRows(index, old);
                Array.Clear(votes, 0, votes.Length);
                int best = 0;
                for (int y = h / 5; y < h - h / 5; y++)
                {
                    int source;
                    if (!index.TryGetValue(current[y], out source)) continue;
                    int d = source - y;
                    if (d >= 0 && d < votes.Length && ++votes[d] > votes[best]) best = d;
                }
                if (shift < 0 && votes[best] >= 8) shift = best;
                if (shift < 0 && i > w / 10) return;
                if (shift < 0) continue;
                int mismatch = 0;
                for (int y = 0; y < h - shift; y++)
                    if (old[y + shift] != current[y]) mismatch++;
                if (mismatch > h / 20) break;
                evidence += votes[shift];
                width = i + block;
            }
            if (evidence < 16 || width < 2 * block) return;
            int left = right ? w - width : 0;
            var panel = new Rectangle(left, 0, width, h);
            g.DrawImage(first, panel, panel, GraphicsUnit.Pixel);
            if (shift > 0)
                g.DrawImage(last, new Rectangle(left, h, width, shift), new Rectangle(left, h - shift, width, shift), GraphicsUnit.Pixel);
            // Sample the dominant panel color, not a single icon or scrollbar pixel.
            var colors = new Dictionary<int, int>();
            int background = 0, count = 0;
            for (int row = 0; row < h; row += 5)
                for (int col = 0; col < width; col += 5)
                {
                    int color = b[row * limit + (right ? limit - 1 - col : col)];
                    colors.TryGetValue(color, out int n);
                    colors[color] = n + 1;
                    if (n + 1 > count) { count = n + 1; background = color; }
                }
            using (var brush = new SolidBrush(Color.FromArgb(background)))
                g.FillRectangle(brush, left, h + shift, width, height - h - shift);
        }

        static int[] EdgePixels(Bitmap image, int x, int width)
        {
            var pixels = new int[width * image.Height];
            var data = image.LockBits(new Rectangle(x, 0, width, image.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < image.Height; y++)
                    Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * width, width);
            }
            finally { image.UnlockBits(data); }
            return pixels;
        }

        public Bitmap Result()
        {
            if (first == null) return null;
            if (strips.Count == 0) return Imaging.Crop(first, new Rectangle(0, 0, first.Width, height));
            int footer = Math.Max(bot, 0);
            var r = new Bitmap(first.Width, height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(r))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                int y = first.Height - initialFooter;
                g.DrawImage(first, new Rectangle(0, 0, first.Width, y), new Rectangle(0, 0, first.Width, y), GraphicsUnit.Pixel);
                foreach (var s in strips) { g.DrawImageUnscaled(s, 0, y); y += s.Height; }
                if (footer > 0) g.DrawImage(last, new Rectangle(0, y, first.Width, footer), new Rectangle(0, last.Height - footer, first.Width, footer), GraphicsUnit.Pixel);
                DrawSidebar(g, false);
                DrawSidebar(g, true);
            }
            return r;
        }
    }
}
