using System;
using System.Drawing;
using System.Windows.Forms;

namespace Glint
{
    // Keep WinForms scrolling and focus tracking. The viewport clips the OS scrollbar.
    sealed class SettingsViewport : PassPanel
    {
        sealed class Scroller : PassPanel
        {
            public void ScrollWheel(MouseEventArgs e) { base.OnMouseWheel(e); }
        }
        readonly Scroller scroll = new Scroller { AutoScroll = true };
        readonly SettingsPage page;
        readonly Thumb thumb;

        public SettingsViewport(SettingsPage page)
        {
            this.page = page;
            page.Viewport = this;
            thumb = new Thumb(this);
            Controls.Add(scroll);
            Controls.Add(thumb);
            thumb.BringToFront();
            scroll.Controls.Add(page);
            page.LocationChanged += delegate { thumb.Invalidate(); };
        }

        public void Fit()
        {
            int height = Math.Max(page.ContentHeight, ClientSize.Height);
            bool overflow = height > ClientSize.Height;
            // Overlay the existing right margin. The page always gets the full width.
            int width = Math.Max(1, ClientSize.Width);
            int gutter = Ui.S(18);
            scroll.SuspendLayout();
            scroll.Size = new Size(width + (overflow ? SystemInformation.VerticalScrollBarWidth : 0), ClientSize.Height);
            page.Size = new Size(width, height);
            scroll.ResumeLayout(true);
            int inset = Ui.S(10);
            thumb.SetBounds(width - gutter - Ui.S(5), inset, gutter, Math.Max(0, ClientSize.Height - 2 * inset));
            thumb.Visible = overflow;
            thumb.Invalidate();
        }

        sealed class Thumb : Control
        {
            readonly SettingsViewport host;
            int dragOffset;
            bool hover;
            int Range { get { return Math.Max(0, host.page.Height - host.ClientSize.Height); } }
            int Length { get { return Math.Min(Height, Math.Max(Ui.S(28), (int)((long)Height * host.ClientSize.Height / Math.Max(1, host.page.Height)))); } }
            int Position { get { return (int)Math.Round(-host.page.Top * (double)(Height - Length) / Math.Max(1, Range)); } }

            public Thumb(SettingsViewport host)
            {
                this.host = host;
                BackColor = Ui.Bg;
                TabStop = false;
                DoubleBuffered = true;
                AccessibleRole = AccessibleRole.ScrollBar;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Ui.Bg);
                if (Range == 0) return;
                Ui.Prepare(e.Graphics);
                int w = Ui.S(hover || Capture ? 5 : 3);
                Ui.Pill(e.Graphics, new RectangleF((Width - w) / 2, Position, w, Length),
                    Capture ? Ui.Accent : hover ? Ui.Dim : Ui.Well, w);
            }

            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); }
            protected override void OnMouseCaptureChanged(EventArgs e) { Invalidate(); }
            protected override void OnMouseWheel(MouseEventArgs e)
            {
                host.scroll.ScrollWheel(e);
            }

            void MoveTo(int y)
            {
                host.scroll.AutoScrollPosition = new Point(0, Math.Max(0, Math.Min(y, Range)));
                Invalidate();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                dragOffset = e.Y - Position;
                if (dragOffset < 0 || dragOffset >= Length)
                {
                    Capture = false;
                    MoveTo(-host.page.Top + (dragOffset < 0 ? -host.ClientSize.Height : host.ClientSize.Height));
                }
                else Capture = true;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (Capture && e.Button == MouseButtons.Left)
                    MoveTo((int)Math.Round((e.Y - dragOffset) * (double)Range / Math.Max(1, Height - Length)));
            }
        }
    }
}
