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
            keys = new Shortcuts(hotkeys.Handle, Run);
            hotkeys.Pressed = keys.Press;
            KeyHook.Install(action => sink.BeginInvoke(action));
            KeyHook.Intercept = key =>
            {
                if (scrolling != null) return key == Keys.Escape ? (Action)scrolling.Stop : null;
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

        bool Busy => Application.OpenForms.Count != 0 || menu?.Visible == true ||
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
            if (command == "open") OpenSettings();
            else if (command == "menu") ShowMenu();
            else if (command == "quit") Quit();
            else if (command == "check" && Settings.Current.AutoUpdate) Updater.Check(false);
            else if (command.StartsWith("file ")) Editor.OpenPath(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(command.Substring(5))));
            else if (command.StartsWith("key ")) Run(command.Substring(4));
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

        protected override void Dispose(bool disposing)
        {
            if (disposing && Instance == this)
            {
                Instance = null;
                idle.Dispose();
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
