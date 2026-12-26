using System;
using System.Drawing;
using System.IO;

namespace Glint
{
    static partial class Regression
    {
        static void UploadChecks()
        {
            string logs = Log.Folder;
            Log.Folder = Path.Combine(Path.GetTempPath(), "GlintChecks-" + Guid.NewGuid().ToString("N"));
            try
            {
                CheckImports();
                CheckTestUploads();
                using (var preview = new FloatingPreview(new Bitmap(100, 60)))
                {
                    preview.UploadAsync(null).GetAwaiter().GetResult();
                    Check(!preview.IsDisposed && preview.CurrentImage().Width == 100, "Keep screenshot when no upload target is configured");
                    var failed = preview.UploadAsync(new Destination { Type = "custom", Url = "" });
                    PumpUntil(() => failed.IsCompleted);
                    failed.GetAwaiter().GetResult();
                    Check(!preview.IsDisposed && preview.CurrentImage().Height == 60, "Keep screenshot after a failed upload");
                }
            }
            finally
            {
                Toast.Dismiss();
                Imaging.Temp.Dispose();
                if (Directory.Exists(Log.Folder)) Directory.Delete(Log.Folder, true);
                Log.Folder = logs;
            }
        }

        static void CheckImports()
        {
            const string sample = "{\"RequestURL\":\"https://example.invalid\",\"Headers\":{\"Authorization\":\"Bearer DUMMY-CREDENTIAL\"}";
            try
            {
                ShareXImport.Parse(sample + " \"Name\":\"missing comma\"}");
                throw new Exception("Invalid ShareX JSON accepted");
            }
            catch (InvalidDataException ex)
            {
                Log.Error("ShareX import", ex);
                var log = File.ReadAllText(Log.FilePath);
                Check(!log.Contains("DUMMY-CREDENTIAL") && !log.Contains("example.invalid"),
                    "Malformed ShareX import keeps the file contents out of logs");
            }
            var imported = ShareXImport.Parse(sample + "}").Target;
            Check(CustomProvider.ParseList(imported.Headers)[0].Value == "Bearer DUMMY-CREDENTIAL",
                "Valid ShareX import preserves header values");

        }

        static void CheckTestUploads()
        {
            var original = Settings.Current;
            string path = Settings.FileOverride;
            string temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                Settings.FileOverride = temp;
                Settings.Current = new Settings { FileCounter = 42, FileNameUpload = "capture-{counter}" };
                var name = FileNames.ForTestUpload();
                Check(name.EndsWith(".png") && name != FileNames.ForTestUpload(), "Test uploads use unique PNG names");
                try
                {
                    // A missing endpoint fails locally before any HTTP request.
                    Uploader.TestAsync(new Destination { Type = "zipline" }).GetAwaiter().GetResult();
                    throw new Exception("Test upload accepted a missing endpoint");
                }
                catch (InvalidOperationException ex) when (ex.Message == "Missing Zipline URL")
                {
                    Check(Settings.Current.FileCounter == 42 && !File.Exists(temp),
                        "A failed test upload leaves counters and unsaved settings untouched");
                }
                Check(FileNames.ForUpload(".png", 1, 1) == "capture-42.png" && Settings.Current.FileCounter == 43 &&
                    File.Exists(temp), "The next real upload uses and persists the original counter");
            }
            finally
            {
                Settings.Current = original;
                Settings.FileOverride = path;
                File.Delete(temp);
            }
        }
    }
}
