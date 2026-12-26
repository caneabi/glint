using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Glint
{
    static partial class Regression
    {
        static UpdateRelease LocalRelease(string digest, string tag)
        {
            var data = new { tag_name = tag, assets = new[] { new { name = "Glint.exe", digest } } };
            return UpdateRelease.Parse(new JavaScriptSerializer().Serialize(data), false, new Version(1, 3, 0), "");
        }

        static int VerifyRelease(string[] args)
        {
            if (args.Length != 5 || args[0] != "--verify-release" || !args[2].StartsWith("v", StringComparison.Ordinal)
                || !Regex.IsMatch(args[3], @"\A[0-9a-f]{40}\z"))
            {
                Console.Error.WriteLine("Usage: Glint.Checks.exe --verify-release <file> <vX.Y.Z> <commit> <sha256:hash>");
                return 2;
            }

            try
            {
                var path = Path.GetFullPath(args[1]);
                var release = LocalRelease(args[4], args[2]);
                release.VerifyFile(path);
                if (FileVersionInfo.GetVersionInfo(path).ProductVersion != release.Label + "+" + args[3])
                    throw new InvalidDataException("Glint.exe was not built from the tagged commit");
                Console.WriteLine($"Verified Glint {release.Label} ({args[3]})");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Release verification failed: " + ex.Message);
                return 1;
            }
        }
    }
}
