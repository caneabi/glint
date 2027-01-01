using System;
using System.Drawing;
using System.Windows.Forms;

namespace Glint
{
    sealed class PickerMenu : ContextMenuStrip
    {
        internal const int ControlWidth = 192;
        internal readonly float ScaleFactor;

        internal static void Label(Graphics g, string text, float width, float height, float left, float right, Color color)
        {
            using (var ink = new SolidBrush(color))
            using (var format = new StringFormat { LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(text, Ui.Small, ink, new RectangleF(left, 0, width - left - right, height), format);
        }

        sealed class PopupRenderer : DarkRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                var g = e.Graphics;
                var state = g.Save();
                Ui.Prepare(g);
                var menu = (PickerMenu)e.ToolStrip;
                // The window region clips the outside. Fill the whole rim before smoothing its inner edge.
                g.Clear(Color.FromArgb(78, 78, 83));
                Ui.Pill(g, Rectangle.Inflate(menu.ClientRectangle, -1, -1), Segmented.Track, menu.Diameter - 2);
                g.Restore(state);
            }
        }

        float Diameter => Ui.ControlRadius * ScaleFactor;

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            int width = ClientSize.Width, height = ClientSize.Height;
            double radius = Diameter / 2;
            int rows = (int)Math.Ceiling(radius);
            if (rows < 2 || height < 2 * rows || width < 2 * rows) return;
            // GDI rounds a path differently on opposite edges. Mirror the same pixel rows at every corner.
            var region = new Region(new Rectangle(0, rows, width, height - 2 * rows));
            for (int y = 0; y < rows; y++)
            {
                double dy = radius - y - .5;
                int inset = (int)Math.Round(radius - Math.Sqrt(radius * radius - dy * dy));
                region.Union(new Rectangle(inset, y, width - 2 * inset, 1));
                region.Union(new Rectangle(inset, height - 1 - y, width - 2 * inset, 1));
            }
            Region = region;
        }

        internal PickerMenu(int width)
        {
            ScaleFactor = width / (float)ControlWidth;
            ShowImageMargin = ShowCheckMargin = DropShadowEnabled = false;
            Padding = new Padding((int)Math.Round(4 * ScaleFactor));
            BackColor = Segmented.Track;
            Renderer = new PopupRenderer();
            MinimumSize = MaximumSize = new Size(width, 0);
            Cursor = Cursors.Hand;
            HandleCreated += delegate
            {
                // Only the Glint renderer draws the outline. Suppress the DWM frame and shadow.
                int disabled = 1, noBorder = -2;
                Native.DwmSetWindowAttribute(Handle, 2, ref disabled, 4);
                Native.DwmSetWindowAttribute(Handle, 33, ref disabled, 4);
                Native.DwmSetWindowAttribute(Handle, 34, ref noBorder, 4);
            };
            MenuKit.PaintBeforeShow(this);
            Closing += (sender, e) =>
            {
                if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true;
            };
        }
    }
}
