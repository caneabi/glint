using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Glint
{
    static class Updater
    {
        static bool busy;
        public static bool RestartPending { get; private set; }
        const string Releases = "https://github.com/caneabi/glint/releases/";
        const string Api = "https://api.github.com/repos/caneabi/glint/releases/";
        public static string FeedFor(string channel) { return Api + (channel == "nightly" ? "tags/nightly" : "latest"); }

        public static Version Current { get { return Assembly.GetEntryAssembly().GetName().Version; } }

        public static string CurrentCommit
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

        public class Info { public string Label, Url, Digest, Tag; public bool Newer; }

        static string SafeLink(string json)
        {
            Uri u;
            if (!Uri.TryCreate(HttpSend.JsonPath(json, "html_url") ?? "", UriKind.Absolute, out u) || !u.AbsoluteUri.StartsWith(Releases, StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid release link");
            return u.AbsoluteUri;
        }

        public static Info ParseStable(string json, Version current)
        {
            string tag = (HttpSend.JsonPath(json, "tag_name") ?? "").TrimStart('v');
            Version v;
            if (!Version.TryParse(tag, out v)) throw new InvalidOperationException("Invalid release tag");
            return new Info { Label = tag, Url = SafeLink(json), Newer = Normalize(v) > Normalize(current) };
        }

        // Title is "Nightly <commit>", any other commit counts as an update.
        public static Info ParseNightly(string json, string currentCommit)
        {
            string name = (HttpSend.JsonPath(json, "name") ?? "").Trim();
            string commit = name.StartsWith("Nightly ") ? name.Substring(8).Trim() : "";
            if (!Regex.IsMatch(commit, "^[a-f0-9]{7}$")) throw new InvalidOperationException("Invalid nightly title");
            return new Info { Label = name, Url = SafeLink(json), Newer = commit != currentCommit };
        }

        static Version Normalize(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }

        internal static Info Fetch(string channel)
        {
            var req = (HttpWebRequest)WebRequest.Create(FeedFor(channel));
            req.UserAgent = "Glint"; req.Accept = "application/vnd.github+json"; req.Timeout = 15000; req.AllowAutoRedirect = false;
            try
            {
                using (var res = req.GetResponse())
                using (var s = res.GetResponseStream())
                using (var ms = new MemoryStream())
                {
                    var buf = new byte[8192]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        ms.Write(buf, 0, n);
                        if (ms.Length > 1024 * 1024) throw new InvalidOperationException("Release response too large");
                    }
                    string json = Encoding.UTF8.GetString(ms.ToArray());
                    var info = channel == "nightly" ? ParseNightly(json, CurrentCommit) : ParseStable(json, Current);
                    info.Tag = HttpSend.JsonPath(json, "tag_name");
                    if (channel == "nightly" ? info.Tag != "nightly" : !Regex.IsMatch(info.Tag, @"^v?\d+\.\d+\.\d+$"))
                        throw new InvalidDataException();
                    for (int i = 0; i < 32; i++)
                    {
                        string asset = "assets[" + i + "].";
                        string name = HttpSend.JsonPath(json, asset + "name");
                        if (name == null) break;
                        if (name != "Glint.exe") continue;
                        info.Digest = HttpSend.JsonPath(json, asset + "digest");
                        break;
                    }
                    return info;
                }
            }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.NotFound) return null; // nothing released yet
                throw;
            }
        }

        internal static byte[] Download(Info info)
        {
            if (!Regex.IsMatch(info.Digest ?? "", "^sha256:[a-f0-9]{64}$")) throw new InvalidDataException();
            var req = (HttpWebRequest)WebRequest.Create(Releases + "download/" + info.Tag + "/Glint.exe");
            req.UserAgent = "Glint";
            req.Timeout = req.ReadWriteTimeout = 30000;
            req.MaximumAutomaticRedirections = 3;
            using (var response = req.GetResponse())
            using (var input = response.GetResponseStream())
            using (var output = new MemoryStream())
            {
                if (response.ResponseUri.Scheme != Uri.UriSchemeHttps) throw new InvalidDataException();
                var buffer = new byte[32768];
                int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (output.Length + n > 16 * 1024 * 1024) throw new InvalidDataException();
                    output.Write(buffer, 0, n);
                }
                var bytes = output.ToArray();
                Verify(bytes, info.Digest);
                return bytes;
            }
        }

        internal static void Verify(byte[] bytes, string digest)
        {
            using (var sha = SHA256.Create())
                if ("sha256:" + BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant() != digest)
                    throw new InvalidDataException("Glint.exe SHA-256 mismatch");
        }

        internal static void Replace(string target, byte[] bytes, Info info)
        {
            string staged = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var file = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    file.Write(bytes, 0, bytes.Length);
                Verify(File.ReadAllBytes(staged), info.Digest);
                var version = FileVersionInfo.GetVersionInfo(staged).ProductVersion ?? "";
                var parts = version.Split('+');
                if (info.Tag == "nightly" ? parts.Length != 2 || !parts[1].StartsWith(info.Label.Substring(8), StringComparison.Ordinal)
                    : parts[0] != info.Label) throw new InvalidDataException("Unexpected Glint version");
                File.Replace(staged, target, target + ".previous");
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
        }

        static async void Install(Info info, string channel)
        {
            if (busy || Settings.Current.UpdateChannel != channel) return;
            busy = true;
            try
            {
                if (!Installer.RunningInstalled) { Process.Start(info.Url); return; }
                Toast.Show(L.T("Downloading update…"), 30000);
                var bytes = await Task.Run(() => Download(info));
                Toast.Dismiss();
                if (Settings.Current.UpdateChannel != channel) return;
                var owner = Form.ActiveForm;
                if (owner == null) Ui.Refresh();
                using (var dialog = new UpdateDialog(info.Label))
                {
                    if (owner == null) dialog.StartPosition = FormStartPosition.CenterScreen;
                    if (dialog.ShowDialog(owner) != DialogResult.OK) return;
                }
                if (Settings.Current.UpdateChannel != channel) return;
                Application.OpenForms.OfType<SettingsForm>().FirstOrDefault()?.Close();
                Settings.Current.Save();
                Replace(Installer.InstalledExe, bytes, info);
                RestartPending = true;
                Tray.Instance.Quit();
            }
            catch (Exception ex) { Toast.Error(L.T("Update failed"), "Update", ex); }
            finally { busy = false; }
        }

        public static void Restart()
        {
            Restart(Installer.InstalledExe, ex =>
            {
                Log.Error("Update restart", ex);
                MessageBox.Show(L.T("Update failed"), "Glint", MessageBoxButtons.OK, MessageBoxIcon.Error);
            });
        }

        internal static void Restart(string target, Action<Exception> report)
        {
            var start = new ProcessStartInfo(target, "--settings") { UseShellExecute = false };
            try { Process.Start(start).Dispose(); }
            catch (System.ComponentModel.Win32Exception ex)
            {
                File.Replace(target + ".previous", target, null);
                report(ex);
                Process.Start(start).Dispose();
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
                var info = await Task.Run(() => Fetch(channel));
                if (channel != Settings.Current.UpdateChannel || (!manual && !Settings.Current.AutoUpdate)) return;
                if (info == null) throw new InvalidOperationException("No release available");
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
