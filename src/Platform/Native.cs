using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Glint
{
    static class Native
    {
        [DllImport("mfplat.dll", PreserveSig = false)]
        public static extern void MFCopyImage(IntPtr dest, int destStride, IntPtr source, int sourceStride, int rowBytes, int rows);

        [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
        [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] public static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32")] public static extern bool SetCursorPos(int x, int y);
        [StructLayout(LayoutKind.Sequential)] struct CursorInfo { public int Size, Flags; public IntPtr Cursor; public Point Position; }
        [StructLayout(LayoutKind.Sequential)] struct IconInfo { public int Icon, X, Y; public IntPtr Mask, Color; }
        [DllImport("user32")] static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32")] static extern bool GetIconInfo(IntPtr cursor, out IconInfo info);
        [DllImport("user32")] static extern IntPtr CreateIconIndirect(ref IconInfo info);
        [DllImport("gdi32")] static extern int IntersectClipRect(IntPtr dc, int left, int top, int right, int bottom);
        [DllImport("user32")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int width, int height, int step, IntPtr brush, int flags);

        static void ReleaseBitmaps(IconInfo icon)
        {
            if (icon.Mask != IntPtr.Zero) DeleteObject(icon.Mask);
            if (icon.Color != IntPtr.Zero) DeleteObject(icon.Color);
        }

        internal static IntPtr CreateHandCursor(Bitmap image)
        {
            var handle = image.GetHicon();
            try
            {
                if (!GetIconInfo(handle, out var icon)) return IntPtr.Zero;
                try
                {
                    icon.Icon = 0;
                    icon.X = image.Width / 2;
                    icon.Y = image.Height / 2;
                    return CreateIconIndirect(ref icon);
                }
                finally { ReleaseBitmaps(icon); }
            }
            finally { DestroyIcon(handle); }
        }

        public static void DrawCursor(IntPtr dc, Rectangle area)
        {
            var info = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
            if (!GetCursorInfo(ref info) || info.Flags != 1 || !area.Contains(info.Position) ||
                !GetIconInfo(info.Cursor, out var icon)) return;
            try
            {
                // Keep the padding on odd-sized frames clear when the pointer leaves the edge.
                IntersectClipRect(dc, 0, 0, area.Width, area.Height);
                DrawIconEx(dc, info.Position.X - area.X - icon.X, info.Position.Y - area.Y - icon.Y,
                    info.Cursor, 0, 0, 0, IntPtr.Zero, 3);
            }
            finally { ReleaseBitmaps(icon); }
        }
        [DllImport("user32")] public static extern void mouse_event(uint f, int x, int y, int d, IntPtr e);
        [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int cy, uint f);
        [DllImport("user32")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
        [DllImport("user32")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
        [StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO { public int Size; public uint Flags; public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret; public RECT CaretRect; }
        public static bool CaretActive()
        {
            var i = new GUITHREADINFO { Size = Marshal.SizeOf(typeof(GUITHREADINFO)) };
            return GetGUIThreadInfo(0, ref i) && i.Caret != IntPtr.Zero;
        }
        public delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("kernel32")] static extern uint GetCurrentThreadId();

        // A hotkey from the keyboard hook doesn't grant focus, so borrow the foreground thread's input.
        public static void ForceForeground(IntPtr h)
        {
            uint pid, other = GetWindowThreadProcessId(GetForegroundWindow(), out pid), me = GetCurrentThreadId();
            bool attached = other != 0 && other != me && AttachThreadInput(me, other, true);
            BringWindowToTop(h);
            SetForegroundWindow(h);
            if (attached) AttachThreadInput(me, other, false);
        }
        [DllImport("user32", EntryPoint = "GetWindowLongW")] public static extern int GetWindowLong(IntPtr h, int i);
        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [DllImport("user32")] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
#if SELFTEST
        [DllImport("user32")] public static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
#endif
        [DllImport("kernel32")] public static extern IntPtr GetModuleHandle(string n);
        [DllImport("user32")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point pos, ref Size size, IntPtr src, ref Point srcPos, int key, ref BLENDFUNCTION b, int flags);
        [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32")] public static extern int GetSystemMetrics(int i);
        [DllImport("user32")] public static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT t);
        [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO i, uint u, out IntPtr bits, IntPtr sec, uint off);
        [DllImport("dwmapi")] public static extern int DwmFlush();
        [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
        [DllImport("dwmapi")] public static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
        [StructLayout(LayoutKind.Sequential)] public struct MARGINS { public int L, R, T, B; }
        [StructLayout(LayoutKind.Sequential)] public struct TRACKMOUSEEVENT { public int Size; public uint Flags; public IntPtr Hwnd; public uint Hover; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFO { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; public int Colors; }
        public static void Rounded(IntPtr h) { int v = 2; DwmSetWindowAttribute(h, 33, ref v, 4); }
        [DllImport("user32")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32")] public static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
        [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int s);
        [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int r, int s);
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

        [StructLayout(LayoutKind.Sequential)]
        struct ULWINFO { public int Size; public IntPtr Dst, DstPos, WinSize, Src, SrcPos; public int Key; public IntPtr Blend; public int Flags; public IntPtr Dirty; }
        [DllImport("user32")] static extern bool UpdateLayeredWindowIndirect(IntPtr h, ref ULWINFO info);

        // Pushes only the changed part of a layered window, a full update of a huge window is slow.
        public static bool UpdateLayeredDirty(IntPtr h, IntPtr srcDc, System.Drawing.Rectangle dirty)
        {
            IntPtr mem = Marshal.AllocHGlobal(8 + 4 + 16);
            try
            {
                Marshal.WriteInt64(mem, 0); // source point 0,0
                Marshal.StructureToPtr(new BLENDFUNCTION { Alpha = 255, Format = 1 }, mem + 8, false);
                Marshal.StructureToPtr(new RECT { L = dirty.Left, T = dirty.Top, R = dirty.Right, B = dirty.Bottom }, mem + 12, false);
                var info = new ULWINFO { Size = Marshal.SizeOf(typeof(ULWINFO)), Src = srcDc, SrcPos = mem, Blend = mem + 8, Flags = 2, Dirty = mem + 12 };
                return UpdateLayeredWindowIndirect(h, ref info);
            }
            finally { Marshal.FreeHGlobal(mem); }
        }

        public static Rectangle WindowBounds(IntPtr h)
        {
            RECT r;
            if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0) return Rectangle.Empty;
            return Rectangle.FromLTRB(r.L, r.T, r.R, r.B);
        }

        public struct WinInfo { public IntPtr H; public Rectangle R; public bool Desktop; }

        internal static bool IsShown(IntPtr h) =>
            h != IntPtr.Zero && IsWindowVisible(h) && !IsIconic(h) &&
            (DwmGetWindowAttribute(h, 14, out int cloaked, 4) != 0 || cloaked == 0);

        internal static bool IsDesktop(IntPtr h)
        {
            var cls = new StringBuilder(64);
            GetClassName(h, cls, 64);
            string name = cls.ToString();
            return name == "Progman" || name == "WorkerW";
        }

        // Top-level windows, topmost first.
        public static List<WinInfo> VisibleWindows()
        {
            var list = new List<WinInfo>();
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsShown(h)) return true;
                if ((GetWindowLong(h, -20) & 0x20) != 0) return true; // WS_EX_TRANSPARENT, overlays from other tools
                var b = WindowBounds(h);
                if (b.Width <= 20 || b.Height <= 20) return true;
                list.Add(new WinInfo { H = h, R = b, Desktop = IsDesktop(h) });
                return true;
            }, IntPtr.Zero);
            return list;
        }
    }
}
