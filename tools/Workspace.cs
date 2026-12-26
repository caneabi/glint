using System.IO;
using System.IO.Compression;

namespace Glint
{
    static partial class Program
    {
        static partial void LoadWorkspace()
        {
            const string name = "Glint.Workspace.netmodule";
            var app = typeof(Program).Assembly;
            using (var stream = app.GetManifestResourceStream(name + ".deflate"))
            using (var file = new BinaryReader(stream))
            {
                int size = file.ReadInt32();
                if (size <= 0 || size > 4 * 1024 * 1024) throw new InvalidDataException(name);
                using (var unpack = new DeflateStream(stream, CompressionMode.Decompress))
                using (var reader = new BinaryReader(unpack))
                {
                    var data = reader.ReadBytes(size);
                    if (data.Length != size || unpack.ReadByte() != -1) throw new InvalidDataException(name);
                    app.LoadModule(name, data);
                }
            }
        }
    }
}
