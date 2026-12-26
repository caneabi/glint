using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Glint
{
    static class Installer
    {
        public static string InstallDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Glint");
        public static string StartMenuDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        public static string DesktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        public static string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Glint";
        const string RunValue = "Glint";
        public const string MutexName = "Local\\Glint.SingleInstance.v1";

        static void StopRunning()
        {
            System.Threading.EventWaitHandle quit;
            if (System.Threading.EventWaitHandle.TryOpenExisting(Tray.QuitEventName, out quit)) using (quit) quit.Set();
            using (var m = new System.Threading.Mutex(false, MutexName))
            {
                try { if (m.WaitOne(6000)) m.ReleaseMutex(); }
                catch (System.Threading.AbandonedMutexException) { m.ReleaseMutex(); }
            }
        }

        public static string CurrentExe { get { return Assembly.GetEntryAssembly().Location; } }
        public static string InstalledExe { get { return Path.Combine(InstallDir, "Glint.exe"); } }
        public static bool RunningInstalled { get { return string.Equals(Path.GetFullPath(CurrentExe), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase); } }

        public static bool Autostart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunValue) != null; }
        }

        public static void SetAutostart(bool on, string exe = null)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(RunValue, "\"" + (exe ?? CurrentExe) + "\"");
                else k.DeleteValue(RunValue, false);
            }
        }

        static void Shortcut(string lnk, string target)
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(type);
            object s = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
            var st = s.GetType();
            st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, s, new object[] { target });
            st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, s, new object[] { Path.GetDirectoryName(target) });
            st.InvokeMember("Description", BindingFlags.SetProperty, null, s, new object[] { L.T("Glint screenshot tool") });
            st.InvokeMember("Save", BindingFlags.InvokeMethod, null, s, null);
        }

        public static void Install(bool startMenu, bool desktop, bool autostart)
        {
            Directory.CreateDirectory(InstallDir);
            if (!RunningInstalled) File.Copy(CurrentExe, InstalledExe, true);
            if (startMenu) { Directory.CreateDirectory(StartMenuDir); Shortcut(Path.Combine(StartMenuDir, "Glint.lnk"), InstalledExe); }
            if (desktop) { Directory.CreateDirectory(DesktopDir); Shortcut(Path.Combine(DesktopDir, "Glint.lnk"), InstalledExe); }
            SetAutostart(autostart, InstalledExe);
            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "Glint");
                k.SetValue("DisplayIcon", InstalledExe);
                k.SetValue("InstallLocation", InstallDir);
                k.SetValue("UninstallString", "\"" + InstalledExe + "\" --uninstall");
                k.SetValue("Publisher", "Glint");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            Log.Info("Installed to " + InstallDir);
        }

        public static void RemoveEntries()
        {
            SetAutostart(false);
            foreach (var d in new[] { StartMenuDir, DesktopDir })
            {
                string lnk = Path.Combine(d, "Glint.lnk");
                if (File.Exists(lnk)) File.Delete(lnk);
            }
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        }

        public static void Uninstall()
        {
            if (MessageBox.Show(L.T("Remove Glint from this computer?"), "Glint", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            bool wipe = MessageBox.Show(L.T("Also delete settings, saved upload credentials and logs?\nYour screenshots are kept."), "Glint", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            StopRunning();
            RemoveEntries();
            if (wipe && Directory.Exists(Settings.Dir)) Directory.Delete(Settings.Dir, true);
            // A running exe can't delete itself.
            string cmd = "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + InstallDir + "\"";
            Process.Start(new ProcessStartInfo("cmd.exe", cmd) { CreateNoWindow = true, UseShellExecute = false });
        }
    }
}
