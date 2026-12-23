using System;
using System.Drawing;
using System.Windows.Forms;

namespace Glint
{
    sealed class UpdateDialog : Form
    {
        readonly string version;
        readonly string message = L.T("Save your work first. Glint will restart to finish the update.");
        readonly float scale = Ui.F;
        readonly int bodyHeight;

        public UpdateDialog(string version)
        {
            this.version = version;
            Text = L.T("Update ready");
            AccessibleDescription = version + ". " + message;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Ui.Bg;
            DoubleBuffered = true;
            using (var g = CreateGraphics())
            {
                var later = new ActionButton(L.T("Later"), DialogResult.Cancel, 0);
                var restart = new ActionButton(L.T("Restart now"), DialogResult.OK, 1);
                int button = Math.Max(134, (int)Math.Ceiling(Math.Max(g.MeasureString(later.Text, Ui.Font).Width, g.MeasureString(restart.Text, Ui.Font).Width)) + 32);
                int width = Math.Max(344, Math.Max(2 * button + 58, 48 + (int)Math.Ceiling(g.MeasureString(Text, Ui.Title).Width)));
                bodyHeight = (int)Math.Ceiling(g.MeasureString(message, Ui.Font, width - 56).Height);
                int top = 156 + bodyHeight;
                ClientSize = Ui.S(width, top + 58);
                int x = (ClientSize.Width - Ui.S(10)) / 2 - Ui.S(button);
                later.SetBounds(x, Ui.S(top), Ui.S(button), Ui.S(34));
                restart.SetBounds(ClientSize.Width - x - Ui.S(button), Ui.S(top), Ui.S(button), Ui.S(34));
                Controls.AddRange(new Control[] { later, restart });
                CancelButton = later;
                ActiveControl = later;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.Rounded(Handle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Ui.Prepare(g);
            g.ScaleTransform(scale, scale);
            float width = ClientSize.Width / scale;
            Brand.DrawMark(g, new Rectangle((int)Math.Round(width / 2) - 18, 24, 36, 36), Ui.Text, Ui.Accent);
            Ui.Center(g, Text, Ui.Title, Ui.Text, new RectangleF(0, 71, width, 28));
            Ui.Center(g, version, Ui.Small, Ui.Dim, new RectangleF(0, 100, width, 18));
            using (var text = new SolidBrush(Ui.Text))
            using (var format = new StringFormat { Alignment = StringAlignment.Center })
                g.DrawString(message, Ui.Font, text, new RectangleF(27, 133, width - 54, bodyHeight + 3), format);
        }

        sealed class ActionButton : Button
        {
            readonly float scale = Ui.F;
            bool hot, pressed;

            public ActionButton(string caption, DialogResult result, int index)
            {
                Text = caption;
                DialogResult = result;
                TabIndex = index;
                Cursor = Cursors.Hand;
                FlatStyle = FlatStyle.Flat;
                DoubleBuffered = true;
            }

            protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); Invalidate(); }
            protected override void OnMouseDown(MouseEventArgs e) { pressed = e.Button == MouseButtons.Left; base.OnMouseDown(e); Invalidate(); }
            protected override void OnMouseCaptureChanged(EventArgs e) { pressed = false; base.OnMouseCaptureChanged(e); Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                Ui.Prepare(g);
                g.Clear(Ui.Bg);
                g.ScaleTransform(scale, scale);
                bool primary = DialogResult == DialogResult.OK;
                var color = primary ? Ui.Accent : Ui.Well;
                var bounds = new RectangleF(0, 0, Width / scale, Height / scale);
                Ui.Pill(g, bounds, color, Ui.ControlRadius);
                if (hot) Ui.Pill(g, bounds, pressed ? Color.FromArgb(36, Color.Black) : Color.FromArgb(26, Color.White), Ui.ControlRadius);
                Ui.Center(g, Text, Ui.Font, primary ? Color.Black : Ui.Text, bounds);
                if (Focused && ShowFocusCues)
                {
                    bounds.Inflate(-1, -1);
                    using (var path = Renderer.Round(bounds, Ui.ControlRadius))
                    using (var pen = new Pen(Ui.Text)) g.DrawPath(pen, path);
                }
            }
        }
    }
}
