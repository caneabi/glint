using System;
using System.IO;
using System.Text;

namespace Glint
{
    // The Windows MP4 sink calls every AAC track "SoundHandler" and enables all
    // of them. Only touch those fixed-width fields in our own finalized files.
    static class Mp4Tracks
    {
        internal static void Label(string path, string[] names)
        {
            using (var file = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                var header = new byte[8];
                long Find(string kind, long end)
                {
                    while (file.Position <= end - 8)
                    {
                        long position = file.Position;
                        if (file.Read(header, 0, 8) != 8) break;
                        string type = Encoding.ASCII.GetString(header, 4, 4);
                        long size = ReadSize(header, 4);
                        if (size == 1) // Extended-size mdat on long recordings.
                        {
                            if (file.Read(header, 0, 8) != 8) break;
                            size = ReadSize(header, 8);
                        }
                        if (size < file.Position - position || size > end - position) break;
                        if (type == kind) return position + size;
                        file.Position = position + size;
                    }
                    return -1;
                }

                long movie = Find("moov", file.Length);
                int index = names.Length;
                while (index > 0)
                {
                    long track = Find("trak", movie);
                    long tkhd = Find("tkhd", track);
                    if (tkhd < file.Position + 4) return;
                    long flags = file.Position + 3;
                    file.Position = tkhd;
                    long media = Find("mdia", track);
                    long handler = Find("hdlr", media);
                    if (handler < file.Position + 24) return;
                    file.Position += 8;
                    if (file.Read(header, 0, 4) != 4) return;
                    if (Encoding.ASCII.GetString(header, 0, 4) == "soun")
                    {
                        index--;
                        var label = Encoding.UTF8.GetBytes(names[index] ?? "");
                        long nameAt = file.Position + 12;
                        if (handler - nameAt == 13 && label.Length <= 12)
                        {
                            file.Position = nameAt;
                            Array.Resize(ref label, 13);
                            file.Write(label, 0, label.Length);
                        }
                        // Mark the mix as the only default for players honoring tkhd.
                        file.Position = flags;
                        int bits = file.ReadByte();
                        file.Position = flags;
                        file.WriteByte((byte)((bits & ~1) | (index == 0 ? 1 : 0)));
                    }
                    file.Position = track;
                }
            }
        }

        static long ReadSize(byte[] bytes, int count)
        {
            long size = 0;
            for (int i = 0; i < count; i++) size = (size << 8) | bytes[i];
            return size;
        }
    }
}
