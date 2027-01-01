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
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Error("Fatal error", e.ExceptionObject as Exception);
            Native.SetProcessDpiAwarenessContext(new IntPtr(-3));
            if (args.Length == 1 && args[0] == "--workspace")
            {
                Workspace();
                return;
            }
            Settings.Load();
#if SELFTEST
            InitializeUi();
            if (args.Length == 2 && args[0] == "--selftest") { SelfTest.Run(args[1]); return; }
            if (args.Length == 3 && args[0] == "--shot") { SelfTest.Shot(args[1], args[2]); return; }
            if (args.Length == 2 && args[0] == "--rec-test") { SelfTest.RecTest(args[1]); return; }
            if (args.Length == 2 && args[0] == "--brand") { SelfTest.Brand(args[1]); return; }
            if (args.Length == 2 && args[0] == "--upload-test") { SelfTest.UploadTest(args[1]); return; }
            if (args.Length == 2 && args[0] == "--menu-shot") { SelfTest.MenuShot(args[1]); return; }
            if (args.Length == 2 && args[0] == "--readme") { SelfTest.Readme(args[1]); return; }
#endif
            if (args.Length == 1 && args[0] == "--uninstall") { InitializeUi(); Installer.Uninstall(); return; }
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
                    InitializeUi();
                    using (var w = new SetupWizard()) { w.ShowDialog(); relaunch = w.Relaunch; }
                    afterSetup = true;
                }
                bool open = afterSetup || Array.IndexOf(args, "--settings") >= 0;
                if (!relaunch)
                    using (var host = new TrayHost())
                        host.Run(Array.FindAll(args, a => !a.StartsWith("--")), open);
            }
            if (relaunch) System.Diagnostics.Process.Start(Installer.InstalledExe, "--settings");
        }

        static void InitializeUi()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Toast.Error(L.T("Unexpected error"), "Unhandled exception", e.Exception);
        }

        [DllImport("kernel32")] static extern IntPtr GetStdHandle(int id);
        [DllImport("kernel32")] static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out int pid);

        static void Workspace()
        {
            if (!Console.IsInputRedirected || !Console.IsOutputRedirected ||
                !GetNamedPipeServerProcessId(GetStdHandle(-10), out int pid) ||
                !GetNamedPipeServerProcessId(GetStdHandle(-11), out int output) || pid != output) return;
            System.Diagnostics.Process parent;
            try { parent = System.Diagnostics.Process.GetProcessById(pid); }
            catch (ArgumentException) { return; }
            using var host = parent;
            try
            {
                if (!string.Equals(host.MainModule?.FileName, Installer.CurrentExe, StringComparison.OrdinalIgnoreCase)) return;
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { return; }
            InitializeUi();
            Settings.Load();
            Console.WriteLine("ready");
            string start = Console.ReadLine();
            if (start == null || !start.StartsWith("start ")) return;
            using (Imaging.Temp)
            using (var tray = new Tray(start.Substring(6)))
                Application.Run(tray);
            if (Updater.Pending != null || Tray.RelaunchRequested)
            {
                // A new instance must not inherit the old tray's shortcuts or singleton lock.
                Console.WriteLine("quit");
                host.WaitForExit();
            }
            if (Updater.Pending != null)
            {
                Updater.Pending.Restart(ex =>
                {
                    Log.Error("Update restart", ex);
                    MessageBox.Show(L.T("Update failed"), "Glint", MessageBoxButtons.OK, MessageBoxIcon.Error);
                });
            }
            else if (Tray.RelaunchRequested) System.Diagnostics.Process.Start(Installer.InstalledExe, "--settings");
        }
    }
}
