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
        readonly Control sink = new Control();
        readonly HotkeySink hotkeys = new HotkeySink();
        readonly Shortcuts keys;
        ContextMenuStrip menu;
        public HashSet<string> Failed => keys.Failed;

        public bool IsTaken(string combo)
        {
            Keys k;
            uint mod, vk;
            if (!Settings.ParseKeys(combo, out k) || (k & Keys.KeyCode) == Keys.PrintScreen) return false; // the hook gets it first
            if (!Settings.ParseHotkey(combo, out mod, out vk)) return false;
            if (!Native.RegisterHotKey(hotkeys.Handle, 0xBFFF, mod | 0x4000, vk)) return true;
            Native.UnregisterHotKey(hotkeys.Handle, 0xBFFF);
            return false;
        }
        Rectangle lastArea = Rectangle.Empty;
        ScrollCapture scrolling;
        RecordingBar recording;
        public static Tray Instance;
        public static bool RelaunchRequested;
        public const string ShowEventName = "Local\\Glint.ShowSettings.v1", QuitEventName = "Local\\Glint.Quit.v1";
        readonly Timer idle = new Timer { Interval = 250 };
        int handled, idleTicks;
        bool retiring;
        bool settingsOpen;

        public void OpenSettings()
        {
            if (settingsOpen) return;
            settingsOpen = true;
            try { using (var f = new SettingsForm()) { f.Shown += delegate { f.Activate(); }; f.ShowDialog(); } }
            finally { settingsOpen = false; RegisterAll(); }
        }

        public void ApplyTrayVisibility() => Console.WriteLine(Settings.Current.ShowTray ? "visible" : "hidden");

        public void RefreshMenu()
        {
            menu?.Dispose();
            menu = null;
        }

        void ShowMenu()
        {
            if (menu == null)
            {
                menu = new ContextMenuStrip();
                BuildMenu(menu);
            }
            Native.ForceForeground(hotkeys.Handle);
            menu.Show(Cursor.Position);
        }

        bool quitting;
        public async void Quit()
        {
            if (quitting) return;
            quitting = true;
            idle.Stop();
            SuspendHotkeys();
            if (recording != null) await recording.StopAsync();
            await ImageOutput.WhenIdle;
            if (Updater.Pending == null && !RelaunchRequested) Console.WriteLine("quit");
            ExitThread();
        }

        public Tray(string previousArea)
        {
            Instance = this;
            var parts = previousArea.Split(',');
            if (parts.Length == 4 && int.TryParse(parts[0], out int x) && int.TryParse(parts[1], out int y) &&
                int.TryParse(parts[2], out int width) && int.TryParse(parts[3], out int height))
                lastArea = new Rectangle(x, y, width, height);
            sink.CreateControl();
            keys = new Shortcuts(hotkeys.Handle, RunShortcut);
            hotkeys.Pressed = keys.Press;
            KeyHook.Install(action => sink.BeginInvoke(action));
            KeyHook.Intercept = key =>
            {
                if (scrolling != null) return key == Keys.Escape ? (Action)scrolling.Stop : null;
                if (recording != null) return key == Keys.Escape && recording.Ready ? (Action)recording.Close : null;
                return FloatingPreview.GlobalKey(key);
            };
            RegisterAll();
            idle.Tick += delegate
            {
                if (Busy) { idleTicks = 0; return; }
                if (++idleTicks == 8) Console.WriteLine("idle " + handled);
            };
            idle.Start();
            Task.Run(ReadCommands);
        }

        bool Busy => Application.OpenForms.Count != 0 || menu?.Visible == true || recording != null ||
            scrolling != null || !ImageOutput.WhenIdle.IsCompleted || Updater.Busy || BackgroundWork.Busy || pending != 0;

        void ReadCommands()
        {
            try
            {
                while (true)
                {
                    string command = Console.ReadLine();
                    if (command == null) break;
                    sink.BeginInvoke((Action)(() => Command(command)));
                }
            }
            catch (System.IO.IOException) { }
            catch (InvalidOperationException) { return; }
            try { sink.BeginInvoke((Action)Quit); }
            catch (InvalidOperationException) { }
        }

        void Command(string command)
        {
            if (quitting || retiring) return;
            idleTicks = 0;
            if (command == "retire")
            {
                if (Busy) { Console.WriteLine("busy"); return; }
                retiring = true;
                Console.WriteLine($"area {lastArea.X},{lastArea.Y},{lastArea.Width},{lastArea.Height}");
                ExitThread();
                return;
            }
            handled++;
            if (command == "languages") RefreshLanguages();
            else if (command == "open") OpenSettings();
            else if (command == "menu") ShowMenu();
            else if (command == "quit") Quit();
            else if (command == "check" && Settings.Current.AutoUpdate) Updater.Check(false);
            else if (command.StartsWith("file ")) Editor.OpenPath(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(command.Substring(5))));
            else if (command.StartsWith("key ")) RunShortcut(command.Substring(4));
        }

        async void RefreshLanguages()
        {
            using var work = new BackgroundWork();
            var updated = await Task.Run(L.UpdateInstalled);
            if (quitting || !updated.Contains(L.Code)) return;
            L.Init(Settings.Current.Language);
            RefreshMenu();
            Application.OpenForms.OfType<SettingsForm>().FirstOrDefault()?.Relocalize();
        }

        void BuildMenu(ContextMenuStrip menu)
        {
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
            var video = capture("Record", "video");
            menu.Items.Add(video);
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
            more.DropDownItems.Add(MenuKit.Item(L.T("Open image…"), Editor.OpenFile, "file"));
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
                video.Text = recording?.Command ?? L.T("Record screen");
                foreach (var kv in keyed)
                {
                    string hk;
                    kv.Key.ShortcutKeyDisplayString = s.Hotkeys.TryGetValue(kv.Value, out hk) && !string.IsNullOrEmpty(hk) ? Settings.Pretty(hk) : null;
                }
            };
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

        public void SuspendHotkeys() => keys.Suspend();

        public void RegisterAll()
        {
            keys.Register();
            if (Failed.Count > 0) Toast.Error(L.T("Hotkey already in use"), "Hotkeys not registered: " + keys.FailureText, null);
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

        void RunShortcut(string action)
        {
            if (action == "Record" && recording == null && scrolling == null && !quitting)
                Select(false, areaSelected: (area, window) => PrepareRecording(area, window, true), video: true);
            else Run(action);
        }

        public void Run(string a)
        {
            if (scrolling != null || quitting) return;
            if (recording != null)
            {
                if (a == "Record" || a == "RecordWindow" || a == "RecordFullscreen") recording.Toggle();
                return;
            }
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
                    }, recordSelected: PrepareRecording);
                    break;
                case "Window": Select(true, r2 => Deliver(r2.Item2), recordSelected: PrepareRecording); break;
                case "Ocr": Select(false, r2 => Ocr.CopyAndNotify(r2.Item2)); break;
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
                case "Scrolling": Select(false, areaSelected: (area, _) => StartScrolling(area)); break;
                case "Record": Select(false, areaSelected: PrepareRecording, video: true); break;
                case "RecordFullscreen":
                    if (!Overlay.Active) PrepareRecording(Screen.FromPoint(Cursor.Position).Bounds, IntPtr.Zero, true);
                    break;
                case "RecordWindow":
                    if (!Overlay.Active) PrepareRecording(Rectangle.Empty, Native.GetForegroundWindow(), true);
                    break;
            }
        }

        void PrepareRecording(Rectangle area, IntPtr window) => PrepareRecording(area, window, false);

        void PrepareRecording(Rectangle area, IntPtr window, bool start)
        {
            if (quitting || recording != null) return;
            // A snapped window may have moved or closed since the selection overlay opened.
            if ((window != IntPtr.Zero || area.IsEmpty) && !RecordingTarget.TryArea(window, out area))
            {
                Toast.Show(L.T("Select a visible window to record."), 4000);
                return;
            }
            var size = ScreenRecording.FrameSize(area);
            if (area.Width < 64 || area.Height < 64)
            {
                Toast.Show(L.T("Select an area at least 64 × 64 pixels."), 4000);
                return;
            }
            if (size.Width > 4096 || size.Height > 4096 || size.Width * size.Height > 4096 * 2304)
            {
                Toast.Show(L.T("This area is too large to record. Select a smaller area."), 4000);
                return;
            }
            Toast.Dismiss();
            var bar = new RecordingBar(area) { Window = window, StartOnShow = start };
            bar.FormClosed += delegate { recording = null; };
            recording = bar;
            bar.Show();
        }

        static void Select(bool windowMode, Action<Tuple<Rectangle, Bitmap>> done = null,
            Action<Rectangle, IntPtr> areaSelected = null, Action<Rectangle, IntPtr> recordSelected = null, bool video = false)
        {
            if (Overlay.Active) return;
            var o = new Overlay(windowMode) { Done = done, AreaSelected = areaSelected, RecordSelected = recordSelected, Recording = video };
            Overlay.Active = true;
            o.Show();
        }

        static int pending;
        static void Later(int ms, Action a)
        {
            pending++;
            var t = new System.Windows.Forms.Timer { Interval = ms };
            t.Tick += delegate { t.Stop(); t.Dispose(); pending--; a(); };
            t.Start();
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
            var plan = Settings.Current.AfterCapture(action);
            if (!plan.Copy) Sounds.Play(Sounds.Kind.Screenshot);
            if (plan.Copy || plan.Save)
            {
                var result = await ImageOutput.AutomaticAsync(b, plan.Save, plan.Copy);
                if (result.SaveError != null || result.CopyError != null)
                {
                    ShowCapture(b, plan.View);
                    bool both = result.SaveError != null && result.CopyError != null;
                    string message;
                    if (both) message = L.T("Save and copy failed");
                    else if (result.SaveError != null)
                        message = plan.Copy ? L.T("Copied to clipboard, but saving failed.") : L.T("Save failed");
                    else message = plan.Save ? L.T("Saved, but copying failed.") : L.T("Copy failed");
                    if (both) Log.Error("Copy", result.CopyError);
                    Toast.Error(message, result.SaveError != null ? "Save" : "Copy", result.SaveError ?? result.CopyError);
                    return;
                }
                if (plan.View == "none")
                {
                    b.Dispose();
                    Toast.Show(plan.Save && plan.Copy ? L.T("Saved and copied to clipboard") :
                        plan.Copy ? L.T("Copied to clipboard") : L.T("Saved: ") + System.IO.Path.GetFileName(result.Path));
                    return;
                }
            }
            ShowCapture(b, plan.View);
        }

        static void ShowCapture(Bitmap b, string view)
        {
            if (view == "editor") new Editor(b).Show();
            else new FloatingPreview(b).Show();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && Instance == this)
            {
                Instance = null;
                idle.Dispose();
                recording?.Dispose();
                SuspendHotkeys();
                KeyHook.Uninstall();
                hotkeys.DestroyHandle();
                sink.Dispose();
                menu?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
