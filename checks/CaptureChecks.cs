using System;
using System.Drawing;
using System.Threading.Tasks;

namespace Glint
{
    static partial class Regression
    {
        static void CaptureChecks()
        {
            ManualScrolling();
            foreach (int limit in new[] { 240, 400, 401, 520, 20000 })
            using (var st = new Stitcher())
            {
                st.Add(Frame(0));
                int wheels = 0;
                bool failed = ScrollCapture.Advance(st, limit, () => Frame(wheels * 120),
                    () => wheels++, ms => Task.FromResult(false)).GetAwaiter().GetResult();
                using (var image = st.Result())
                {
                    Check(!failed && st.Height == limit && image.Height == limit &&
                        wheels == Math.Max(0, (limit - 400 + 119) / 120), "Scroll height limit " + limit);
                    int footerStart = Math.Max(400, limit) - 30;
                    for (int y = 0; y < image.Height; y++)
                    {
                        var expected = y < 40 || y >= footerStart ? Color.Gray : Row(y - 40);
                        if (image.GetPixel(50, y).ToArgb() != expected.ToArgb())
                            throw new Exception("Wrong row at " + y + " for height " + limit);
                    }
                }
            }

            using (var doc = new EditorDocument(new Bitmap(32, 32)))
            {
                doc.Base.SetPixel(0, 0, Color.Red);
                doc.Base.SetPixel(31, 31, Color.Blue);
                Check(Overlay.Sample(doc.Base, Point.Empty).ToArgb() == Color.Red.ToArgb() &&
                    Overlay.Sample(doc.Base, new Point(31, 31)).ToArgb() == Color.Blue.ToArgb(),
                    "Loupe samples the cursor pixel at both screen edges");
                using (var image = doc.Export(null, 8))
                {
                    Check(image.Size == doc.Base.Size && image.GetPixel(0, 0).ToArgb() == Color.Red.ToArgb(),
                        "Export without a backdrop keeps dimensions and content");
                    image.SetPixel(0, 0, Color.Green);
                }
                Check(doc.Base.GetPixel(0, 0).ToArgb() == Color.Red.ToArgb(), "Export owns its pixels");
                using (var image = doc.Export(Renderer.Custom(Color.Black), 8))
                    Check(image.Width == 48 && image.Height == 48, "Backdrop keeps padding");
            }
        }

        static void ManualScrolling()
        {
            using (var st = new Stitcher())
            {
                st.Add(Frame(0));
                int sample = 0;
                int[] offsets = { 0, 0, 0, 0, 0, 0, 0, 113, 113, 980, 30, 113, 237, 237, 326 };
                bool failed = ScrollCapture.Follow(st, 20000, () => Frame(offsets[sample++]),
                    ms => Task.FromResult(sample == offsets.Length - 1)).GetAwaiter().GetResult();
                using (var image = st.Result())
                {
                    Check(!failed && sample == offsets.Length && image.Height == 726,
                        "Manual capture waits through pauses, recovers overlap and includes the last scroll on Esc");
                    for (int y = 40; y < image.Height - 30; y++)
                        if (image.GetPixel(50, y).ToArgb() != Row(y - 40).ToArgb())
                            throw new Exception("Manual scroll seam at " + y);
                }
            }
            using (var st = new Stitcher())
            {
                st.Add(Frame(0));
                bool failed = ScrollCapture.Follow(st, 20000, () => Frame(900),
                    ms => Task.FromResult(true)).GetAwaiter().GetResult();
                Check(failed && st.Height == 400, "Manual capture reports a gap and keeps the last good frame");
            }
            using (var st = new Stitcher())
            {
                st.Add(Frame(0));
                int samples = 0;
                bool failed = ScrollCapture.Follow(st, 543, () => Frame(++samples * 120),
                    ms => Task.FromResult(samples > 2)).GetAwaiter().GetResult();
                Check(!failed && samples == 2 && st.Height == 543, "Manual capture stops exactly at the height limit");
            }
        }
    }
}
