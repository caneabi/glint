using System;
using System.IO;

namespace Glint
{
    static partial class Regression
    {
        static void TemporaryFileChecks()
        {
            string root = Path.Combine(Path.GetTempPath(), "TempChecks-" + Guid.NewGuid().ToString("N"));
            string Sample(string name, bool marked, int age)
            {
                string dir = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
                string file = Path.Combine(dir, "Glint-" + Guid.NewGuid().ToString("N") + ".png");
                File.WriteAllText(file, "fixture");
                if (marked) File.WriteAllText(Path.Combine(dir, ".glint-session"), "");
                Directory.SetLastWriteTimeUtc(dir, DateTime.UtcNow.AddDays(-age));
                return file;
            }
            try
            {
                string foreign = Sample("Glint-Backup", false, 2);
                string unmarked = Sample("Glint-" + Guid.NewGuid().ToString("N"), false, 2);
                string abandoned = Sample("Glint-" + Guid.NewGuid().ToString("N"), true, 2);
                string recent = Sample("Glint-" + Guid.NewGuid().ToString("N"), true, 0);
                string active;
                using (var files = new TemporaryFiles(root))
                {
                    active = files.NewPath(".jpg");
                    File.WriteAllText(active, "active");
                    Directory.SetLastWriteTimeUtc(Path.GetDirectoryName(active), DateTime.UtcNow.AddDays(-2));
                    files.CleanStale();
                    Check(File.Exists(foreign) && File.Exists(unmarked), "Preserve unrelated and unmarked temp folders");
                    Check(File.Exists(recent) && !Directory.Exists(Path.GetDirectoryName(abandoned)), "Only remove stale Glint sessions");
                    Check(File.Exists(active) && Directory.Exists(Path.GetDirectoryName(files.NewPath(".png"))),
                        "Protect active temp folders even after a day of inactivity");
                }
                Check(!Directory.Exists(Path.GetDirectoryName(active)), "Release the session folder on exit");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
    }
}
