using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Glint
{
    // Both glass panels and the recording bar use per-pixel alpha at the actual monitor resolution.
    abstract class LayeredForm : Form
    {
        IntPtr dc, dib, old, bits;
        Bitmap frame;

        protected override CreateParams CreateParams
        {
            get { var c = base.CreateParams; c.ExStyle |= 0x80000; return c; }
        }

        protected IntPtr FrameBits => bits;

        protected Bitmap EnsureFrame()
        {
            if (frame != null && frame.Size == Size) return frame;
            FreeFrame();
            var info = new Native.BITMAPINFO { Size = 40, Width = Width, Height = -Height, Planes = 1, BitCount = 32 };
            dc = Native.CreateCompatibleDC(IntPtr.Zero);
            dib = Native.CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
            old = Native.SelectObject(dc, dib);
            frame = new Bitmap(Width, Height, Width * 4, PixelFormat.Format32bppPArgb, bits);
            return frame;
        }

        protected void PresentFrame(byte alpha = 255)
        {
            var pos = Location; var size = Size; var src = Point.Empty;
            var blend = new Native.BLENDFUNCTION { Alpha = alpha, Format = 1 };
            Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref pos, ref size, dc, ref src, 0, ref blend, 2);
        }

        protected void FreeFrame()
        {
            frame?.Dispose();
            frame = null;
            if (dc == IntPtr.Zero) return;
            Native.SelectObject(dc, old);
            Native.DeleteObject(dib);
            Native.DeleteDC(dc);
            dc = IntPtr.Zero;
        }

        protected override void OnHandleDestroyed(EventArgs e) { FreeFrame(); base.OnHandleDestroyed(e); }
        protected override void Dispose(bool disposing) { if (disposing) FreeFrame(); base.Dispose(disposing); }
    }
}
