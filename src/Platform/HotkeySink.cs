using System;
using System.Windows.Forms;

namespace Glint
{
    class HotkeySink : NativeWindow
    {
        public Action<int> Pressed;
        public HotkeySink() { CreateHandle(new CreateParams()); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312 && Pressed != null) Pressed(m.WParam.ToInt32());
            base.WndProc(ref m);
        }
    }
}
