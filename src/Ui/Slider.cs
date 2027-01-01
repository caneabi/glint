using System;
using System.Drawing;
using System.Windows.Forms;

namespace Glint
{
    class Slider : UiControl
    {
        readonly int min, max, step;
        readonly float zoom;
        public int Value;
        public Slider(int min, int max, int step, int value, int width, float scale = 0)
        {
            this.min = min; this.max = max; this.step = step;
            Value = Math.Max(min, Math.Min(max, value));
            zoom = scale > 0 ? scale : Ui.F;
            Size = new Size((int)Math.Round(width * zoom), (int)Math.Round(26 * zoom));
        }
        float TrackW { get { return Width / zoom - 52; } }
        void SetFrom(int x)
        {
            int v = min + (int)Math.Round((x / zoom - 8.0) / (TrackW - 16) * (max - min) / step) * step;
            v = Math.Max(min, Math.Min(max, v));
            if (v != Value) { Value = v; Fire(); }
        }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) SetFrom(e.X); }
        protected override void OnMouseMove(MouseEventArgs e) { if (e.Button == MouseButtons.Left) SetFrom(e.X); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.Prepare(g);
            g.Clear(BackColor);
            g.ScaleTransform(zoom, zoom);
            float cy = Height / zoom / 2f, kx = 8 + (TrackW - 16) * (Value - min) / (float)(max - min);
            Ui.Pill(g, new RectangleF(0, cy - 2, TrackW, 4), Ui.Well, 4);
            Ui.Pill(g, new RectangleF(0, cy - 2, kx, 4), Enabled ? Ui.Accent : Ui.Line, 4);
            int knob = (int)Math.Round(14 * zoom);
            Ui.Disc(g, (int)Math.Round(kx * zoom) - knob / 2, (Height - knob) / 2, knob, Enabled ? Color.White : Ui.Dim);
            Ui.Center(g, Value + " %", Ui.Small, Enabled ? Ui.Text : Ui.Dim, new RectangleF(TrackW + 4, 0, 48, Height / zoom));
        }
    }
}
