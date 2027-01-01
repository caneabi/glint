using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Glint
{
    sealed class ScreenRecording
    {
        readonly Size size;
        readonly RecordingTarget target;
        readonly int fps;
        readonly bool cursor;
        readonly string folder;
        readonly RecordingAudio audio;
        readonly object gate = new object();
        bool stopped, paused, running;
        long origin, elapsed;
        public AudioSourceException AudioError { get; private set; }
        public Exception FrameError { get; private set; }
        public bool WindowLost { get; private set; }

        public ScreenRecording(Rectangle area, Settings settings, bool systemAudio, bool microphone, IntPtr window = default(IntPtr))
        {
            size = FrameSize(area);
            target = new RecordingTarget(window, area);
            fps = settings.RecordingFps;
            cursor = settings.RecordCursor;
            audio = new RecordingAudio(settings, systemAudio, microphone);
            folder = settings.SaveDir;
        }

        // H.264 needs even dimensions. Pad an odd edge instead of reading outside the selection.
        internal static Size FrameSize(Rectangle area) =>
            new Size((area.Width + 1) & ~1, (area.Height + 1) & ~1);

        long Position => running ? AudioSource.Now() - origin : elapsed;
        public TimeSpan Elapsed { get { lock (gate) return TimeSpan.FromTicks(Position); } }
        public bool Paused { get { lock (gate) return paused; } }

        bool WaitUntilResumed()
        {
            lock (gate)
            {
                // A paused frame pool may not signal Closed until another frame is read.
                while (paused && !stopped)
                {
                    if (target.WindowClosed) { WindowClosed(); break; }
                    Monitor.Wait(gate, target.IsWindow ? 200 : Timeout.Infinite);
                }
                return !stopped;
            }
        }

        void EndSegment()
        {
            elapsed = Position;
            running = false;
            Monitor.Pulse(gate);
        }

        public void TogglePause()
        {
            lock (gate)
            {
                if (stopped) return;
                paused = !paused;
                if (paused) EndSegment();
                else Monitor.Pulse(gate);
            }
        }

        public void Stop() => EndRecording(false);

        void WindowClosed() => EndRecording(true);

        void EndRecording(bool windowLost)
        {
            lock (gate)
            {
                if (stopped) return;
                WindowLost = windowLost;
                stopped = true;
                EndSegment();
            }
        }

        public Task<string> RunAsync()
        {
            var name = FileNames.ForSave(size.Width, size.Height) + ".mp4";
            return Task.Run(() =>
            {
                string path = Save(name);
                if (path != null) Sounds.Play(Sounds.Kind.RecordStop);
                return path;
            });
        }

        string Save(string name)
        {
            Directory.CreateDirectory(folder);
            string temp = Path.Combine(folder, ".glint-" + Guid.NewGuid().ToString("N") + ".tmp.mp4");
            bool complete = false;
            try
            {
                using (target)
                using (audio)
                {
                    target.Start(cursor, fps);
                    using var writer = new Mp4Writer(temp, size.Width, size.Height, fps, audio.Tracks, target.Nv12);
                    audio.Open(writer);
                    if (!Capture(writer)) return null;
                    writer.Finish(Elapsed.Ticks);
                }
                complete = true;
                try { return FileNames.Publish(temp, Path.Combine(folder, name)); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    // A failed rename should never cost the user a finished recording.
                    if (!File.Exists(temp)) throw;
                    Log.Error("Renaming recording", ex);
                    return temp;
                }
            }
            finally
            {
                try { if (!complete) File.Delete(temp); }
                catch (Exception ex) { Log.Error("Removing unfinished recording", ex); }
            }
        }

        bool Capture(Mp4Writer writer)
        {
            long next = 0;
            try
            {
                while (true)
                {
                    if (!WaitUntilResumed()) return next > 0;
                    lock (gate)
                    {
                        if (paused || stopped) continue;
                        // Anchor all devices to one clock and skip the time spent paused.
                        origin = AudioSource.Now() - elapsed;
                        running = true;
                    }
                    target.Resume();
                    audio.Start(origin);
                    Sounds.Play(Sounds.Kind.RecordStart);
                    int missed = 0;
                    while (true)
                    {
                        long timestamp;
                        lock (gate)
                        {
                            if (!running) break;
                            timestamp = next == 0 ? 0 : Position;
                            if (timestamp < next)
                            {
                                Monitor.Wait(gate, (int)Math.Ceiling((next - timestamp) / (double)TimeSpan.TicksPerMillisecond));
                                continue;
                            }
                        }

                        // Keep video on the frame clock even when Windows wakes the capture thread late.
                        long index = timestamp * fps / TimeSpan.TicksPerSecond;
                        long deadline = ((index + 1) * TimeSpan.TicksPerSecond + fps - 1) / fps;
                        bool available;
                        try { available = target.TryCopy(writer.Frame, cursor); }
                        catch (Exception ex) when (next > 0 && (ex is InvalidOperationException ||
                            ex is ExternalException || ex is ArgumentException || ex is UnauthorizedAccessException))
                        {
                            // Hold the last good frame for up to half a second, then save the clip.
                            if (ex is UnauthorizedAccessException || ++missed >= (fps + 1) / 2)
                            {
                                FrameError = ex;
                                Stop();
                                break;
                            }
                            next = deadline;
                            if (!writer.Opening) audio.Drain(timestamp, false);
                            continue;
                        }
                        missed = 0;
                        lock (gate) if (!running) break;
                        if (!available)
                        {
                            WindowClosed();
                            break;
                        }
                        writer.Write(index * TimeSpan.TicksPerSecond / fps);
                        next = deadline;
                        // The one-second device buffers cover the short video startup queue.
                        if (!writer.Opening) audio.Drain(timestamp, false);
                    }
                    audio.Drain(Elapsed.Ticks, true);
                    if (Paused) Sounds.Play(Sounds.Kind.RecordPause);
                }
            }
            catch (AudioSourceException ex) when (next > 0)
            {
                // Preserve the playable part if a device is unplugged during a recording.
                Stop();
                AudioError = ex;
                audio.Drain(Elapsed.Ticks, true, recovering: true);
                return true;
            }
        }
    }
}
