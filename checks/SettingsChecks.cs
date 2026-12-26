using System;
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
                s.Hotkeys["Area"] = "Ctrl+F6";
                var destination = new Destination { Name = "Example", Hotkey = "Ctrl+F7" };
                s.Destinations.Add(destination);
                using (var form = new SettingsForm { StartPosition = FormStartPosition.Manual, Location = new Point(-10000, -10000) })
                {
                    form.Show();
                    var mode = OpenPage(form, 1).Controls.OfType<Segmented>().Single(c => c.Value == "auto");
                    mode.Index = 1;
                    mode.Changed();
                    Check(s.ManualScroll, "Capture page switches to manual scrolling");
                    var channel = OpenPage(form, 0).Controls.OfType<Segmented>().Single();
                    foreach (int index in new[] { 1, 0 })
                    {
                        OpenPage(form, 0);
                        channel.Index = index;
                        channel.Changed();
                        Check(s.UpdateChannel == channel.Value && OpenPage(form, 8).LabelAt(0) == L.T("Version ") + Updater.CurrentText,
                            "Info shows current version after switching to " + channel.Value);
                    }

                    var area = OpenPage(form, 2).Controls.OfType<KeyRecorder>().Single(r => r.Value == "Ctrl+F6");
                    var upload = OpenPage(form, 6);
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
                    OpenPage(form, 2);
                    RecordShortcut(area, Keys.Control | Keys.F6);
                    Check(probes == 2 && target.Value == "" && destination.Hotkey == "" && s.Hotkeys["Area"] == "Ctrl+F6",
                        "Both moves check the existing binding and clear the previous owner");
                }
                Settings.Current = new Settings();
                Settings.Load();
                Check(Settings.Current.ManualScroll && Settings.Current.MaxScroll == 50000,
                    "Scroll mode and height survive reloading settings");
                Check(Settings.Current.Hotkeys["Area"] == "Ctrl+F6" && Settings.Current.Destinations.Single().Hotkey == "",
                    "Shortcut reassignment survives reloading settings");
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
