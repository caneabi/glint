using System.IO;

namespace Glint
{
    static class StreamExtensions
    {
        internal static byte[] ReadLimited(this Stream input, int limit)
        {
            using (var output = new MemoryStream())
            {
                var block = new byte[8192];
                int n;
                while ((n = input.Read(block, 0, block.Length)) > 0)
                {
                    if (output.Length + n > limit) throw new InvalidDataException("Response too large");
                    output.Write(block, 0, n);
                }
                return output.ToArray();
            }
        }
    }
}
