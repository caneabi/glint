using System;
using System.Drawing;
using System.IO;
using System.Threading;

namespace Glint
{
    static partial class Regression
    {
        static void OutputChecks()
        {
            string root = Path.Combine(Path.GetTempPath(), "ImageChecks-" + Guid.NewGuid().ToString("N"));
            string logs = Log.Folder;
            var old = Settings.Current;
            Directory.CreateDirectory(root);
            try
            {
                Log.Folder = Path.Combine(root, "logs");
                var s = Settings.Current = new Settings { FileNameSave = "frame", Format = "png", SaveDir = root, SoundCopy = false };
                using (var source = new Bitmap(3840, 2160))
                {
                    source.SetPixel(3839, 2159, Color.Red);
                    var write = ImageOutput.SaveAsync(source);
                    var idle = ImageOutput.WhenIdle;
                    Check(!write.IsCompleted && !idle.IsCompleted, "Large saves keep the app alive");
                    var target = Path.Combine(root, "frame.png");
                    Check(!File.Exists(target) || new FileInfo(target).Length > 0, "Never publish an empty image placeholder");
                    PumpUntil(() => write.IsCompleted && idle.IsCompleted);
                    string path = write.GetAwaiter().GetResult();
                    using (var saved = new Bitmap(path))
                        Check(saved.Size == source.Size && saved.GetPixel(3839, 2159).ToArgb() == Color.Red.ToArgb(),
                            "4K save completes with a readable image and the final pixel");

                    bool transferred = false;
                    int ui = Thread.CurrentThread.ManagedThreadId;
                    var copy = ImageOutput.CopyAsync(source, transfer: data =>
                    {
                        using (var png = new Bitmap((Stream)data.GetData("PNG", false)))
                        {
                            if (png.Size != source.Size) throw new Exception("Incomplete clipboard PNG");
                            if (!data.ContainsImage()) throw new Exception("Missing clipboard bitmap");
                            if (Thread.CurrentThread.ManagedThreadId != ui) throw new Exception("Clipboard transfer off UI thread");
                            transferred = true;
                        }
                    });
                    PumpUntil(() => copy.IsCompleted);
                    copy.GetAwaiter().GetResult();
                    Check(transferred && ImageOutput.WhenIdle.IsCompleted, "4K copy prepares clipboard formats on the UI thread");
                    transferred = false;
                    var both = ImageOutput.AutomaticAsync(source, true, true, data => transferred = data.ContainsImage());
                    var pending = ImageOutput.WhenIdle;
                    PumpUntil(() => both.IsCompleted && pending.IsCompleted);
                    var output = both.GetAwaiter().GetResult();
                    Check(transferred && output.CopyError == null && output.SaveError == null &&
                        File.Exists(output.Path), "4K capture saves and copies the original in one operation");
                    var busy = ImageOutput.AutomaticAsync(source, true, true, _ => throw new IOException("Busy"));
                    PumpUntil(() => busy.IsCompleted);
                    Check(busy.Result.CopyError is IOException && File.Exists(busy.Result.Path),
                        "A busy clipboard does not prevent automatic saving");
                    s.SaveDir = path;
                    transferred = false;
                    var blocked = ImageOutput.AutomaticAsync(source, true, true, data => transferred = data.ContainsImage());
                    PumpUntil(() => blocked.IsCompleted);
                    Check(blocked.Result.SaveError is IOException && transferred, "A blocked folder still allows automatic copying");
                    s.SaveDir = root;
                    var denied = ImageOutput.CopyAsync(source, transfer: _ => throw new IOException("Clipboard busy"));
                    PumpUntil(() => denied.IsCompleted);
                    try { denied.GetAwaiter().GetResult(); throw new Exception("A failed transfer reported success"); }
                    catch (IOException) { Check(ImageOutput.WhenIdle.IsCompleted, "Copy failure reaches the caller and releases the pending operation"); }

                    using (var small = new Bitmap(100, 60))
                    {
                        var upload = Uploader.Encode(small, out var ext, out var mime);
                        using (var stream = new MemoryStream(upload))
                        using (var image = new Bitmap(stream))
                            Check(image.Size == small.Size && ext == ".png" && mime == "image/png", "Upload encodes PNG in memory");
                        string second = ImageOutput.SaveAsync(small).GetAwaiter().GetResult();
                        Check(second != path && new FileInfo(path).Length > new FileInfo(second).Length, "Save avoids overwriting an existing file");
                        s.OutputScale = 50;
                        var jpeg = Path.Combine(root, "saved.jpg");
                        File.WriteAllText(jpeg, "previous file");
                        ImageOutput.SaveAsync(small, jpeg).GetAwaiter().GetResult();
                        using (var result = new Bitmap(jpeg))
                            Check(result.Width == 50 && result.Height == 30, "Save As replaces a file with the scaled JPEG");
                    }
                    using (var preview = new FloatingPreview(new Bitmap(100, 60)))
                    {
                        s.SaveDir = path;
                        preview.OutputAsync(false).GetAwaiter().GetResult();
                        Check(!preview.IsDisposed, "Failed save leaves the preview open");
                        s.SaveDir = root;
                        preview.OutputAsync(false).GetAwaiter().GetResult();
                        Check(preview.IsDisposed, "Successful retry closes the preview");
                    }
                    Check(Directory.GetFiles(root, "*.tmp").Length == 0, "No temporary files left beside saved images");
                }
            }
            finally
            {
                Toast.Dismiss();
                Settings.Current = old;
                Log.Folder = logs;
                Directory.Delete(root, true);
            }
        }
    }
}
