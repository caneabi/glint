using System;
using System.Collections.Generic;

namespace Glint
{
    sealed class RecordingAudio : IDisposable
    {
        sealed class Input
        {
            public bool System;
            public string Id;
            public int Level, Master;
            public AudioSource Source;
            public AudioMixer Track;
        }

        readonly List<Input> inputs = new List<Input>();
        AudioMixer mix;
        long origin;

        // A single source needs no duplicate track.
        internal string[] Tracks
        {
            get
            {
                int offset = inputs.Count > 1 ? 1 : 0;
                var tracks = new string[inputs.Count + offset];
                if (offset > 0) tracks[0] = "Mix";
                for (int i = 0; i < inputs.Count; i++)
                    tracks[i + offset] = inputs[i].System ? "System " + (i + 1) : "Microphone";
                return tracks;
            }
        }

        internal RecordingAudio(Settings settings, bool system, bool microphone)
        {
            if (system)
            {
                if (settings.AudioOutputs.Count == 0) Add(true, "", settings.SystemAudioLevel);
                foreach (var output in settings.AudioOutputs)
                    Add(true, output.Key, output.Value, settings.SystemAudioLevel);
            }
            if (microphone) Add(false, settings.MicrophoneDevice, settings.MicrophoneLevel);
        }

        void Add(bool system, string id, int level, int master = 100) =>
            inputs.Add(new Input { System = system, Id = id, Level = level, Master = master });

        internal void Open(Mp4Writer writer)
        {
            if (inputs.Count == 0) return;
            mix = new AudioMixer(writer.WriteAudio);
            AudioMixer Track(int index) => new AudioMixer((data, count, time) => writer.WriteAudio(index, data, count, time));
            for (int i = 0; i < inputs.Count; i++)
            {
                var input = inputs[i];
                input.Source = new AudioSource(input.System, input.Id);
                if (inputs.Count > 1) input.Track = Track(i + 1);
            }
        }

        internal void Start(long clock)
        {
            origin = clock;
            foreach (var input in inputs) input.Source.Start();
        }

        internal void Drain(long through, bool final, bool recovering = false)
        {
            if (mix == null) return;
            foreach (var input in inputs)
            {
                try
                {
                    if (final) input.Source.Stop();
                    input.Source.Drain((data, count, timestamp) =>
                    {
                        long time = timestamp - origin;
                        mix.Add(data, count, time, input.Level, input.Master);
                        input.Track?.Add(data, count, time, input.Level, input.Master);
                    });
                }
                catch (AudioSourceException) when (recovering) { input.Source.Dispose(); }
            }
            mix.Flush(through, final);
            foreach (var input in inputs) input.Track?.Flush(through, final);
        }

        public void Dispose()
        {
            foreach (var input in inputs) input.Source?.Dispose();
        }
    }
}
