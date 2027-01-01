using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Glint
{
    class Settings
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Glint");
#if SELFTEST || CHECKS
        public static string FileOverride;
        static string FilePath { get { return FileOverride ?? Path.Combine(Dir, "settings.ini"); } }
#else
        static readonly string FilePath = Path.Combine(Dir, "settings.ini");
#endif
        public static readonly Dictionary<string, string> Labels = new Dictionary<string, string> {
            {"Fullscreen","Fullscreen"},{"Area","Area"},
            {"AreaCopy","Area → Clipboard"},{"AreaEditor","Area → Editor"},
            {"RecordFullscreen","Record full screen"},{"RecordWindow","Record active window"},{"Record","Record an area"},
            {"Window","Pick window"},{"ActiveWindow","Active window"},
            {"Ocr","Recognize text (OCR)"},{"Scrolling","Scrolling capture"},{"Repeat","Repeat area"},{"Delayed","Fullscreen in 3 s"},{"Upload","Upload area"},{"Color","Pick color"},{"Measure","Measure screen"}};
        public Dictionary<string, string> Hotkeys = new Dictionary<string, string> {
            {"Fullscreen","Ctrl+Shift+D1"},{"Area","PrintScreen"},
            {"AreaCopy",""},{"AreaEditor",""},{"RecordFullscreen",""},{"RecordWindow",""},{"Record",""},
            {"Window","Ctrl+Shift+D3"},{"ActiveWindow","Ctrl+Shift+D4"},
            {"Ocr","Ctrl+Shift+D5"},{"Scrolling","Ctrl+Shift+D6"},{"Repeat","Ctrl+Shift+D7"},{"Delayed","Ctrl+Shift+D8"},{"Upload",""},{"Color","Ctrl+Shift+D9"},{"Measure","Ctrl+Shift+D0"}};
        public string SaveDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Glint");
        public (string View, bool Save, bool Copy) AfterCapture(string action)
        {
            if (action == "AreaCopy") return ("none", false, true);
            if (action == "AreaEditor") return ("editor", false, false);
            var view = After == "none" && !AutoSave && !AutoCopy ? "thumbnail" : After;
            return (view, AutoSave, AutoCopy);
        }

        public string After = "thumbnail";
        public bool AutoSave, AutoCopy;
        public bool Snap = true, Freeze = true, Crosshair = false;
        public int JpegQuality = 92, OutputScale = 100;
        public List<Destination> Destinations = new List<Destination>();
        public string ActiveDestination = "";
        public bool SetupDone, ShowTray = true, StartInTray = true, AutoUpdate = true, GlobalKeys = true, PreviewOnMain;
        public bool SoundScreenshot = true, SoundUpload = true, SoundCopy = true;
        public bool SoundRecordStart = true, SoundRecordPause = true, SoundRecordStop = true;
        public string RecordingSoundDevice = "";
        public string Language = "en", UpdateChannel = "stable", WindowBg = "trim", WindowBgColor = "#404448", FileNameSave = FileNames.DefaultSave, FileNameUpload = FileNames.DefaultUpload;
        public int FileCounter = 1;
        public static readonly Dictionary<string, string> PreviewLabels = new Dictionary<string, string> {
            {"copy","Copy"},{"edit","Editor"},{"pin","Pin"},
            {"save","Save"},{"upload","Upload"},{"ocr","Text"},{"close","Close"}};
        public static readonly Dictionary<string, string> PanelLabels = new Dictionary<string, string> {
            {"copy","Color panel: Copy"},{"close","Color panel: Close"},{"pick","Color panel: New color"},{"swap","Color panel: Swap"}};
        public Dictionary<string, string> PanelKeys = new Dictionary<string, string> {
            {"copy","Ctrl+C"},{"close","Escape"},{"pick","Space"},{"swap","X"}};
        public Dictionary<string, string> PreviewKeys = new Dictionary<string, string> {
            {"copy","Escape"},{"edit","Return"},{"pin","Ctrl+P"},{"save","Ctrl+S"},{"upload","Ctrl+U"},{"ocr","Ctrl+T"},{"close","Delete"}};
        public string Format = "auto"; // auto | png | jpg | webp
        public string ColorFormat = "hex"; // one of Colors.Formats
        public string ColorAfter = "panel"; // panel | copy
        public string LinkFormat = "url"; // url | markdown
        public bool GlassBlur = true; // off: glass windows use a plain color
        public int MaxScroll = 20000;
        public bool ManualScroll;
        public int RecordingFps = 30;
        public bool RecordCursor = true;
        public bool RecordSystemAudio, RecordMicrophone;
        // An empty selection follows the default output.
        public readonly Dictionary<string, int> AudioOutputs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public string MicrophoneDevice = "";
        public int SystemAudioLevel = 100, MicrophoneLevel = 100;
        public List<string> ColorHistory = new List<string>();
        public static Settings Current = new Settings();

        static readonly object SaveGate = new object();
        // Secrets DPAPI can't read right now, kept so saving doesn't erase them.
        static readonly Dictionary<string, string> Unreadable = new Dictionary<string, string>();

        public static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                bool v2 = false, v3 = false;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int i = line.IndexOf('=');
                    if (i < 1) continue;
                    string k = line.Substring(0, i), v = line.Substring(i + 1);
                    if (k == "version") { v2 = v == "2" || v == "3"; v3 = v == "3"; }
                    else if (k == "uploadActive") Current.ActiveDestination = v;
                    else if (k == "setupDone") Current.SetupDone = v == "1";
                    else if (k == "language") Current.Language = v;
                    else if (k == "showTray") Current.ShowTray = v == "1";
                    else if (k == "startInTray") Current.StartInTray = v == "1";
                    else if (k == "autoUpdate") Current.AutoUpdate = v == "1";
                    else if (k == "globalKeys") Current.GlobalKeys = v == "1";
                    else if (k == "previewOnMain") Current.PreviewOnMain = v == "1";
                    else if (k == "windowBg") Current.WindowBg = v;
                    else if (k == "fileNameSave") Current.FileNameSave = v;
                    else if (k == "fileNameUpload") Current.FileNameUpload = v;
                    else if (k == "fileCounter") int.TryParse(v, out Current.FileCounter);
                    else if (k == "windowBgColor") Current.WindowBgColor = v;
                    else if (k == "soundScreenshot") Current.SoundScreenshot = v == "1";
                    else if (k == "soundUpload") Current.SoundUpload = v == "1";
                    else if (k == "soundCopy") Current.SoundCopy = v == "1";
                    else if (k == "soundRecordStart") Current.SoundRecordStart = v == "1";
                    else if (k == "soundRecordPause") Current.SoundRecordPause = v == "1";
                    else if (k == "soundRecordStop") Current.SoundRecordStop = v == "1";
                    else if (k == "recordingSoundDevice") Current.RecordingSoundDevice = v;
                    else if (k == "updateChannel") Current.UpdateChannel = v == "nightly" ? "nightly" : "stable";
                    else if (k.StartsWith("dest."))
                    {
                        var parts = k.Split('.');
                        if (parts.Length != 3) continue;
                        var d = Current.Destinations.FirstOrDefault(x => x.Id == parts[1]);
                        if (d == null) { d = new Destination { Id = parts[1] }; Current.Destinations.Add(d); }
                        bool secret = Array.IndexOf(Destination.SecretFields, parts[2]) >= 0;
                        string plain = secret ? Secrets.Unprotect(v) : v;
                        if (secret && plain == "" && v != "") { Unreadable[k] = v; Log.Info("Cannot read secret: " + k); }
                        d.Set(parts[2], plain);
                    }
                    else if (k.StartsWith("hotkey.")) Current.Hotkeys[k.Substring(7)] = v;
                    else if (k.StartsWith("preview.")) Current.PreviewKeys[k.Substring(8)] = v;
                    else if (k.StartsWith("panel.") && k != "panel.copyClose") Current.PanelKeys[k.Substring(6)] = v;
                    else if (k == "snap") Current.Snap = v == "1";
                    else if (k == "freeze") Current.Freeze = v == "1";
                    else if (k == "crosshair") Current.Crosshair = v == "1";
                    else if (k == "jpegQuality") int.TryParse(v, out Current.JpegQuality);
                    else if (k == "outputScale") int.TryParse(v, out Current.OutputScale);
                    else if (k == "saveDir") Current.SaveDir = v;
                    else if (k == "after") Current.After = v;
                    else if (k == "autoSave") Current.AutoSave = v == "1";
                    else if (k == "autoCopy") Current.AutoCopy = v == "1";
                    else if (k == "format") Current.Format = v;
                    else if (k == "colorFormat") Current.ColorFormat = v;
                    else if (k == "glassBlur") Current.GlassBlur = v == "1";
                    else if (k == "linkFormat") Current.LinkFormat = v == "markdown" ? "markdown" : "url";
                    else if (k == "colorAfter") Current.ColorAfter = v == "copy" ? "copy" : "panel";
                    else if (k == "maxScroll") int.TryParse(v, out Current.MaxScroll);
                    else if (k == "manualScroll") Current.ManualScroll = v == "1";
                    else if (k == "recordingFps") Current.RecordingFps = v == "15" ? 15 : 30;
                    else if (k == "recordCursor") Current.RecordCursor = v == "1";
                    else if (k == "recordSystemAudio") Current.RecordSystemAudio = v == "1";
                    else if (k == "recordMicrophone") Current.RecordMicrophone = v == "1";
                    else if (k == "systemAudioDevice" && v != "") Current.AudioOutputs[v] = 100;
                    else if (k == "audioOutput")
                    {
                        int split = v.IndexOf('|');
                        if (split > 0 && split < v.Length - 1)
                            Current.AudioOutputs[v.Substring(split + 1)] = RecordingLevel(v.Substring(0, split));
                    }
                    else if (k == "microphoneDevice") Current.MicrophoneDevice = v;
                    else if (k == "systemAudioLevel") Current.SystemAudioLevel = RecordingLevel(v);
                    else if (k == "microphoneLevel") Current.MicrophoneLevel = RecordingLevel(v);
                    else if (k == "colorHistory") Current.ColorHistory = v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                }
                if (Current.After == "copy")
                {
                    Current.After = "none";
                    Current.AutoCopy = true;
                }
                if (Current.After != "editor" && Current.After != "none") Current.After = "thumbnail";
                Current.After = Current.AfterCapture(null).View;
                if (!v2 && Current.Hotkeys["Area"] == "Ctrl+Shift+D2") Current.Hotkeys["Area"] = "PrintScreen";
                if (!v3)
                    foreach (var old in new[] { "pin|P", "save|S", "upload|U", "ocr|T" })
                    {
                        var parts2 = old.Split('|');
                        string cur;
                        if (Current.PreviewKeys.TryGetValue(parts2[0], out cur) && cur == parts2[1]) Current.PreviewKeys[parts2[0]] = "Ctrl+" + parts2[1];
                    }
            }
            catch (Exception ex) { Log.Error("Load settings", ex); }
        }

        static int RecordingLevel(string value) =>
            int.TryParse(value, out int level) && level >= 5 && level <= 100 ? level : 100;

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var sb = new StringBuilder();
            void Write(string key, string value) => sb.Append(key).Append('=').AppendLine(value);
            void Flag(string key, bool value) => Write(key, value ? "1" : "0");
            void Bindings(string prefix, Dictionary<string, string> keys)
            {
                foreach (var pair in keys) Write(prefix + pair.Key, pair.Value);
            }

            sb.AppendLine("version=3");
            Write("uploadActive", ActiveDestination);
            Flag("setupDone", SetupDone);
            Write("language", Language);
            Flag("showTray", ShowTray);
            Flag("startInTray", StartInTray);
            Flag("autoUpdate", AutoUpdate);
            Flag("globalKeys", GlobalKeys);
            Flag("previewOnMain", PreviewOnMain);
            Write("windowBg", WindowBg);
            Write("windowBgColor", WindowBgColor);
            Write("fileNameSave", FileNameSave);
            Write("fileNameUpload", FileNameUpload);
            Write("fileCounter", FileCounter.ToString());
            Flag("soundScreenshot", SoundScreenshot);
            Flag("soundUpload", SoundUpload);
            Flag("soundCopy", SoundCopy);
            Flag("soundRecordStart", SoundRecordStart);
            Flag("soundRecordPause", SoundRecordPause);
            Flag("soundRecordStop", SoundRecordStop);
            Write("recordingSoundDevice", RecordingSoundDevice);
            Write("updateChannel", UpdateChannel);
            foreach (var d in Destinations)
                foreach (var f in Destination.Fields)
                {
                    string v = d.Get(f);
                    string key = "dest." + d.Id + "." + f;
                    if (string.IsNullOrEmpty(v))
                    {
                        if (Unreadable.TryGetValue(key, out string raw)) Write(key, raw);
                        continue;
                    }
                    Write(key, Array.IndexOf(Destination.SecretFields, f) >= 0 ? Secrets.Protect(v) : v.Replace("\r", "").Replace("\n", " "));
                }
            Bindings("hotkey.", Hotkeys);
            Bindings("preview.", PreviewKeys);
            Bindings("panel.", PanelKeys);
            Flag("snap", Snap);
            Flag("freeze", Freeze);
            Flag("crosshair", Crosshair);
            Write("saveDir", SaveDir);
            Write("after", After);
            Flag("autoSave", AutoSave);
            Flag("autoCopy", AutoCopy);
            Write("format", Format);
            Write("colorFormat", ColorFormat);
            Write("colorAfter", ColorAfter);
            Write("linkFormat", LinkFormat);
            Flag("glassBlur", GlassBlur);
            Write("maxScroll", MaxScroll.ToString());
            Flag("manualScroll", ManualScroll);
            Write("recordingFps", RecordingFps.ToString());
            Flag("recordCursor", RecordCursor);
            Flag("recordSystemAudio", RecordSystemAudio);
            Flag("recordMicrophone", RecordMicrophone);
            foreach (var output in AudioOutputs) Write("audioOutput", output.Value + "|" + output.Key);
            Write("microphoneDevice", MicrophoneDevice);
            Write("systemAudioLevel", SystemAudioLevel.ToString());
            Write("microphoneLevel", MicrophoneLevel.ToString());
            Write("colorHistory", string.Join(",", ColorHistory));
            Write("jpegQuality", JpegQuality.ToString());
            Write("outputScale", OutputScale.ToString());
            // Written next to the file first, a crash can't leave half a settings file.
            lock (SaveGate)
            {
                string temp = FilePath + ".tmp";
                File.WriteAllText(temp, sb.ToString());
                if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
                else File.Move(temp, FilePath);
            }
        }

        public static string KeyName(Keys k)
        {
            var parts = new List<string>();
            if ((k & Keys.Control) != 0) parts.Add("Ctrl");
            if ((k & Keys.Shift) != 0) parts.Add("Shift");
            if ((k & Keys.Alt) != 0) parts.Add("Alt");
            var code = k & Keys.KeyCode;
            parts.Add(code == Keys.PrintScreen ? "PrintScreen" : code == Keys.Return ? "Return" : code.ToString());
            return string.Join("+", parts);
        }

        public static string Pretty(string s)
        {
            if (string.IsNullOrEmpty(s)) return L.T("Not set");
            s = System.Text.RegularExpressions.Regex.Replace(s, @"\bD(\d)\b", "$1");
            s = s.Replace("Return", "Enter").Replace("Escape", "Esc");
            return s.Replace("Ctrl", L.T("Ctrl")).Replace("Shift", L.T("Shift"))
                .Replace("PrintScreen", L.T("PrtSc")).Replace("Snapshot", L.T("PrtSc")).Replace("Delete", L.T("Del"));
        }

        public static bool ParseKeys(string s, out Keys result)
        {
            result = Keys.None;
            if (string.IsNullOrEmpty(s)) return false;
            foreach (var part in s.Split('+'))
            {
                if (part == "Ctrl") result |= Keys.Control;
                else if (part == "Shift") result |= Keys.Shift;
                else if (part == "Alt") result |= Keys.Alt;
                else { Keys k; if (!Enum.TryParse(part, out k)) return false; result |= k; }
            }
            return true;
        }

        public static bool ParseHotkey(string s, out uint mod, out uint vk)
        {
            mod = 0; vk = 0;
            if (string.IsNullOrEmpty(s)) return false;
            foreach (var part in s.Split('+'))
            {
                if (part == "Ctrl") mod |= 2;
                else if (part == "Shift") mod |= 4;
                else if (part == "Alt") mod |= 1;
                else if (part == "Win") mod |= 8;
                else { Keys k; if (!Enum.TryParse(part, out k)) return false; vk = (uint)k; }
            }
            return vk != 0;
        }
    }
}
