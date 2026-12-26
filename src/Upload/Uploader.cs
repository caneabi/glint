using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Glint
{
    static class Uploader
    {
        static Uploader()
        {
            ServicePointManager.Expect100Continue = false;
            try { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288; }
            catch (NotSupportedException) { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }
        }

        public static Destination Active
        {
            get
            {
                var s = Settings.Current;
                return s.Destinations.FirstOrDefault(d => d.Id == s.ActiveDestination) ?? s.Destinations.FirstOrDefault();
            }
        }

        public static Task<bool> RunActive(Bitmap b) => Run(b, Active);

        // Uploads a copy and puts the link on the clipboard. False: uploaded, but the clipboard was locked.
        public static async Task<bool> Upload(Bitmap b, Destination d, System.Threading.CancellationToken cancel = default(System.Threading.CancellationToken))
        {
            var copy = Imaging.Crop(b, new Rectangle(0, 0, b.Width, b.Height));
            try
            {
                string url = await Task.Run(() =>
                {
                    string ext, mime;
                    var data = Encode(copy, out ext, out mime);
                    HttpSend.Cancel = cancel;
                    try { return Send(d, data, ext, mime, copy.Width, copy.Height); }
                    finally { HttpSend.Cancel = default(System.Threading.CancellationToken); }
                });
                Log.Info("Upload to " + d.Name + ": " + url);
                Sounds.Play(Sounds.Kind.Upload);
                try { Clipboard.SetText(Settings.Current.LinkFormat == "markdown" ? "![](" + url + ")" : url); return true; }
                catch (System.Runtime.InteropServices.ExternalException ex) { Log.Error("Clipboard", ex); return false; }
            }
            finally { copy.Dispose(); }
        }

        // Callers can close the source image once the server has accepted it.
        public static async Task<bool> Run(Bitmap b, Destination d)
        {
            if (d == null) { Toast.Error(L.T("No upload target set up"), "No upload destination", null); return false; }
            using (var cancel = new System.Threading.CancellationTokenSource())
            try
            {
                Toast.Action(L.T("Uploading… click to cancel"), 120000, cancel.Cancel);
                if (await Upload(b, d, cancel.Token)) Toast.Show(L.T("Link copied"), 2000);
                else Toast.Error(L.T("Uploaded, the link is in the log"), "Clipboard", null);
                return true;
            }
            catch (OperationCanceledException) { Toast.Show(L.T("Upload canceled"), 2000); }
            catch (Exception ex) { Toast.Error(L.T("Upload failed"), "Upload to " + d.Name + " (" + d.TypeName + ")", ex); }
            return false;
        }

        public static byte[] Encode(Bitmap b, out string ext, out string mime)
        {
            var f = Settings.Current.Format;
            if (f == "auto") f = Imaging.LooksPhotographic(b) ? "jpg" : "png";
            ext = f == "jpg" ? ".jpg" : f == "webp" ? ".webp" : ".png";
            mime = f == "jpg" ? "image/jpeg" : f == "webp" ? "image/webp" : "image/png";
            string temp = Imaging.TempFile(ext);
            try { Imaging.SaveFile(b, temp); return File.ReadAllBytes(temp); }
            finally { try { File.Delete(temp); } catch (IOException) { } }
        }

        internal static Task<(string Link, string Deletion)> TestAsync(Destination probe)
        {
            return Task.Run(() =>
            {
                using (var ms = new MemoryStream())
                using (var b = new Bitmap(1, 1))
                {
                    b.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    return SendWithDetails(probe, ms.ToArray(), FileNames.ForTestUpload(), "image/png");
                }
            });
        }

#if SELFTEST
        public static string FileName(string ext) { return FileNames.ForUpload(ext, 0, 0); }
#endif

        public static string Send(Destination d, byte[] data, string ext, string mime, int width = 0, int height = 0)
        {
            return SendWithDetails(d, data, FileNames.ForUpload(ext, width, height), mime).Link;
        }

        static (string Link, string Deletion) SendWithDetails(Destination d, byte[] data, string name, string mime)
        {
            IUploadProvider p = d.Type switch
            {
                "zipline" => new ZiplineProvider(),
                "r2" or "s3" => new S3Provider(),
                "custom" => new CustomProvider(),
                "discord" => new DiscordProvider(),
                _ => throw new InvalidOperationException("Unknown destination type: " + d.Type)
            };
            string url = p.Upload(d, data, name, mime);
            Uri parsed;
            if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out parsed) || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException("Server returned an invalid link: " + (url != null && url.Length > 200 ? url.Substring(0, 200) : url));
            return (url.Trim(), (p as CustomProvider)?.Deletion);
        }

        public static void ShowMenu(Action<Destination> pick)
        {
            var menu = new ContextMenuStrip();
            MenuKit.Style(menu, true);
            var active = Active;
            foreach (var d in Settings.Current.Destinations)
            {
                var dest = d;
                var item = MenuKit.Item(d.Name, () => pick(dest));
                item.Checked = d == active;
                menu.Items.Add(item);
            }
            if (menu.Items.Count == 0) menu.Items.Add(new ToolStripMenuItem(L.T("No target set up")) { Enabled = false });
            menu.Closed += delegate { menu.BeginInvoke(new Action(menu.Dispose)); };
            menu.Show(Cursor.Position);
        }
    }
}
