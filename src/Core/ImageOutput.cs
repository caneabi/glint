using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Glint
{
    // Created and completed on the UI thread. Only encoding and file I/O run on a worker.
    sealed class ImageOutput : IDisposable
    {
        static int pending;
        static TaskCompletionSource<bool> idle;
        public static Task WhenIdle => idle?.Task ?? Task.CompletedTask;

        readonly Bitmap image, snapshot;
        readonly bool background;

        ImageOutput(Bitmap source, bool shared)
        {
            background = (long)source.Width * source.Height > 8000000;
            // A preview or pinned window can close or repaint while the worker is reading.
            if (background && shared) snapshot = Imaging.Crop(source, new Rectangle(Point.Empty, source.Size));
            image = snapshot ?? source;
            if (pending++ == 0) idle = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public void Dispose()
        {
            snapshot?.Dispose();
            if (--pending == 0)
            {
                var finished = idle;
                idle = null;
                finished.SetResult(true);
            }
        }

        internal static async Task<(string Path, Exception SaveError, Exception CopyError)> AutomaticAsync(
            Bitmap source, bool save, bool copy, Action<DataObject> transfer = null)
        {
            // Keep the worker alive between operations. GDI+ cannot encode the same bitmap twice concurrently.
            using var batch = new ImageOutput(source, false);
            string path = null;
            Exception saveError = null, copyError = null;
            if (copy)
            {
                try { await CopyAsync(source, transfer: transfer); }
                catch (Exception ex) { copyError = ex; }
            }
            if (save)
            {
                try { path = await SaveAsync(source); }
                catch (Exception ex) { saveError = ex; }
            }
            return (path, saveError, copyError);
        }

        public static async Task CopyAsync(Bitmap source, bool shared = false, Action<DataObject> transfer = null)
        {
            using (var output = new ImageOutput(source, shared))
            using (var png = new MemoryStream())
            {
                Bitmap scaled = null;
                void Encode()
                {
                    scaled = Imaging.Scaled(output.image);
                    scaled.Save(png, ImageFormat.Png);
                }
                try
                {
                    if (output.background) await Task.Run(Encode);
                    else Encode();
                    png.Position = 0;
                    CopyEncoded(scaled, png, transfer);
                    Sounds.Play(Sounds.Kind.Copy);
                }
                finally { if (scaled != output.image) scaled?.Dispose(); }
            }
        }

        static void CopyEncoded(Bitmap image, MemoryStream png, Action<DataObject> transfer)
        {
            var data = new DataObject();
            data.SetData("PNG", false, png);
            using (var flat = new Bitmap(image.Width, image.Height, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(flat)) { g.Clear(Color.White); g.DrawImageUnscaled(image, 0, 0); }
                data.SetImage(flat);
                if (transfer == null) Clipboard.SetDataObject(data, true);
                else transfer(data);
            }
        }

        public static async Task<string> SaveAsync(Bitmap source, string saveAs = null, bool shared = false)
        {
            string path = saveAs;
            if (path == null)
            {
                string ext = Imaging.Extension(source);
                path = Path.Combine(Settings.Current.SaveDir, FileNames.ForSave(source.Width, source.Height) + ext);
            }
            bool replace = saveAs != null && File.Exists(path);
            using (var output = new ImageOutput(source, shared))
            {
                if (output.background) return await Task.Run(() => output.Write(path, replace));
                return output.Write(path, replace);
            }
        }

        string Write(string path, bool replace)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(folder);
            string temp = Path.Combine(folder, Path.GetRandomFileName() + ".tmp");
            var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (stream) Imaging.Encode(image, stream, Path.GetExtension(path));
                if (replace)
                {
                    File.Replace(temp, path, null);
                    return path;
                }
                return FileNames.Publish(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
