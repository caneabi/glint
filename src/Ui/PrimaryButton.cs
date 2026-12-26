using System.Drawing;
using System.Windows.Forms;

namespace Glint
{
    class PrimaryButton : UiControl
    {
        public string Caption;
        bool down;
        public PrimaryButton(string text, Size size) { Caption = text; Size = size; BackColor = Ui.Bg; }
        static readonly Font Face = new Font("Segoe UI Semibold", 14f, GraphicsUnit.Pixel);
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            down = false; Invalidate();
            if (ClientRectangle.Contains(e.Location)) Fire();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Begin(e);
            var fill = down ? Color.FromArgb(226, 68, 62) : hot ? Color.FromArgb(255, 104, 97) : Brand.Pixel;
            Ui.Pill(g, new RectangleF(0, 0, LW - 1, LH - 1), fill, 24);
            Ui.Center(g, Caption, Face, Brand.Dark, new RectangleF(0, 0, LW, LH));
        }
    }

    class TextButton : UiControl
    {
        public string Caption;
        public TextButton(string text, Size size) { Caption = text; Size = size; BackColor = Ui.Bg; }
        protected override void OnMouseDown(MouseEventArgs e) { Fire(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Begin(e);
            Ui.Center(g, Caption, Ui.Small, hot ? Ui.Text : Ui.Dim, new RectangleF(0, 0, LW, LH));
        }
    }
}
