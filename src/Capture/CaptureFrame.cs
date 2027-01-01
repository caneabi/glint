using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Glint
{
    internal sealed class CaptureFrame : IDisposable
    {
        internal enum Kind { Scroll, Area, Window }
        internal const int Shade = 30;
        readonly List<Layer> layers = new List<Layer>();

        public static CaptureFrame ShowAround(Rectangle area, Kind kind = Kind.Scroll)
        {
            var frame = new CaptureFrame();
            try
            {
                var outer = Rectangle.Inflate(area, 2, 2);
                var monitor = Screen.FromRectangle(area).Bounds;
                outer.Intersect(monitor.Contains(area) ? monitor : SystemInformation.VirtualScreen);
                foreach (var screen in Screen.AllScreens)
                {
                    var bounds = screen.Bounds;
                    if (kind == Kind.Area)
                    {
                        if (area.IntersectsWith(bounds) && !area.Contains(bounds))
                            frame.Add(bounds, area, kind);
                        continue;
                    }
                    // Moving a window should only redraw narrow strips, even on a 4K monitor.
                    void Strip(int x, int y, int w, int h) =>
                        frame.Add(Rectangle.Intersect(bounds, new Rectangle(x, y, w, h)), kind == Kind.Scroll ? area : outer, kind);
                    Strip(outer.Left, outer.Top, outer.Width, 2);
                    Strip(outer.Left, outer.Bottom - 2, outer.Width, 2);
                    Strip(outer.Left, outer.Top + 2, 2, outer.Height - 4);
                    Strip(outer.Right - 2, outer.Top + 2, 2, outer.Height - 4);
                }
                return frame;
            }
            catch { frame.Dispose(); throw; }
        }

        void Add(Rectangle bounds, Rectangle frame, Kind kind)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            frame.Offset(-bounds.X, -bounds.Y);
            var layer = new Layer(frame, kind) { Bounds = bounds };
            layers.Add(layer);
            if (!Imaging.ExcludeFromCapture(layer.Handle) && kind == Kind.Scroll && frame.IntersectsWith(layer.ClientRectangle)) return;
            Native.SetWindowPos(layer.Handle, new IntPtr(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x10);
            if (layer.Bounds != bounds) return;
            layer.Render(false);
            layer.Show();
        }

        public void SetPaused(bool paused)
        {
            foreach (var layer in layers) layer.Render(paused);
        }

        public void Dispose()
        {
            foreach (var layer in layers) layer.Dispose();
            layers.Clear();
        }

        internal static void DrawBorder(Graphics g, Rectangle area, bool dashed, bool paused = false)
        {
            // All four sides sit just outside the last captured pixel.
            var r = Rectangle.FromLTRB(area.Left - 1, area.Top - 1, area.Right, area.Bottom);
            using (var dark = new Pen(Color.FromArgb(52, 0, 0, 0)))
            using (var light = new Pen(Color.FromArgb(paused ? 76 : dashed ? 154 : 105, 250, 250, 255)))
            {
                if (dashed) light.DashPattern = new[] { 5f, 4f };
                else r.Inflate(1, 1);
                g.DrawRectangle(dark, r);
                if (!dashed) r.Inflate(-1, -1);
                g.DrawRectangle(light, r);
            }
        }

        internal static void DrawArea(Graphics g, Rectangle area, bool paused)
        {
            g.Clear(Color.FromArgb(Shade, 0, 0, 0));
            g.CompositingMode = CompositingMode.SourceCopy;
            g.FillRectangle(Brushes.Transparent, area);
            g.CompositingMode = CompositingMode.SourceOver;
            DrawBorder(g, area, true, paused);
        }

        sealed class Layer : LayeredForm
        {
            readonly Rectangle frame;
            readonly Kind kind;

            public Layer(Rectangle frame, Kind kind)
            {
                this.frame = frame;
                this.kind = kind;
                FormBorderStyle = FormBorderStyle.None;
                AutoScaleMode = AutoScaleMode.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
            }

            internal void Render(bool paused)
            {
                using (var g = Graphics.FromImage(EnsureFrame()))
                {
                    if (kind == Kind.Area) DrawArea(g, frame, paused);
                    else if (kind == Kind.Scroll) g.Clear(Brand.Pixel);
                    else DrawBorder(g, Rectangle.Inflate(frame, -2, -2), false, paused);
                }
                PresentFrame();
                FreeFrame();
            }

            protected override bool ShowWithoutActivation => true;
            protected override CreateParams CreateParams
            {
                get
                {
                    var c = base.CreateParams;
                    c.ExStyle |= 0x20 | 0x80 | 0x8000000; // click-through, tool window, no activation
                    return c;
                }
            }
        }
    }
}
