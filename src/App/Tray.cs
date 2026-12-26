using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Glint
{
    class Tray : ApplicationContext
    {
        readonly NotifyIcon icon = new NotifyIcon();
        readonly HotkeySink sink = new HotkeySink();
        readonly List<string> actions = new List<string>();
        public readonly HashSet<string> Failed = new HashSet<string>(); // actions whose hotkey Windows refused

        public bool IsTaken(string combo)
        {
            Keys k;
            uint mod, vk;
            if (!Settings.ParseKeys(combo, out k) || (k & Keys.KeyCode) == Keys.PrintScreen) return false; // the hook gets it first
            if (!Settings.ParseHotkey(combo, out mod, out vk)) return false;
            if (!Native.RegisterHotKey(sink.Handle, 0xBFFF, mod | 0x4000, vk)) return true;
            Native.UnregisterHotKey(sink.Handle, 0xBFFF);
            return false;
        }
        Rectangle lastArea = Rectangle.Empty;
        ScrollCapture scrolling;
        public static Tray Instance;
        public static bool RelaunchRequested;
        public const string ShowEventName = "Local\\Glint.ShowSettings.v1", QuitEventName = "Local\\Glint.Quit.v1";
        readonly System.Threading.EventWaitHandle showSignal, quitSignal;
        bool settingsOpen;

        public void OpenSettings()
        {
            if (settingsOpen) return;
            settingsOpen = true;
            try { using (var f = new SettingsForm()) { f.Shown += delegate { f.Activate(); }; f.ShowDialog(); } }
            finally { settingsOpen = false; RegisterAll(); }
        }

        public void ApplyTrayVisibility() { icon.Visible = Settings.Current.ShowTray; }

        public void RefreshMenu()
        {
            var old = icon.ContextMenuStrip;
            icon.ContextMenuStrip = BuildMenu();
            if (old != null) old.Dispose();
        }

        bool quitting;
        public async void Quit()
        {
            if (quitting) return;
            quitting = true;
            icon.Visible = false;
            SuspendHotkeys();
            await ImageOutput.WhenIdle;
            ExitThread();
        }

        public Tray(string[] files, bool openSettings = false)
        {
            Instance = this;
            icon.Icon = Brand.TrayIcon();
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += ThemeChanged;
            icon.Text = "Glint";
            icon.Visible = Settings.Current.ShowTray;
            icon.ContextMenuStrip = BuildMenu();
            icon.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) OpenSettings(); };
            KeyHook.Install();
            KeyHook.Intercept = key => scrolling == null ? FloatingPreview.GlobalKey(key)
                : key == Keys.Escape ? (Action)scrolling.Stop : null;
            sink.Pressed = i => { if (i >= 0 && i < actions.Count) Run(actions[i]); };
            RegisterAll();
            foreach (var f in files) OpenPath(f);
            showSignal = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, ShowEventName);
            quitSignal = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, QuitEventName);
            signalTimer.Tick += delegate { if (quitSignal.WaitOne(0)) Quit(); else if (showSignal.WaitOne(0)) OpenSettings(); };
            signalTimer.Start();
            if (openSettings || !Settings.Current.StartInTray) Later(100, OpenSettings);
            Later(15000, () => { if (Settings.Current.AutoUpdate) Updater.Check(false); });
            daily.Tick += delegate { if (Settings.Current.AutoUpdate) Updater.Check(false); };
            daily.Start();
        }

        readonly System.Windows.Forms.Timer signalTimer = new System.Windows.Forms.Timer { Interval = 300 };
        readonly System.Windows.Forms.Timer daily = new System.Windows.Forms.Timer { Interval = 24 * 60 * 60 * 1000 };

        void ThemeChanged(object s, Microsoft.Win32.UserPreferenceChangedEventArgs e)
        {
            if (e.Category == Microsoft.Win32.UserPreferenceCategory.General) icon.Icon = Brand.TrayIcon();
        }

        public ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();
            MenuKit.Style(menu, true);
            var keyed = new List<KeyValuePair<ToolStripMenuItem, string>>();
            Func<string, string, ToolStripMenuItem> capture = (k, iconName) =>
            {
                var it = MenuKit.Item(L.T(Settings.Labels[k]), () => Run(k), iconName);
                keyed.Add(new KeyValuePair<ToolStripMenuItem, string>(it, k));
                return it;
            };
            var open = MenuKit.Item(L.T("Open Glint"), OpenSettings);
            open.Image = MenuKit.MarkImage();
            menu.Items.Add(open);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(capture("Fullscreen", "monitor"));
            menu.Items.Add(capture("Area", "square-dashed"));
            menu.Items.Add(capture("Scrolling", "chevrons-down"));
            menu.Items.Add(capture("Ocr", "scan-text"));
            menu.Items.Add(capture("Color", "droplet"));
            menu.Items.Add(capture("Measure", "ruler"));
            var more = MenuKit.Sub(L.T("More"), true);
            more.Image = MenuKit.IconImage("ellipsis");
            more.DropDownItems.Add(capture("Repeat", "repeat"));
            more.DropDownItems.Add(capture("ActiveWindow", "app-window"));
            more.DropDownItems.Add(capture("Window", "mouse-pointer-2"));
            more.DropDownItems.Add(capture("Delayed", "timer"));
            more.DropDownItems.Add(capture("Upload", "cloud-upload"));
            more.DropDownItems.Add(new ToolStripSeparator());
            more.DropDownItems.Add(MenuKit.Item(L.T("Open image…"), OpenFile, "file"));
            more.DropDownItems.Add(MenuKit.Item(L.T("Load from clipboard"), LoadClipboard, "clipboard"));
            menu.Items.Add(more);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuKit.Item("GitHub", () => System.Diagnostics.Process.Start("https://github.com/caneabi/glint"), "github"));
            menu.Items.Add(MenuKit.Item(L.T("Report a bug"), () => System.Diagnostics.Process.Start("https://github.com/caneabi/glint/issues/new"), "bug"));
            menu.Items.Add(new ToolStripSeparator());
            var startup = MenuKit.Item(L.T("Start with Windows"), () =>
            {
                try { Installer.SetAutostart(!Installer.Autostart); }
                catch (Exception ex) { Toast.Error(L.T("Could not change autostart"), "Autostart", ex); }
            });
            menu.Items.Add(startup);
            menu.Items.Add(MenuKit.Item(L.T("Settings…"), OpenSettings));
            menu.Items.Add(MenuKit.Item(L.T("Quit"), Quit));
            menu.Opening += delegate
            {
                var s = Settings.Current;
                startup.Checked = Installer.Autostart;
                foreach (var kv in keyed)
                {
                    string hk;
                    kv.Key.ShortcutKeyDisplayString = s.Hotkeys.TryGetValue(kv.Value, out hk) && !string.IsNullOrEmpty(hk) ? Settings.Pretty(hk) : null;
                }
            };
            return menu;
        }

        void LoadClipboard()
        {
            if (!Clipboard.ContainsImage()) { Toast.Show(L.T("No image in the clipboard")); return; }
            using (var img = Clipboard.GetImage()) new Editor(Imaging.Normalize(img)).Show();
        }

        public void RunSetupSoon() { Later(50, RunSetup); }

        void RunSetup()
        {
            SuspendHotkeys();
            try
            {
                using (var w = new SetupWizard())
                {
                    w.ShowDialog();
                    if (w.Relaunch) { RelaunchRequested = true; Quit(); }
                }
            }
            finally { if (!RelaunchRequested) RegisterAll(); }
            if (!RelaunchRequested) OpenSettings();
        }

        public void SuspendHotkeys()
        {
            for (int i = 0; i < actions.Count; i++) Native.UnregisterHotKey(sink.Handle, i);
            actions.Clear();
            KeyHook.Bindings.Clear();
        }

        public void RegisterAll()
        {
            SuspendHotkeys();
            Failed.Clear();
            var failed = new List<string>();
            foreach (var p in Settings.Current.Hotkeys)
            {
                Keys combo;
                if (Settings.ParseKeys(p.Value, out combo) && (combo & Keys.KeyCode) == Keys.PrintScreen)
                {
                    var name = p.Key;
                    KeyHook.Bindings[combo] = () => Run(name);
                    continue;
                }
                uint mod, vk;
                if (!Settings.ParseHotkey(p.Value, out mod, out vk)) continue;
                if (Native.RegisterHotKey(sink.Handle, actions.Count, mod | 0x4000, vk)) actions.Add(p.Key);
                else { actions.Add(p.Key); failed.Add(L.T(Settings.Labels[p.Key])); Failed.Add(p.Key); }
            }
            foreach (var d in Settings.Current.Destinations)
            {
                Keys combo;
                if (!Settings.ParseKeys(d.Hotkey, out combo)) continue;
                string action = "upload:" + d.Id;
                if ((combo & Keys.KeyCode) == Keys.PrintScreen) { KeyHook.Bindings[combo] = () => Run(action); continue; }
                uint mod, vk;
                if (!Settings.ParseHotkey(d.Hotkey, out mod, out vk)) continue;
                if (!Native.RegisterHotKey(sink.Handle, actions.Count, mod | 0x4000, vk)) { failed.Add(L.T("Upload") + " " + d.Name); Failed.Add(action); }
                actions.Add(action);
            }
            if (failed.Count > 0) Toast.Error(L.T("Hotkey already in use"), "Hotkeys not registered: " + string.Join(", ", failed), null);
        }

        async void UploadTo(Destination d)
        {
            if (d == null) { Toast.Error(L.T("No upload target set up"), "No upload destination", null); return; }
            var src = Form.ActiveForm as IImageSource;
            if (src != null)
            {
                var current = src.CurrentImage();
                try { await Uploader.Run(current, d); }
                finally { if (src is Editor) current.Dispose(); }
                return;
            }
            Select(false, async capture => { using (capture.Item2) await Uploader.Run(capture.Item2, d); });
        }

        public void Run(string a)
        {
            if (scrolling != null || quitting) return;
            if (a.StartsWith("upload:"))
            {
                UploadTo(Settings.Current.Destinations.FirstOrDefault(x => "upload:" + x.Id == a));
                return;
            }
            switch (a)
            {
                case "Upload": UploadTo(Uploader.Active); break;
                case "Fullscreen": Deliver(Imaging.Grab(Screen.FromPoint(Cursor.Position).Bounds)); break;
                case "Delayed":
                    Toast.Show(L.T("Capturing in 3 seconds…"), 1200);
                    Later(3000, () => Run("Fullscreen"));
                    break;
                case "ActiveWindow":
                    var r = Native.WindowBounds(Native.GetForegroundWindow());
                    if (r.Width > 0) Deliver(Imaging.GrabWindow(Native.GetForegroundWindow()));
                    break;
                case "Repeat":
                    if (lastArea.Width > 0) Deliver(Imaging.Grab(lastArea)); else Run("Area");
                    break;
                case "Area":
                case "AreaCopy":
                case "AreaEditor":
                    Select(false, capture =>
                    {
                        lastArea = capture.Item1;
                        Deliver(capture.Item2, a);
                    });
                    break;
                case "Window": Select(true, r2 => Deliver(r2.Item2)); break;
                case "Ocr": Select(false, r2 => OcrAndCopy(r2.Item2)); break;
                case "Measure":
                    if (Overlay.Active) break;
                    var ruler = new Overlay(false, false, true);
                    Overlay.Active = true;
                    ruler.Show();
                    break;
                case "Color":
                    if (Overlay.Active) break;
                    var picker = new Overlay(false, true);
                    Overlay.Active = true;
                    picker.Show();
                    break;
                case "Scrolling": Select(false, areaSelected: StartScrolling); break;
            }
        }

        static void Select(bool windowMode, Action<Tuple<Rectangle, Bitmap>> done = null, Action<Rectangle> areaSelected = null)
        {
            if (Overlay.Active) return;
            var o = new Overlay(windowMode) { Done = done, AreaSelected = areaSelected };
            Overlay.Active = true;
            o.Show();
        }

        static void Later(int ms, Action a)
        {
            var t = new System.Windows.Forms.Timer { Interval = ms };
            t.Tick += delegate { t.Stop(); t.Dispose(); a(); };
            t.Start();
        }

        // The editor and the preview each dispose their own bitmap.
        public static async Task<string> OcrCopy(Bitmap b)
        {
            string text = await Ocr.Recognize(b);
            if (string.IsNullOrWhiteSpace(text)) return "";
            Clipboard.SetText(text);
            return text;
        }

        public async void OcrAndCopy(Bitmap b)
        {
            try
            {
                string text = await OcrCopy(b);
                if (text == "") { Toast.Show(L.T("No text found")); return; }
                Toast.Show(L.T("Text copied: ") + (text.Length > 48 ? text.Substring(0, 48) + "…" : text));
            }
            catch (Exception ex) { Toast.Error(Ocr.FailureMessage(ex), "OCR", ex); }
            finally { b.Dispose(); }
        }

        async void StartScrolling(Rectangle r)
        {
            scrolling = new ScrollCapture();
            try
            {
                var s = Settings.Current;
                var result = await scrolling.Run(r, s.MaxScroll, s.ManualScroll);
                if (result.Image != null) Deliver(result.Image);
                if (result.Incomplete) Toast.Show(L.T("Capture incomplete: could not align images."), 4500);
            }
            catch (Exception ex) { Toast.Error(L.T("Scrolling capture failed"), "Scrolling capture", ex); }
            finally { scrolling = null; }
        }

        async void Deliver(Bitmap b, string action = null)
        {
            string after = Settings.Current.AfterCapture(action);
            if (after != "copy") Sounds.Play(Sounds.Kind.Screenshot);
            if (after == "copy")
            {
                try { await ImageOutput.CopyAsync(b); }
                catch (Exception ex)
                {
                    new FloatingPreview(b).Show();
                    Toast.Error(L.T("Copy failed"), "Copy", ex);
                    return;
                }
                b.Dispose();
                Toast.Show(L.T("Copied to clipboard"));
                return;
            }
            if (after == "thumbnail") { new FloatingPreview(b).Show(); return; }
            new Editor(b).Show();
        }

        public void OpenFile()
        {
            using (var d = new OpenFileDialog { Filter = L.T("Images").Replace("|", "") + "|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif" })
                if (d.ShowDialog() == DialogResult.OK) OpenPath(d.FileName);
        }

        public void OpenPath(string f)
        {
            try
            {
                new Editor(Imaging.Load(f)).Show();
            }
            catch (Exception ex) { Toast.Error(L.T("Could not open image"), "Opening " + f, ex); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && Instance == this)
            {
                Instance = null;
                Microsoft.Win32.SystemEvents.UserPreferenceChanged -= ThemeChanged;
                signalTimer.Dispose();
                daily.Dispose();
                showSignal.Dispose();
                quitSignal.Dispose();
                SuspendHotkeys();
                KeyHook.Uninstall();
                sink.DestroyHandle();
                icon.ContextMenuStrip?.Dispose();
                icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
