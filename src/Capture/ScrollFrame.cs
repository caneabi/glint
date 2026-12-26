using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Glint
{
    internal sealed class ScrollFrame : IDisposable
    {
        readonly List<Edge> edges = new List<Edge>();

        public static ScrollFrame ShowAround(Rectangle area)
        {
            var frame = new ScrollFrame();
            try
            {
                const int t = 2;
                var outer = Rectangle.Inflate(area, t, t);
                var monitor = Screen.FromRectangle(area).Bounds;
                outer.Intersect(monitor.Contains(area) ? monitor : SystemInformation.VirtualScreen);
                foreach (var screen in Screen.AllScreens)
                {
                    var bounds = screen.Bounds;
                    frame.Add(area, bounds, new Rectangle(outer.Left, outer.Top, outer.Width, t));
                    frame.Add(area, bounds, new Rectangle(outer.Left, outer.Bottom - t, outer.Width, t));
                    frame.Add(area, bounds, new Rectangle(outer.Left, outer.Top + t, t, outer.Height - 2 * t));
                    frame.Add(area, bounds, new Rectangle(outer.Right - t, outer.Top + t, t, outer.Height - 2 * t));
                }
                return frame;
            }
            catch { frame.Dispose(); throw; }
        }

        void Add(Rectangle area, Rectangle screen, Rectangle strip)
        {
            var r = Rectangle.Intersect(screen, strip);
            if (r.Width <= 0 || r.Height <= 0) return;
            var edge = new Edge { Bounds = r };
            edges.Add(edge);
            // At a monitor edge, draw inside only when Windows can exclude that strip from screenshots.
            if (area.IntersectsWith(r) && !Imaging.ExcludeFromCapture(edge.Handle)) return;
            Native.SetWindowPos(edge.Handle, new IntPtr(-1), r.X, r.Y, r.Width, r.Height, 0x10);
            if (edge.Bounds != r) return;
            edge.Show();
            edge.Update();
        }

        public void Dispose()
        {
            foreach (var edge in edges) edge.Dispose();
            edges.Clear();
        }

        sealed class Edge : Form
        {
            public Edge()
            {
                FormBorderStyle = FormBorderStyle.None;
                AutoScaleMode = AutoScaleMode.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                BackColor = Brand.Pixel;
                TransparencyKey = Color.Black;
            }

            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get
                {
                    var c = base.CreateParams;
                    c.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000; // layered, click-through, tool window, no activation
                    return c;
                }
            }
        }
    }
}
