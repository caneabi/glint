// Lucide icons (lucide-static 0.468.0, https://lucide.dev), ISC license.
// Copyright (c) Lucide Contributors; Portions (c) Cole Bemis (Feather, MIT).
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Glint
{
    static class IconData
    {
        // Inflate once on first use. Parsed paths are cached by Icons.
        public static readonly Dictionary<string, string> Paths = new Dictionary<string, string>();

        static IconData()
        {
            using (var input = typeof(IconData).Assembly.GetManifestResourceStream("Glint.Lucide"))
            using (var paths = new DeflateStream(input, CompressionMode.Decompress))
            using (var reader = new StreamReader(paths))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    int split = line.IndexOf(' ');
                    Paths.Add(line.Substring(0, split), line.Substring(split + 1));
                }
            }
        }
    }
}
