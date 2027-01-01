using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Glint
{
    static partial class Regression
    {
        static void RecordingChecks()
        {
            var screen = new Rectangle(-1920, -180, 1920, 1080);
            var area = new Rectangle(-1600, 0, 641, 361);
            var size = new Size(358, 46);
            var controls = new Rectangle(RecordingBar.Place(area, screen, size, 12), size);
            Check(screen.Contains(controls) && !area.IntersectsWith(controls),
                "Recording controls stay outside the selection on a secondary monitor");
            Check(screen.Contains(new Rectangle(RecordingBar.Place(screen, screen, size, 12), size)),
                "Full-screen recording keeps the controls reachable");
            var other = new Rectangle(0, 0, 2560, 1440);
            foreach (int dpi in new[] { 96, 120, 144, 192 })
            {
                var scaled = new Size(size.Width * dpi / 96, size.Height * dpi / 96);
                var relocated = new Rectangle(RecordingBar.Place(area, other, scaled, 12), scaled);
                Check(other.Contains(relocated), "Recording controls stay on the remaining display at " + dpi + " dpi");
            }
            Check(ScreenRecording.FrameSize(area) == new Size(642, 362) && ScreenRecording.FrameSize(screen) == screen.Size,
                "Odd recording dimensions get one pixel of padding");
            Check(!RecordingTarget.TryArea(IntPtr.Zero, out _), "A missing active window cannot turn into a desktop recording");
            using (var mask = new Bitmap(100, 90, PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(mask))
            {
                var selection = new Rectangle(11, 12, 73, 65);
                CaptureFrame.DrawArea(g, selection, false);
                bool clear = true, dash = false, gap = false;
                for (int x = selection.Left; x < selection.Right; x++)
                {
                    for (int y = selection.Top; y < selection.Bottom; y++) clear &= mask.GetPixel(x, y).A == 0;
                    int alpha = mask.GetPixel(x, selection.Top - 1).A;
                    dash |= alpha > 120;
                    gap |= alpha < 100;
                }
                Check(clear && dash && gap && mask.GetPixel(0, 0).A == CaptureFrame.Shade,
                    "Area recording shades outside the selection and keeps every recorded pixel clear");
                CaptureFrame.DrawArea(g, new Rectangle(-40, 0, 125, 150), true);
                Check(mask.GetPixel(0, 0).A == 0 && mask.GetPixel(84, 89).A == 0 && mask.GetPixel(99, 89).A == CaptureFrame.Shade,
                    "The paused area mask clips cleanly across monitor boundaries");
            }

            AudioMixChecks();
            var startTone = Sounds.Wav(Sounds.Kind.RecordStart);
            var pauseTone = Sounds.Wav(Sounds.Kind.RecordPause);
            var stopTone = Sounds.Wav(Sounds.Kind.RecordStop);
            bool ShortTone(byte[] wav) => wav.Length > 44 && wav.Length < 22050 &&
                Encoding.ASCII.GetString(wav, 0, 4) == "RIFF" && BitConverter.ToInt32(wav, 40) == wav.Length - 44 &&
                wav.Skip(44).Any(b => b != 0);
            Check(ShortTone(startTone) && ShortTone(pauseTone) && ShortTone(stopTone) &&
                !startTone.SequenceEqual(stopTone) && pauseTone.Length < startTone.Length && pauseTone.Length < stopTone.Length,
                "Recording cues are short, distinct WAV sounds");
            var settings = new Settings();
            Check(new RecordingAudio(settings, false, false).Tracks.Length == 0 &&
                new RecordingAudio(settings, true, false).Tracks.Length == 1 &&
                new RecordingAudio(settings, false, true).Tracks.Length == 1,
                "A silent or single-source recording has no redundant audio track");
            settings.AudioOutputs.Add("out-1", 65);
            settings.AudioOutputs.Add("out-2", 30);
            var audio = new RecordingAudio(settings, true, true);
            settings.AudioOutputs.Clear();
            Check(string.Join(",", audio.Tracks) == "Mix,System 1,System 2,Microphone",
                "Record the playback mix and one independent stereo track per selected source");
            var tracks = new RecordingAudio(settings, true, true).Tracks;
            settings.SoundRecordStart = settings.SoundRecordPause = settings.SoundRecordStop = false;
            Check(string.Join(",", tracks) == "Mix,System 1,Microphone" &&
                tracks.SequenceEqual(new RecordingAudio(settings, true, true).Tracks),
                "Recording sounds never add a separate track or change the selected audio sources");
            if (Environment.GetEnvironmentVariable("GLINT_CHECK_VIDEO") != "1") return;
            // Exercise the real Windows encoder without reading the desktop.
            string folder = Path.Combine(Path.GetTempPath(), "Glint video " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, "clip.mp4");
                string temp = Path.Combine(folder, "test.tmp.mp4");
                File.WriteAllText(path, "original");
                Task.Run(() =>
                {
                    using (var video = new Mp4Writer(temp, 162, 94, 15))
                    {
                        CheckFrameBuffer(video.Frame);
                        CheckNv12Pitch();
                        const long step = TimeSpan.TicksPerSecond / 15;
                        for (int i = 0; i < 15; i++)
                        {
                            video.Frame.Draw(g =>
                            {
                                g.Clear(Color.Navy);
                                g.FillRectangle(Brushes.Coral, 8 * i, 10, 20, 20);
                            });
                            video.Write(i * step);
                        }
                        video.Finish(15 * step);
                    }
                }).GetAwaiter().GetResult();
                string result = FileNames.Publish(temp, path);
                Check(File.ReadAllText(path) == "original" && !File.Exists(temp) && Path.GetFileName(result) == "clip (2).mp4",
                    "A recording never replaces an existing video");
                string data = Encoding.ASCII.GetString(File.ReadAllBytes(result));
                Check(data.Substring(4, 4) == "ftyp" && data.Contains("moov") && data.Contains("mdat") && data.Contains("avc1"),
                    "Windows writes a finalized H.264 MP4");
                Check(!data.Contains("mp4a"), "Video-only recordings have no audio stream");
                bool released = Task.Run(() =>
                {
                    string canceled = Path.Combine(folder, "cancel.mp4");
                    using (var video = new Mp4Writer(canceled, 162, 94, 30))
                    {
                        video.Frame.Draw(g => g.Clear(Color.Black));
                        video.Write(0);
                    }
                    using (var file = File.Open(canceled, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                        return file.CanWrite;
                }).GetAwaiter().GetResult();
                Check(released, "Canceling during encoder startup releases the output file");
                Task.Run(() =>
                {
                    var tracks = audio.Tracks;
                    using (var video = new Mp4Writer(temp, 162, 94, 30, tracks))
                    {
                        video.Frame.Draw(g => g.Clear(Color.Navy));
                        var mixer = new AudioMixer((pcm, frames, first) =>
                        {
                            for (int j = 0; j < tracks.Length; j++) video.WriteAudio(j, pcm, frames, first);
                        });
                        var samples = new short[1600 * 2];
                        for (int i = 0; i < samples.Length; i++) samples[i] = (short)(4000 * Math.Sin(i * Math.PI / 48));
                        for (int i = 0; i < 30; i++)
                        {
                            long time = i * TimeSpan.TicksPerSecond / 30;
                            video.Write(time);
                            mixer.Add(samples, 1600, time, 100);
                            mixer.Flush(time, false);
                        }
                        mixer.Flush(TimeSpan.TicksPerSecond, true);
                        video.Finish(TimeSpan.TicksPerSecond);
                    }
                }).GetAwaiter().GetResult();
                data = Encoding.ASCII.GetString(File.ReadAllBytes(temp));
                Check(data.Contains("mp4a") && data.Contains("avc1") && data.Contains("moov"),
                    "Windows writes both AAC and H.264 to the same MP4");
                Check(data.Contains("Mix\0") && data.Contains("System 1\0") &&
                    data.Contains("System 2\0") && data.Contains("Microphone\0"),
                    "The MP4 identifies the mix, both outputs and the microphone");
                RecordingRecoveryChecks(folder);
            }
            finally { Directory.Delete(folder, true); }
        }

        static void CheckNv12Pitch()
        {
            using var frame = new Mp4Writer.VideoFrame(6, 4, true);
            Check(frame.Stride == 6 && frame.Bytes == 36, "NV12 stores four Y rows and two interleaved UV rows");
            var source = Marshal.AllocHGlobal(8 * 6);
            try
            {
                for (int i = 0; i < 48; i++) Marshal.WriteByte(source, i, (byte)i);
                frame.Copy(source, 8);
                frame.Buffer.Lock(out var pixels, IntPtr.Zero, IntPtr.Zero);
                try
                {
                    Check(Enumerable.Range(0, 36).All(i => Marshal.ReadByte(pixels, i) == i / 6 * 8 + i % 6),
                        "NV12 readback strips driver padding from luma and chroma without dropping the final UV pair");
                }
                finally { frame.Buffer.Unlock(); }
            }
            finally { Marshal.FreeHGlobal(source); }
        }

        static void CheckFrameBuffer(Mp4Writer.VideoFrame frame)
        {
            using (var target = new RecordingTarget(IntPtr.Zero, new Rectangle(0, 0, 161, 93)))
            {
                RecordingTarget.TestFrame = g => g.FillRectangle(Brushes.Coral, 0, 0, 161, 93);
                try { target.TryCopy(frame, false); }
                finally { RecordingTarget.TestFrame = null; }
            }
            var original = frame.Buffer;
            bool failed = false;
            try { frame.Draw(g => { g.Clear(Color.Lime); throw new InvalidOperationException(); }); }
            catch (InvalidOperationException) { failed = true; }
            Check(failed && ReferenceEquals(original, frame.Buffer), "A failed capture preserves the last complete video frame");
            original.Lock(out var pixels, IntPtr.Zero, IntPtr.Zero);
            try
            {
                int Rgb(int x, int y) => Marshal.ReadInt32(pixels, y * frame.Stride + x * 4) & 0xFFFFFF;
                Check(Rgb(160, 92) == (Color.Coral.ToArgb() & 0xFFFFFF) && Rgb(161, 92) == 0 && Rgb(160, 93) == 0,
                    "Odd capture dimensions leave a black bottom and right edge in the encoder buffer");
            }
            finally { original.Unlock(); }
        }

        static void RecordingRecoveryChecks(string folder)
        {
            var original = Settings.Current;
            var settings = new Settings {
                SaveDir = folder, FileNameSave = "Recovery", RecordingFps = 30,
                SoundRecordStart = false, SoundRecordPause = false, SoundRecordStop = false
            };
            bool Finalized(string path) => path != null && !path.EndsWith(".tmp.mp4") &&
                Encoding.ASCII.GetString(File.ReadAllBytes(path)).Contains("moov");
            try
            {
                Settings.Current = settings;
                foreach (bool persistent in new[] { false, true })
                {
                    var session = new ScreenRecording(new Rectangle(0, 0, 160, 90), settings, false, false);
                    int frame = 0;
                    RecordingTarget.TestFrame = g =>
                    {
                        frame++;
                        if (frame == 4 || (persistent && frame > 4))
                            throw new InvalidOperationException("Simulated display failure");
                        g.Clear(Color.Navy);
                        if (frame == 10) session.Stop();
                    };
                    var run = session.RunAsync();
                    if (!run.Wait(8000)) { session.Stop(); throw new TimeoutException("Recording recovery"); }
                    Check(Finalized(run.Result) && (persistent ? session.FrameError != null :
                        session.FrameError == null && frame == 10), persistent ?
                        "A persistent display failure saves the playable part of the recording" :
                        "A single missing frame does not end a recording");
                }
                var denied = new ScreenRecording(new Rectangle(0, 0, 160, 90), settings, false, false);
                int attempts = 0;
                RecordingTarget.TestFrame = g =>
                {
                    if (++attempts == 4) throw new UnauthorizedAccessException("Capture permission revoked");
                    g.Clear(Color.Navy);
                };
                var interrupted = denied.RunAsync();
                if (!interrupted.Wait(8000)) { denied.Stop(); throw new TimeoutException("Revoked access"); }
                Check(Finalized(interrupted.Result) && denied.FrameError is UnauthorizedAccessException && attempts == 4,
                    "Revoked capture access stops immediately and saves the playable frames");
                RecordingTarget.TestFrame = null;
                if (Environment.GetEnvironmentVariable("GLINT_CHECK_WINDOW") != "1") return;
                using (var form = new Form { FormBorderStyle = FormBorderStyle.None, Size = new Size(321, 181),
                    ShowInTaskbar = false, BackColor = Color.Navy })
                {
                    form.Show();
                    var session = new ScreenRecording(form.Bounds, settings, false, false, form.Handle);
                    var run = session.RunAsync();
                    try
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        while (!run.IsCompleted && session.Elapsed.TotalMilliseconds < 400 && clock.ElapsedMilliseconds < 5000)
                        {
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(10);
                        }
                        session.TogglePause();
                        var paused = session.Elapsed;
                        System.Threading.Thread.Sleep(150);
                        form.Close();
                        clock.Restart();
                        while (!run.IsCompleted && clock.ElapsedMilliseconds < 4000)
                        {
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(10);
                        }
                        Check(run.IsCompleted && Finalized(run.GetAwaiter().GetResult()) && session.WindowLost &&
                            session.Elapsed == paused, "Closing a paused window saves immediately without adding paused time");
                    }
                    finally { session.Stop(); }
                }
            }
            finally
            {
                RecordingTarget.TestFrame = null;
                Settings.Current = original;
            }
        }

        static void AudioMixChecks()
        {
            long written = 0;
            var first = new short[12];
            var mixer = new AudioMixer((data, frames, offset) =>
            {
                if (offset != written) throw new Exception("Audio timeline gap");
                if (offset < first.Length / 2)
                    Array.Copy(data, 0, first, offset * 2, Math.Min(frames * 2, first.Length - offset * 2));
                written += frames;
            });
            long Tick(int n) => n * TimeSpan.TicksPerSecond / AudioMixer.Rate;
            mixer.Add(new short[] { 30, 60, 900, -600, 30000, -15000 }, 3, Tick(-1), 100);
            mixer.Add(new short[] { 600, 1200, 12000, -6000 }, 2, 0, 50);
            mixer.Add(new short[] { 9000, 9000 }, 1, Tick(3), 100);
            mixer.Flush(Tick(3), true);
            mixer.Add(new short[] { 200, 400 }, 1, Tick(4), 25);
            mixer.Flush(Tick(6), true);
            Check(first[0] == 1200 && first[1] == 0, "Mix stereo sources at independent levels");
            Check(first[2] == short.MaxValue && first[3] == -16384, "Limit loud peaks without shifting the stereo balance");
            Check(first[4] == 0 && first[6] == 0 && first[8] == 50 && first[9] == 100 && first[10] == 0,
                "Pad gaps with silence and discard samples after a pause");
            mixer.Flush(TimeSpan.TicksPerSecond * 5, true);
            Check(written == AudioMixer.Rate * 5, "A silent device still produces a continuous audio timeline");
            short peak = 0;
            var quiet = new AudioMixer((data, frames, offset) => peak = data[0]);
            quiet.Add(new short[] { 20000, 0 }, 1, 0, 5, 5);
            quiet.Flush(Tick(1), true);
            Check(peak == 50, "Master and per-device levels combine even below one percent");
        }
    }
}
