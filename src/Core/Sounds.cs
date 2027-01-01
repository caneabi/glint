using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Threading;

namespace Glint
{
    // Generated at runtime, so the exe ships no audio files.
    static class Sounds
    {
        public enum Kind { Screenshot, Upload, Copy, Pick, RecordStart, RecordPause, RecordStop }
        const int Rate = 44100;
#if SELFTEST
        public static bool Muted;
#endif
        static readonly Dictionary<Kind, SoundPlayer> Players = new Dictionary<Kind, SoundPlayer>();
        static int cueVersion;

        static void Tone(List<short> o, double start, double freq, double length, double volume, int rate = Rate)
        {
            int from = (int)(start * rate), n = (int)(length * rate);
            while (o.Count < from + n) o.Add(0);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)rate, env = Math.Min(1, i / (rate * .002)) * Math.Exp(-t / (length * .35));
                int v = o[from + i] + (int)(Math.Sin(2 * Math.PI * freq * t) * env * volume * short.MaxValue);
                o[from + i] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, v));
            }
        }

        static void Click(List<short> o, double start, double length, double volume, int seed)
        {
            var rnd = new Random(seed);
            int from = (int)(start * Rate), n = (int)(length * Rate);
            while (o.Count < from + n) o.Add(0);
            double last = 0;
            for (int i = 0; i < n; i++)
            {
                double env = Math.Exp(-(i / (double)Rate) / (length * .25));
                last = last * .55 + (rnd.NextDouble() * 2 - 1) * .45;
                o[from + i] = (short)(last * env * volume * short.MaxValue);
            }
        }

        static void Sweep(List<short> o, double start, double from, double to, double length, double volume)
        {
            int at = (int)(start * Rate), n = (int)(length * Rate);
            while (o.Count < at + n) o.Add(0);
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)n, freq = from * Math.Pow(to / from, t * t);
                phase += 2 * Math.PI * freq / Rate;
                double env = Math.Min(1, i / (Rate * .004)) * Math.Pow(1 - t, 1.6);
                int v = o[at + i] + (int)(Math.Sin(phase) * env * volume * short.MaxValue);
                o[at + i] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, v));
            }
        }

        static void RecordingTone(List<short> samples, Kind kind, int rate)
        {
            if (kind == Kind.RecordPause)
            {
                Tone(samples, 0, 659, .05, .12, rate);
                Tone(samples, .075, 659, .05, .12, rate);
            }
            else
            {
                bool up = kind == Kind.RecordStart;
                Tone(samples, 0, up ? 523 : 784, .08, .14, rate);
                Tone(samples, .06, up ? 784 : 523, .115, .14, rate);
            }
            int fade = rate / 100;
            for (int i = 0; i < fade; i++)
            {
                int index = samples.Count - i - 1;
                samples[index] = (short)(samples[index] * i / fade);
            }
        }

        static short[] RecordingSamples(Kind kind)
        {
            var mono = new List<short>();
            RecordingTone(mono, kind, AudioMixer.Rate);
            var stereo = new short[mono.Count * 2];
            for (int i = 0; i < mono.Count; i++) stereo[i * 2] = stereo[i * 2 + 1] = mono[i];
            return stereo;
        }

        public static byte[] Wav(Kind kind)
        {
            var s = new List<short>();
            switch (kind)
            {
                case Kind.Screenshot:
                    Click(s, 0, .03, .5, 3);
                    Click(s, .055, .05, .35, 7);
                    break;
                case Kind.Pick:
                    Sweep(s, 0, 260, 1150, .13, .22);
                    Tone(s, .1, 1760, .06, .07);
                    break;
                case Kind.Copy:
                    Tone(s, 0, 1046, .07, .16);
                    Tone(s, .055, 1568, .1, .16);
                    break;
                case Kind.RecordStart:
                case Kind.RecordStop:
                case Kind.RecordPause:
                    RecordingTone(s, kind, Rate);
                    break;
                case Kind.Upload:
                    Tone(s, 0, 659, .1, .15);
                    Tone(s, .08, 880, .1, .15);
                    Tone(s, .16, 1319, .2, .15);
                    break;
            }
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                int bytes = s.Count * 2;
                w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes); w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
                foreach (var v in s) w.Write(v);
                w.Flush();
                return ms.ToArray();
            }
        }

        static bool Enabled(Kind kind)
        {
            var c = Settings.Current;
            switch (kind)
            {
                case Kind.Screenshot: return c.SoundScreenshot;
                case Kind.Upload: return c.SoundUpload;
                case Kind.RecordStart: return c.SoundRecordStart;
                case Kind.RecordPause: return c.SoundRecordPause;
                case Kind.RecordStop: return c.SoundRecordStop;
                default: return c.SoundCopy;
            }
        }

        public static void Play(Kind kind) => PlaySound(kind, Enabled(kind));
        public static void Preview(Kind kind) => PlaySound(kind, true);

        static void PlaySound(Kind kind, bool enabled)
        {
#if SELFTEST
            if (Muted) return;
#endif
            if (kind >= Kind.RecordStart)
            {
                int version = Interlocked.Increment(ref cueVersion);
                if (!enabled) return;
                string device = Settings.Current.RecordingSoundDevice;
                bool Current() => version == Volatile.Read(ref cueVersion);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        if (Current()) AudioSource.PlayCue(device, RecordingSamples(kind), Current);
                    }
                    catch (Exception ex) { Log.Error("Recording sound", ex); }
                });
                return;
            }
            if (!enabled) return;
            try
            {
                SoundPlayer p;
                lock (Players)
                {
                    if (!Players.TryGetValue(kind, out p))
                    {
                        p = new SoundPlayer(new MemoryStream(Wav(kind)));
                        p.Load();
                        Players[kind] = p;
                    }
                }
                p.Play();
            }
            catch (InvalidOperationException ex) { Log.Error("Sound", ex); }
            catch (TimeoutException ex) { Log.Error("Sound", ex); }
        }
    }
}
