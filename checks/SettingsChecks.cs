using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Glint
{
    static partial class Regression
    {
        static SettingsPage OpenPage(SettingsForm form, int index)
        {
            form.SelectPage(index);
            var viewport = form.Controls.OfType<SettingsViewport>().Single(v => v.Visible);
            return viewport.Controls.OfType<Panel>().Single().Controls.OfType<SettingsPage>().Single();
        }

        static void RecordShortcut(KeyRecorder recorder, Keys keys)
        {
            recorder.PerformClick();
            if (KeyHook.Recorder == null) throw new Exception("Shortcut recorder did not start");
            KeyHook.Recorder(keys);
            if (KeyHook.Recorder != null) throw new Exception("Shortcut recorder still active");
        }

        static void SettingsChecks()
        {
            var fields = new Destination();
            string id = fields.Id;
            foreach (var key in Destination.Fields) fields.Set(key, "value-" + key);
            fields.Set("id", "unused");
            fields.Set("Name", "unused");
            Check(fields.Get("Name") == "" && fields.Id == id && Destination.Fields.All(key =>
                fields.Get(key) == "value-" + key &&
                (string)typeof(Destination).GetField(char.ToUpperInvariant(key[0]) + key.Substring(1)).GetValue(fields) == fields.Get(key)),
                "Each upload key maps to the correct field and ignores unknown keys");

            if (Tray.Instance != null || KeyHook.Recorder != null) throw new Exception("Expected isolated shortcut checks");
            var original = Settings.Current;
            var previousFile = Settings.FileOverride;
            var file = Settings.FileOverride = Path.GetTempFileName();
            try
            {
                var s = Settings.Current = new Settings();
                File.WriteAllText(file, "version=3\nmaxScroll=50000\n");
                Settings.Load();
                Check(!s.ManualScroll && s.MaxScroll == 50000, "Existing settings default to automatic scrolling");
                Check(s.SoundRecordStart && s.SoundRecordPause && s.SoundRecordStop,
                    "Existing profiles enable all three recording sounds by default");
                Check(s.RecordingFps == 30 && s.RecordCursor && s.Hotkeys["Record"] == "" &&
                    !s.RecordSystemAudio && !s.RecordMicrophone, "Recording defaults to 30 fps with the cursor and no audio");
                Check(s.AudioOutputs.Count == 0 && s.MicrophoneDevice == "" &&
                    s.Hotkeys["RecordFullscreen"] == "" && s.Hotkeys["RecordWindow"] == "",
                    "Existing profiles use Windows defaults without registering recording shortcuts");
                s.Hotkeys["Record"] = "Ctrl+F9";
                s.Hotkeys["RecordFullscreen"] = "Ctrl+F10";
                s.Hotkeys["RecordWindow"] = "Ctrl+F11";
                s.Hotkeys["Area"] = "Ctrl+F6";
                var destination = new Destination { Name = "Example", Hotkey = "Ctrl+F7" };
                s.Destinations.Add(destination);
                using (var form = new SettingsForm { StartPosition = FormStartPosition.Manual, Location = new Point(-10000, -10000) })
                {
                    form.Show();
                    var page = OpenPage(form, 1);
                    var after = page.Controls.OfType<Segmented>().Single(c => c.Value == "thumbnail");
                    var automatic = page.Controls.OfType<Toggle>().OrderBy(c => c.Top).Take(2).ToArray();
                    after.Index = 2;
                    after.Changed();
                    Check(after.Value == "thumbnail" && !s.AutoCopy && !s.AutoSave, "Never discard a screenshot without a destination");
                    automatic[0].On = true;
                    automatic[0].Changed();
                    after.Index = 2;
                    after.Changed();
                    Check(s.AfterCapture(null) == ("none", true, false), "Save without opening a window");
                    automatic[0].On = false;
                    automatic[0].Changed();
                    Check(after.Value == "thumbnail" && s.After == "thumbnail", "Restore preview when the last output is turned off");
                    var mode = page.Controls.OfType<Segmented>().Single(c => c.Value == "auto");
                    mode.Index = 1;
                    mode.Changed();
                    Check(s.ManualScroll, "Capture page switches to manual scrolling");
                    var capture = OpenPage(form, 2);
                    var fps = capture.Controls.OfType<Segmented>().Single(c => c.Value == "30");
                    Check(capture.Controls.OfType<AudioDevicePicker>().Count(p => p.Visible && p.Enabled) == 2,
                        "Both audio devices can be selected before turning on audio");
                    var devices = new List<KeyValuePair<string, string>> {
                        new KeyValuePair<string, string>("bus-a", "Music"),
                        new KeyValuePair<string, string>("bus-b", "Chat")
                    };
                    using (var popup = AudioDevicePicker.CreateMenu(true, devices, fps.Width, null))
                    {
                        var rows = popup.Items.OfType<ToolStripMenuItem>().ToArray();
                        popup.Size = new Size(fps.Width, 124);
                        Check(!popup.Region.IsVisible(0, 0) && !popup.Region.IsVisible(popup.Width - 1, 0) &&
                            !popup.Region.IsVisible(popup.Width - 1, popup.Height - 1) && !popup.Region.IsVisible(0, popup.Height - 1) &&
                            popup.Region.IsVisible(popup.Width / 2, popup.Height - 1), "Dropdown corners are cut out while the bottom rim stays intact");
                        rows[1].PerformClick();
                        rows[2].PerformClick();
                        var gains = popup.Items.OfType<ToolStripControlHost>().Where(h => h.Available).ToArray();
                        Check(rows[1].Checked && rows[2].Checked && !rows[0].Checked && gains.Length == 2,
                            "Selecting two outputs keeps both checked and exposes two sliders");
                        var gain = (Slider)gains[1].Control;
                        gain.Value = 40;
                        gain.Changed();
                        Check(s.AudioOutputs["bus-b"] == 40 && s.AudioOutputs["bus-a"] == 100 && !s.RecordSystemAudio,
                            "A gain change affects only the selected bus and never enables recording");
                        rows[0].PerformClick();
                        Check(s.AudioOutputs.Count == 0 && rows[0].Checked && !rows[1].Checked && !rows[2].Checked,
                            "Windows default replaces explicit outputs to avoid duplicate audio");
                    }
                    fps.Index = 0;
                    fps.Changed();
                    var toggles = capture.Controls.OfType<Toggle>().ToArray();
                    var levels = capture.Controls.OfType<Slider>().ToArray();
                    var cursor = toggles[0];
                    cursor.On = false;
                    cursor.Changed();
                    Check(s.RecordingFps == 15 && !s.RecordCursor, "Recording controls update frame rate and cursor");
                    Check(toggles.Length == 3 && levels.Length == 2 && levels.All(l => !l.Enabled),
                        "Recording page starts with both volume controls disabled");
                    toggles[1].On = true;
                    toggles[1].Changed();
                    levels[0].Value = 65;
                    levels[0].Changed();
                    Check(s.RecordSystemAudio && !s.RecordMicrophone && levels[0].Enabled && !levels[1].Enabled,
                        "System audio does not enable the microphone");
                    toggles[2].On = true;
                    toggles[2].Changed();
                    levels[1].Value = 85;
                    levels[1].Changed();
                    Check(s.RecordSystemAudio && s.RecordMicrophone && levels.All(l => l.Enabled),
                        "Recording both audio sources enables separate volume controls");
                    toggles[1].On = false;
                    toggles[1].Changed();
                    Check(!s.RecordSystemAudio && s.RecordMicrophone && !levels[0].Enabled && levels[1].Enabled,
                        "Microphone recording works without system audio");
                    s.AudioOutputs.Add("{0.0.0.00000000}.{speaker-id}", 70);
                    s.AudioOutputs.Add("{0.0.0.00000000}.{mixer-id}", 35);
                    s.MicrophoneDevice = "{0.0.1.00000000}.{mic-id}";
                    var sounds = OpenPage(form, 5);
                    var playback = sounds.Controls.OfType<AudioDevicePicker>().Single();
                    Check(playback.Visible && playback.Enabled && playback.Width == fps.Width &&
                        s.RecordingSoundDevice == "" && playback.Text == L.T("Windows default"),
                        "Recording sounds use the Windows default output until a device is selected");
                    using (var popup = playback.CreatePopup(devices))
                    {
                        var rows = popup.Items.OfType<ToolStripMenuItem>().ToArray();
                        Check(rows.Length == 3 && rows[0].Checked && !popup.Items.OfType<ToolStripControlHost>().Any(),
                            "Recording sound output offers a single device without recording volume sliders");
                        rows[1].PerformClick();
                        rows[2].PerformClick();
                        Check(s.RecordingSoundDevice == "bus-b" && playback.Text == "Chat" && rows[2].Checked &&
                            !rows[0].Checked && !rows[1].Checked && s.AudioOutputs.Count == 2 &&
                            s.MicrophoneDevice == "{0.0.1.00000000}.{mic-id}",
                            "Switching recording sound output leaves the recorded outputs and microphone alone");
                        rows[0].PerformClick();
                        Check(s.RecordingSoundDevice == "" && playback.Text == L.T("Windows default"),
                            "Recording sounds can follow the Windows default again");
                        rows[1].PerformClick();
                    }
                    var cues = sounds.Controls.OfType<Toggle>().Skip(3).ToArray();
                    var previews = sounds.Controls.OfType<IconButton>().Skip(3).ToArray();
                    Check(cues.Length == 3 && cues.All(c => c.On) && previews.Length == 3 &&
                        previews.All(b => b.Visible && b.Enabled && b.Changed != null),
                        "Each recording sound has a switch and a preview button");
                    for (int i = 0; i < cues.Length; i++)
                    {
                        cues[i].On = false;
                        cues[i].Changed();
                        Check(s.SoundRecordStart == cues[0].On && s.SoundRecordPause == cues[1].On && s.SoundRecordStop == cues[2].On &&
                            previews[i].Enabled && s.SoundScreenshot && s.SoundCopy && s.SoundUpload,
                            "Muting " + sounds.LabelAt(i + 3) + " keeps its preview available and other sounds unchanged");
                    }
                    var channel = OpenPage(form, 0).Controls.OfType<Segmented>().Single();
                    foreach (int index in new[] { 1, 0 })
                    {
                        OpenPage(form, 0);
                        channel.Index = index;
                        channel.Changed();
                        Check(s.UpdateChannel == channel.Value && OpenPage(form, 9).LabelAt(0) == L.T("Version ") + Updater.CurrentText,
                            "Info shows current version after switching to " + channel.Value);
                    }

                    var keys = OpenPage(form, 3).Controls.OfType<KeyRecorder>().ToArray();
                    Check(new[] { "Ctrl+F9", "Ctrl+F10", "Ctrl+F11" }.All(key => keys.Count(r => r.Value == key) == 1),
                        "Full screen, window and area recording have separate shortcuts");
                    var area = keys.Single(r => r.Value == "Ctrl+F6");
                    var upload = OpenPage(form, 7);
                    var old = upload.Controls.OfType<KeyRecorder>().Single();
                    upload.Controls.OfType<Toggle>().Single().Changed();
                    PumpUntil(() => old.IsDisposed);
                    var target = upload.Controls.OfType<KeyRecorder>().Single();
                    RecordShortcut(target, Keys.Control | Keys.F7);
                    Check(destination.Hotkey == "Ctrl+F7", "Rebuilt upload page keeps the same shortcut");

                    var before = File.ReadAllText(file);
                    form.ShortcutTaken = key =>
                    {
                        if (destination.Hotkey != "Ctrl+F7" || File.ReadAllText(file) != before)
                            throw new Exception("Upload shortcut saved before conflict check");
                        return key == "Ctrl+F8";
                    };
                    RecordShortcut(target, Keys.Control | Keys.F8);
                    Check(target.Taken && destination.Hotkey == "Ctrl+F8" && File.ReadAllText(file).Contains(".hotkey=Ctrl+F8"),
                        "Conflicting upload shortcut shows a warning and is saved");

                    int probes = 0;
                    form.ShortcutTaken = key => { probes++; return false; };
                    RecordShortcut(target, Keys.Control | Keys.F6);
                    Check(!target.Taken && area.Value == "" && s.Hotkeys["Area"] == "" && destination.Hotkey == "Ctrl+F6",
                        "Upload takes over the global shortcut");
                    OpenPage(form, 3);
                    RecordShortcut(area, Keys.Control | Keys.F6);
                    Check(probes == 2 && target.Value == "" && destination.Hotkey == "" && s.Hotkeys["Area"] == "Ctrl+F6",
                        "Both moves check the existing binding and clear the previous owner");
                }
                Settings.Current = new Settings();
                Settings.Load();
                Check(Settings.Current.ManualScroll && Settings.Current.MaxScroll == 50000,
                    "Scroll mode and height survive reloading settings");
                Check(!Settings.Current.SoundRecordStart && !Settings.Current.SoundRecordPause && !Settings.Current.SoundRecordStop,
                    "Muted recording sounds survive a restart");
                Check(Settings.Current.RecordingSoundDevice == "bus-a", "The output for recording sounds survives a restart");
                Check(Settings.Current.RecordingFps == 15 && !Settings.Current.RecordCursor &&
                    Settings.Current.Hotkeys["Record"] == "Ctrl+F9" && Settings.Current.Hotkeys["RecordFullscreen"] == "Ctrl+F10" &&
                    Settings.Current.Hotkeys["RecordWindow"] == "Ctrl+F11", "Recording preferences and shortcuts survive a restart");
                Check(Settings.Current.AudioOutputs.SequenceEqual(s.AudioOutputs) && Settings.Current.MicrophoneDevice == s.MicrophoneDevice,
                    "The microphone and multiple outputs with individual levels survive a restart");
                Check(Settings.Current.RecordMicrophone && !Settings.Current.RecordSystemAudio &&
                    Settings.Current.SystemAudioLevel == 65 && Settings.Current.MicrophoneLevel == 85,
                    "Audio choices and both volumes survive a restart");
                Check(Settings.Current.Hotkeys["Area"] == "Ctrl+F6" && Settings.Current.Destinations.Single().Hotkey == "",
                    "Shortcut reassignment survives reloading settings");
                File.WriteAllText(file, "version=3\nsystemAudioDevice=legacy-output\n");
                Settings.Current = new Settings();
                Settings.Load();
                Check(Settings.Current.AudioOutputs.Count == 1 && Settings.Current.AudioOutputs["legacy-output"] == 100,
                    "A single output selected in an earlier build keeps its original volume");
            }
            finally
            {
                Settings.Current = original;
                Settings.FileOverride = previousFile;
                File.Delete(file);
            }
        }
    }
}
