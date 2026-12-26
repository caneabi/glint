using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Glint
{
    static partial class Program
    {
        [DllImport("kernel32")] static extern bool SetDefaultDllDirectories(uint flags);
        static partial void LoadWorkspace();

        internal static void Initialize()
        {
            SetDefaultDllDirectories(0x800); // LOAD_LIBRARY_SEARCH_SYSTEM32
            LoadWorkspace();
        }

        [STAThread]
        static void Main(string[] args)
        {
            Initialize();
            Run(args);
        }

        // Do not resolve workspace types before the module has been registered.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Run(string[] args)
        {
            Native.SetProcessDpiAwarenessContext(new IntPtr(-3));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Toast.Error(L.T("Unexpected error"), "Unhandled exception", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Error("Fatal error", e.ExceptionObject as Exception);
            Settings.Load();
            L.Init(Settings.Current.Language);
#if SELFTEST
            if (args.Length == 2 && args[0] == "--selftest") { SelfTest.Run(args[1]); return; }
            if (args.Length == 3 && args[0] == "--shot") { SelfTest.Shot(args[1], args[2]); return; }
            if (args.Length == 2 && args[0] == "--rec-test") { SelfTest.RecTest(args[1]); return; }
            if (args.Length == 2 && args[0] == "--brand") { SelfTest.Brand(args[1]); return; }
            if (args.Length == 2 && args[0] == "--upload-test") { SelfTest.UploadTest(args[1]); return; }
            if (args.Length == 2 && args[0] == "--menu-shot") { SelfTest.MenuShot(args[1]); return; }
            if (args.Length == 2 && args[0] == "--readme") { SelfTest.Readme(args[1]); return; }
#endif
            if (args.Length == 1 && args[0] == "--uninstall") { Installer.Uninstall(); return; }
            bool created, relaunch = false, afterSetup = false;
            using (new Mutex(true, Installer.MutexName, out created))
            {
                if (!created)
                {
                    // Tray icon may be hidden, so bring up settings instead.
                    EventWaitHandle other;
                    if (EventWaitHandle.TryOpenExisting(Tray.ShowEventName, out other)) using (other) other.Set();
                    return;
                }
                Imaging.Temp.CleanStale();
                if (!Settings.Current.SetupDone)
                {
                    using (var w = new SetupWizard()) { w.ShowDialog(); relaunch = w.Relaunch; }
                    afterSetup = true;
                }
                bool open = afterSetup || Array.IndexOf(args, "--settings") >= 0;
                if (!relaunch)
                    using (Imaging.Temp)
                    using (var tray = new Tray(Array.FindAll(args, a => !a.StartsWith("--")), open))
                        Application.Run(tray);
            }
            if (Updater.Pending != null)
            {
                Updater.Pending.Restart(ex =>
                {
                    Log.Error("Update restart", ex);
                    MessageBox.Show(L.T("Update failed"), "Glint", MessageBoxButtons.OK, MessageBoxIcon.Error);
                });
            }
            else if (relaunch || Tray.RelaunchRequested) System.Diagnostics.Process.Start(Installer.InstalledExe, "--settings");
        }
    }
}
