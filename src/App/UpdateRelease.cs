using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Glint
{
    sealed class UpdateRelease
    {
        const string Releases = "https://github.com/caneabi/glint/releases/";
        const string Api = "https://api.github.com/repos/caneabi/glint/releases/";
        public readonly string Label;
        public readonly bool Newer;
        readonly string tag;
        internal readonly string Digest;
        public string Url => Releases + "tag/" + tag;
        bool Nightly => tag == "nightly";

        sealed class Asset
        {
            public string name { get; set; }
            public string digest { get; set; }
        }

        sealed class Metadata
        {
            public string tag_name { get; set; }
            public string name { get; set; }
            public Asset[] assets { get; set; }
        }

        UpdateRelease(Metadata release, bool nightly, Version current, string commit)
        {
            tag = release.tag_name;
            if (nightly)
            {
                Label = release.name;
                if (tag != "nightly" || !Regex.IsMatch(Label ?? "", @"\ANightly [0-9a-f]{7}\z"))
                    throw new InvalidDataException("Invalid nightly release");
                Newer = Label.Substring(8) != commit;
            }
            else
            {
                if (!Regex.IsMatch(tag ?? "", @"\Av?[0-9]+\.[0-9]+\.[0-9]+\z"))
                    throw new InvalidDataException("Invalid stable version");
                Label = tag.TrimStart('v');
                Newer = Version.Parse(Label) > new Version(current.Major, current.Minor, Math.Max(0, current.Build));
            }
            Digest = release.assets?.SingleOrDefault(a => a?.name == "Glint.exe")?.digest;
            if (!Regex.IsMatch(Digest ?? "", @"\Asha256:[a-f0-9]{64}\z"))
                throw new InvalidDataException("Missing Glint.exe digest");
        }

        internal static UpdateRelease Parse(string json, bool nightly, Version current, string commit)
        {
            var data = new JavaScriptSerializer().Deserialize<Metadata>(json);
            return new UpdateRelease(data ?? throw new InvalidDataException(), nightly, current, commit);
        }

        public static UpdateRelease Fetch(bool nightly, Version current, string commit)
        {
            using (var response = Request(Api + (nightly ? "tags/nightly" : "latest"), false))
                return Parse(Encoding.UTF8.GetString(Read(response, 1024 * 1024)), nightly, current, commit);
        }

        static WebResponse Request(string url, bool asset)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Glint";
            req.Timeout = req.ReadWriteTimeout = asset ? 30000 : 15000;
            req.AllowAutoRedirect = asset;
            req.MaximumAutomaticRedirections = 3;
            if (!asset) req.Accept = "application/vnd.github+json";
            return req.GetResponse();
        }

        static byte[] Read(WebResponse response, int limit)
        {
            if (response.ResponseUri.Scheme != Uri.UriSchemeHttps || response.ContentLength > limit)
                throw new InvalidDataException("Invalid GitHub response");
            using (var stream = response.GetResponseStream())
            using (var buffer = new MemoryStream())
            {
                var block = new byte[16384];
                int n;
                while ((n = stream.Read(block, 0, block.Length)) != 0)
                {
                    if (buffer.Length + n > limit) throw new InvalidDataException("Release response too large");
                    buffer.Write(block, 0, n);
                }
                return buffer.ToArray();
            }
        }

        public byte[] Download()
        {
            using (var response = Request(Releases + "download/" + tag + "/Glint.exe", true))
            {
                var bytes = Read(response, 16 * 1024 * 1024);
                using (var stream = new MemoryStream(bytes)) Verify(stream, Digest);
                return bytes;
            }
        }

        internal static string ComputeDigest(Stream stream)
        {
            using (var sha = SHA256.Create())
                return "sha256:" + BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        internal static void Verify(Stream stream, string digest)
        {
            if (ComputeDigest(stream) != digest) throw new InvalidDataException("Glint.exe SHA-256 mismatch");
        }

        public void VerifyFile(string path)
        {
            using (var stream = File.OpenRead(path))
            {
                Verify(stream, Digest);
                var file = FileVersionInfo.GetVersionInfo(path);
                var parts = (file.ProductVersion ?? "").Split('+');
                if (file.ProductName != "Glint" || (Nightly
                    ? parts.Length != 2 || !parts[1].StartsWith(Label.Substring(8), StringComparison.Ordinal)
                    : parts[0] != Label))
                    throw new InvalidDataException("Unexpected Glint version");
                if (!Nightly && !ReleaseSignature.Valid(path))
                    throw new InvalidDataException("Unexpected or invalid Glint release signature");
            }
        }
    }
}
