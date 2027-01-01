using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Glint
{
    sealed class TrayIcon : IDisposable
    {
        const int Callback = 0x8071, Add = 0, Modify = 1, Delete = 2, SetVersion = 4;
        static readonly int TaskbarCreated = RegisterWindowMessage("TaskbarCreated");

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NotifyData
        {
            public int Size;
            public IntPtr Window;
            public int Id, Flags, Message;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
            public int State, StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
            public int Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
            public int InfoFlags;
            public Guid Guid;
            public IntPtr BalloonIcon;
        }

        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(int action, ref NotifyData data);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string name, string title);
        [DllImport("user32")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
        [DllImport("user32")] static extern IntPtr CreateIconFromResourceEx(int[] bits, int bytes, bool icon, int version, int width, int height, int flags);

        NotifyData data;
        bool visible, added, version4, light;
        int size;
        public Action<bool> Click;

        public TrayIcon(IntPtr hwnd)
        {
            data.Size = Marshal.SizeOf(typeof(NotifyData));
            data.Window = hwnd;
            data.Id = 1;
            data.Message = Callback;
            data.Flags = 1 | 2 | 4 | 0x80; // message, icon, tip, show standard tooltip in version 4
            data.Tip = "Glint";
            data.Version = 4;
        }

        public bool Visible
        {
            get => visible;
            set
            {
                visible = value && data.Window != IntPtr.Zero;
                if (visible) Update();
                else
                {
                    if (added) Shell_NotifyIcon(Delete, ref data);
                    added = false;
                    if (data.Icon != IntPtr.Zero) Native.DestroyIcon(data.Icon);
                    data.Icon = IntPtr.Zero;
                }
            }
        }

        public void Message(int msg, IntPtr wParam, IntPtr lParam)
        {
            if (!visible) return;
            if (msg == Callback)
            {
                int code = (int)(lParam.ToInt64() & 0xffff);
                if (code == 0x7b || (!version4 && code == 0x205)) Click?.Invoke(true);
                else if (code == 0x400 || code == 0x401 || (!version4 && code == 0x202)) Click?.Invoke(false);
            }
            else if (msg == TaskbarCreated && msg != 0)
            {
                added = false;
                Update();
            }
            else if (msg == 0x1a || msg == 0x31a || msg == 0x2e0 || msg == 0x7e) Update();
        }

        void Update()
        {
            uint dpi = Native.GetDpiForWindow(FindWindow("Shell_TrayWnd", null));
            int width = dpi == 0 ? Native.GetSystemMetrics(49) : GetSystemMetricsForDpi(49, dpi);
            width = Math.Max(16, Math.Min(80, width));
            bool theme = false;
            try
            {
                const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                theme = Equals(Registry.GetValue(key, "SystemUsesLightTheme", 0), 1);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is System.IO.IOException) { }
            if (data.Icon == IntPtr.Zero || size != width || light != theme)
            {
                var icon = Draw(width, theme);
                if (icon == IntPtr.Zero) return;
                if (data.Icon != IntPtr.Zero) Native.DestroyIcon(data.Icon);
                data.Icon = icon;
                size = width;
                light = theme;
            }
            if (added && Shell_NotifyIcon(Modify, ref data)) return;
            added = Shell_NotifyIcon(Add, ref data) || Shell_NotifyIcon(Modify, ref data);
            version4 = added && Shell_NotifyIcon(SetVersion, ref data);
        }

        static IntPtr Draw(int n, bool light)
        {
            // RT_ICON stores a bottom-up BGRA bitmap followed by a 1-bit AND mask.
            int mask = 10 + n * n, stride = (n + 31) / 32;
            var bits = new int[mask + n * stride];
            bits[0] = 40;
            bits[1] = n;
            bits[2] = n * 2;
            bits[3] = 1 | (32 << 16);
            int inset = n >= 24 ? 2 : 1, side = n - 2 * inset;
            int line = Math.Max(2, (int)Math.Round(side * 3.4f / 32));
            int arm = Math.Max(line + 2, (int)Math.Round(side * 10f / 32));
            int ink = light ? 0x1c1c1e : 0xf0f0f2;

            void Bar(int left, int top, int width, int height, int rgb, double radius)
            {
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int index = 10 + (n - 1 - inset - top - y) * n + inset + left + x;
                    int alpha = 255;
                    if (side >= 40)
                    {
                        double dx = Math.Max(0, radius - Math.Min(x, width - x - 1) - .5);
                        double dy = Math.Max(0, radius - Math.Min(y, height - y - 1) - .5);
                        double edge = radius + .5 - Math.Sqrt(dx * dx + dy * dy);
                        alpha = (int)(255 * Math.Max(0, Math.Min(1, edge)));
                        alpha += ((bits[index] >> 24) & 255) * (255 - alpha) / 255;
                    }
                    bits[index] = (alpha << 24) | rgb;
                }
            }
            double r = line * .5;
            Bar(0, 0, arm, line, ink, r);
            Bar(0, 0, line, arm, ink, r);
            Bar(side - arm, 0, arm, line, ink, r);
            Bar(side - line, 0, line, arm, ink, r);
            Bar(0, side - line, arm, line, ink, r);
            Bar(0, side - arm, line, arm, ink, r);
            Bar(side - arm, side - arm, arm, arm, 0xfd534c, arm * .18);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                if ((bits[10 + y * n + x] >> 24) == 0)
                    bits[mask + y * stride + x / 32] |= 1 << ((x & 31) ^ 7);
            return CreateIconFromResourceEx(bits, bits.Length * 4, true, 0x30000, n, n, 0);
        }

        public void Dispose()
        {
            Visible = false;
            data.Window = IntPtr.Zero;
            Click = null;
        }
    }
}
