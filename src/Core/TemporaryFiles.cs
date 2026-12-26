using System;
using System.IO;
using System.Text.RegularExpressions;

namespace Glint
{
    sealed class TemporaryFiles : IDisposable
    {
        const string Prefix = "Glint-", Marker = ".glint-session";
        readonly string root;
        readonly object gate = new object();
        FileStream lease;
        string folder;

        internal TemporaryFiles(string root) { this.root = root; }

        internal string NewPath(string extension)
        {
            lock (gate)
            {
                if (lease == null)
                {
                    folder = Path.Combine(root, Prefix + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(folder);
                    lease = File.Open(Path.Combine(folder, Marker), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                }
                return Path.Combine(folder, Prefix + Guid.NewGuid().ToString("N") + extension);
            }
        }

        internal void CleanStale()
        {
            try
            {
                foreach (string path in Directory.EnumerateDirectories(root, Prefix + "*"))
                {
                    string name = Path.GetFileName(path);
                    if (name.StartsWith(Prefix, StringComparison.Ordinal) &&
                        Guid.TryParseExact(name.Substring(Prefix.Length), "N", out _))
                        Remove(path, true);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static void Remove(string path, bool staleOnly)
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                    (staleOnly && Directory.GetLastWriteTimeUtc(path) >= DateTime.UtcNow.AddDays(-1))) return;
                string marker = Path.Combine(path, Marker);
                if (!File.Exists(marker) || (File.GetAttributes(marker) & FileAttributes.ReparsePoint) != 0) return;
                // A running instance holds this file exclusively, even after a day of inactivity.
                using (File.Open(marker, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    foreach (var file in Directory.EnumerateFiles(path, Prefix + "*"))
                    {
                        if (Regex.IsMatch(Path.GetFileName(file), @"\AGlint-[0-9a-f]{32}\.(png|jpg|webp)\z") &&
                            (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0) File.Delete(file);
                    }
                }
                File.Delete(marker);
                Directory.Delete(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (lease == null) return;
                lease.Dispose();
                lease = null;
                Remove(folder, false);
            }
        }
    }
}
