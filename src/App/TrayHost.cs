using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Glint
{
    // Keep only the notification icon and shortcuts resident. The interactive
    // process owns all windows, settings writes and media libraries for a session.
    sealed class TrayHost : IDisposable
    {
        const int Dispatch = 0x8051;
        readonly EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, Tray.ShowEventName);
        readonly EventWaitHandle quit = new EventWaitHandle(false, EventResetMode.AutoReset, Tray.QuitEventName);
        readonly Queue<Action> posted = new Queue<Action>();
        readonly Queue<string> waiting = new Queue<string>();
        readonly WindowProc callback;
        readonly IntPtr handle, original;
        readonly Shortcuts keys;
        readonly TrayIcon icon;
        Process session;
        bool active, retiring, exiting, stopping;
        int sent;
        string area = "";
        DateTime nextCheck = DateTime.UtcNow.AddSeconds(15);

        public TrayHost()
        {
            handle = CreateWindowEx(0x80, "STATIC", "", unchecked((int)0x80000000), 0, 0, 0, 0,
                IntPtr.Zero, IntPtr.Zero, Native.GetModuleHandle(null), IntPtr.Zero);
            if (handle == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            callback = WindowMessage;
            original = SetWindowLongPtr(handle, -4, Marshal.GetFunctionPointerForDelegate(callback));
            if (original == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            icon = new TrayIcon(handle);
            icon.Click = menu => Send(menu ? "menu" : "open");
            keys = new Shortcuts(handle, action => Send("key " + action));
        }

        public void Run(string[] files, bool open)
        {
            Register();
            // Check once in the first workspace, including the restart after an update.
            if (Directory.Exists(Path.Combine(Settings.Dir, "Languages"))) waiting.Enqueue("languages");
            foreach (string file in files)
                Send("file " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(file)));
            if (open || !Settings.Current.StartInTray) Send("open");
            else if (keys.Failed.Count != 0) Send("conflicts");
            if (SetTimer(handle, new UIntPtr(1), 250, IntPtr.Zero) == UIntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            while (!exiting && GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref msg);
        }

        void Register()
        {
            icon.Visible = Settings.Current.ShowTray;
            KeyHook.Install(Post);
            keys.Register();
        }

        void Suspend()
        {
            keys.Suspend();
            KeyHook.Uninstall();
        }

        void Post(Action action)
        {
            lock (posted) posted.Enqueue(action);
            PostMessage(handle, Dispatch, IntPtr.Zero, IntPtr.Zero);
        }

        IntPtr WindowMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l)
        {
            try
            {
                if (msg == Dispatch)
                {
                    Action action;
                    lock (posted) action = posted.Count == 0 ? null : posted.Dequeue();
                    action?.Invoke();
                }
                else if (msg == 0x312) keys.Press(w.ToInt32());
                else if (msg == 0x10) Stop();
                else if (msg == 0x113)
                {
                    if (quit.WaitOne(0)) Stop();
                    else if (show.WaitOne(0)) Send("open");
                    else if (DateTime.UtcNow >= nextCheck)
                    {
                        nextCheck = DateTime.UtcNow.AddDays(1);
                        if (session != null || Settings.Current.AutoUpdate) Send("check");
                    }
                }
                else
                {
                    icon?.Message(msg, w, l);
                    return CallWindowProc(original, hwnd, msg, w, l);
                }
            }
            catch (Exception ex) { Log.Error("Tray", ex); }
            return IntPtr.Zero;
        }

        void Stop()
        {
            if (session == null) exiting = true;
            else if (!stopping) { stopping = true; Send("quit"); }
        }

        void Send(string command)
        {
            if (exiting || (stopping && command != "quit")) return;
            if (session == null)
            {
                var child = Process.Start(new ProcessStartInfo(Installer.CurrentExe, "--workspace")
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardOutput = true
                });
                session = child;
                child.OutputDataReceived += (s, e) => Post(() => Receive(child, e.Data));
                child.BeginOutputReadLine();
            }
            if (command == "open" || command == "menu") AllowSetForegroundWindow(session.Id);
            if (!active || retiring) waiting.Enqueue(command);
            else
            {
                try { session.StandardInput.WriteLine(command); sent++; }
                catch (IOException) { waiting.Enqueue(command); }
            }
        }

        void Receive(Process child, string message)
        {
            if (session != child) return;
            if (message == null)
            {
                child.Dispose();
                session = null;
                if (stopping) { exiting = true; return; }
                if (active)
                {
                    Settings.Current = new Settings();
                    Settings.Load();
                    Register();
                }
                else waiting.Clear();
                active = retiring = false;
                sent = 0;
                Flush();
            }
            else if (message == "ready" && !active)
            {
                Suspend();
                try { child.StandardInput.WriteLine("start " + area); }
                catch (IOException) { Register(); throw; }
                active = true;
                Flush();
            }
            else if (message == "quit") exiting = true;
            else if (message == "visible" || message == "hidden") icon.Visible = message == "visible";
            else if (message.StartsWith("area ")) area = message.Substring(5);
            // A click can cross an idle notification in flight. Only retire a
            // session after it has handled every command sent to it.
            else if (message == "idle " + sent && !retiring)
            {
                child.StandardInput.WriteLine("retire");
                retiring = true;
            }
            else if (message == "busy") { retiring = false; Flush(); }
        }

        void Flush()
        {
            int count = waiting.Count;
            while (count-- > 0) Send(waiting.Dequeue());
        }

        public void Dispose()
        {
            exiting = true;
            Suspend();
            icon.Dispose();
            DestroyWindow(handle);
            session?.Dispose();
            show.Dispose();
            quit.Dispose();
        }

        delegate IntPtr WindowProc(IntPtr h, int message, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)]
        struct Message { public IntPtr Window; public int Id; public IntPtr W, L; public uint Time; public int X, Y, Private; }
        [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr module, IntPtr data);
        [DllImport("user32", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr proc);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CallWindowProc(IntPtr proc, IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32")] static extern UIntPtr SetTimer(IntPtr h, UIntPtr id, uint ms, IntPtr cb);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetMessage(out Message m, IntPtr h, int min, int max);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr DispatchMessage(ref Message m);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    }
}
