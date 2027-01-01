using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Glint
{
    static class Updater
    {
        static bool busy;
        internal static bool Busy => busy;
        public static UpdateFile Pending { get; private set; }

        static Version Current { get { return Assembly.GetEntryAssembly().GetName().Version; } }

        static string CurrentCommit
        {
            get
            {
                var a = Assembly.GetEntryAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>();
                int i = a == null ? -1 : a.InformationalVersion.IndexOf('+');
                if (i < 0) return "";
                string sha = a.InformationalVersion.Substring(i + 1);
                return sha.Length > 7 ? sha.Substring(0, 7) : sha;
            }
        }

        public static string CurrentText
        {
            get
            {
                var v = Current;
                string text = v.Major + "." + v.Minor + "." + v.Build;
                return Settings.Current.UpdateChannel == "nightly" && CurrentCommit != "" ? text + " · " + CurrentCommit : text;
            }
        }

        static async void Install(UpdateRelease info, string channel)
        {
            if (busy || Settings.Current.UpdateChannel != channel) return;
            busy = true;
            try
            {
                Toast.Show(L.T("Downloading update…"), 30000);
                var bytes = await Task.Run(info.Download);
                Toast.Dismiss();
                if (Settings.Current.UpdateChannel != channel) return;
                if (!Prepare(info, bytes, () => Confirm(info.Label) && Settings.Current.UpdateChannel == channel)) return;
                Application.OpenForms.OfType<SettingsForm>().FirstOrDefault()?.Close();
                Tray.Instance.Quit();
            }
            catch (Exception ex) { Toast.Error(L.T("Update failed"), "Update", ex); }
            finally { busy = false; }
        }

        static bool Prepare(UpdateRelease info, byte[] bytes, Func<bool> confirm)
        {
            try
            {
                var update = new UpdateFile(Installer.CurrentExe, info);
                if (!update.Apply(bytes, confirm)) return false;
                Pending = update;
                return true;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is IOException)
            {
                Log.Error("Update file", ex);
                Toast.Action(L.T("Cannot replace Glint here. Click to download manually."), 12000,
                    () => Process.Start(info.Url));
                return false;
            }
        }

        static bool Confirm(string label)
        {
            var owner = Form.ActiveForm;
            if (owner == null) Ui.Refresh();
            using (var dialog = new UpdateDialog(label))
            {
                if (owner == null) dialog.StartPosition = FormStartPosition.CenterScreen;
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }

        public static async void Check(bool manual)
        {
            if (busy) return;
            busy = true;
            string channel = Settings.Current.UpdateChannel;
            try
            {
                if (manual) Toast.Show(L.T("Checking for updates…"), 3000);
                var info = await Task.Run(() => UpdateRelease.Fetch(channel == "nightly", Current, CurrentCommit));
                if (channel != Settings.Current.UpdateChannel || (!manual && !Settings.Current.AutoUpdate)) return;
                if (info.Newer)
                {
                    Toast.Action(string.Format(L.T("Update {0} available, click to download"), info.Label), 10000, () => Install(info, channel));
                }
                else if (manual) Toast.Show(L.T("You're up to date"), 2000);
            }
            catch (Exception ex)
            {
                if (manual) Toast.Error(L.T("Update check failed"), "Update check", ex);
                else Log.Error("Update check", ex);
            }
            finally { busy = false; }
        }
    }
}
