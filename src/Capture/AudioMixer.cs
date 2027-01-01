using System;

namespace Glint
{
    // Both endpoints use the same presentation clock. Leave space for delayed packets
    // and fill gaps with silence, including when Windows stops sending loopback data.
    sealed class AudioMixer
    {
        internal const int Rate = 48000;
        const int Capacity = Rate * 2;
        readonly int[] ring = new int[Capacity * 2];
        readonly short[] output = new short[1024 * 2];
        readonly Action<short[], int, long> write;
        long written;
        double gain = 1;

        internal AudioMixer(Action<short[], int, long> write) { this.write = write; }

        static long Frames(long ticks) => (long)Math.Round(ticks * (Rate / (double)TimeSpan.TicksPerSecond));

        internal void Add(short[] pcm, int count, long timestamp, int percent, int master = 100)
        {
            long first = Frames(timestamp);
            long begin = Math.Max(first, written);
            long end = Math.Min(first + count, written + Capacity);
            if (begin >= end) return;
            int src = (int)(begin - first) * 2, dst = (int)(begin % Capacity) * 2;
            for (int i = 0; i < (end - begin) * 2; i++)
            {
                ring[dst++] += pcm[src++] * percent * master / 100;
                if (dst == ring.Length) dst = 0;
            }
        }

        internal void Flush(long ticks, bool final)
        {
            long target = Frames(ticks) - (final ? 0 : Rate / 10);
            while (target > written)
            {
                int count = (int)Math.Min(output.Length / 2, target - written);
                if (!final && count < output.Length / 2) break;
                int head = (int)(written % Capacity) * 2;
                for (int i = 0; i < count * 2; i += 2)
                {
                    int left = ring[head], right = ring[head + 1];
                    // Limit peaks on both channels together, then restore gain over 100 ms.
                    int peak = Math.Max(Math.Abs(left), Math.Abs(right));
                    if (gain < 1) gain = Math.Min(1, gain + 10.0 / Rate);
                    if (peak * gain > short.MaxValue * 100) gain = short.MaxValue * 100.0 / peak;
                    output[i] = (short)Math.Round(left * gain / 100);
                    output[i + 1] = (short)Math.Round(right * gain / 100);
                    ring[head] = ring[head + 1] = 0;
                    head += 2;
                    if (head == ring.Length) head = 0;
                }
                write(output, count, written);
                written += count;
            }
            // Samples beyond a pause or stop are outside the recording.
            if (final)
            {
                Array.Clear(ring, 0, ring.Length);
                gain = 1;
            }
        }
    }
}
