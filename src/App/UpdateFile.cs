using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Glint
{
    // Both installed and portable builds update the image that actually launched.
    // Stage alongside it so the replacement and backup stay on the same volume.
    sealed class UpdateFile
    {
        readonly string target;
        readonly UpdateRelease release;
        public string Backup { get; private set; }
        string originalDigest;
        bool applied;
        string TemporaryPath() => Path.Combine(Path.GetDirectoryName(target), Path.GetRandomFileName() + ".tmp");

        public UpdateFile(string target, UpdateRelease release)
        {
            this.target = Path.GetFullPath(target);
            this.release = release;
        }

        public bool Apply(byte[] bytes, Func<bool> confirm)
        {
            if (applied) throw new InvalidOperationException();
            var attributes = File.GetAttributes(target);
            if ((attributes & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
                throw new UnauthorizedAccessException("Cannot replace a read-only or linked executable");
            string staged = TemporaryPath();
            var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output) output.Write(bytes, 0, bytes.Length);
                release.VerifyFile(staged);
                if (!confirm()) return false;
                Backup = target + ".previous";
                if (File.Exists(Backup) && FileVersionInfo.GetVersionInfo(Backup).ProductName != "Glint")
                    Backup = target + "." + Guid.NewGuid().ToString("N") + ".previous";
                using (var file = File.OpenRead(target)) originalDigest = UpdateRelease.ComputeDigest(file);
                // The confirmation dialog can stay open indefinitely.
                using (var file = File.OpenRead(staged)) UpdateRelease.Verify(file, release.Digest);
                File.Replace(staged, target, Backup);
                applied = true;
                return true;
            }
            finally { if (!applied) File.Delete(staged); }
        }

        void Start(string digest)
        {
            using (var file = File.OpenRead(target))
            {
                UpdateRelease.Verify(file, digest);
                Process.Start(new ProcessStartInfo(target, "--settings") { UseShellExecute = false }).Dispose();
            }
        }

        void Restore()
        {
            // Windows still has the backup mapped as the running process.
            string copy = TemporaryPath();
            File.Copy(Backup, copy);
            try
            {
                using (var file = File.OpenRead(copy)) UpdateRelease.Verify(file, originalDigest);
                if (File.Exists(target)) File.Replace(copy, target, null);
                else File.Move(copy, target);
            }
            finally { File.Delete(copy); }
        }

        public void Restart(Action<Exception> report)
        {
            if (!applied) throw new InvalidOperationException();
            try { Start(release.Digest); }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException)
            {
                try
                {
                    Restore();
                    Start(originalDigest);
                }
                catch (Exception recovery) { ex = new AggregateException(ex, recovery); }
                report(ex);
            }
        }
    }
}
