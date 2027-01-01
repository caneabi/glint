using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Glint
{
    class SettingsForm : ResizableForm
    {
#if SELFTEST || CHECKS
        public static bool NoSave;
#endif
        const int SideW = 200, TopH = 36;
        static readonly string[] PageIcons = { "sun", "crop", "video", "keyboard", "image", "volume-2", "download", "cloud-upload", "droplet", "info" };
        string[] PageNames;
        readonly List<SettingsPage> pages = new List<SettingsPage>();
        readonly Dictionary<string, KeyRecorder> boxes = new Dictionary<string, KeyRecorder>(), previewBoxes = new Dictionary<string, KeyRecorder>(), panelBoxes = new Dictionary<string, KeyRecorder>();
        readonly Dictionary<KeyRecorder, Destination> destRecorders = new Dictionary<KeyRecorder, Destination>();
        internal Func<string, bool> ShortcutTaken = key => Tray.Instance?.IsTaken(key) == true;
        Rectangle closeRect;
        int current, hoverItem = -1; bool hoverClose;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x02000000; // WS_EX_COMPOSITED buffers the page and its child controls together.
                return cp;
            }
        }

        public SettingsForm()
        {
            Icon = Brand.AppIcon;
            StartPosition = FormStartPosition.CenterScreen; ShowInTaskbar = true; Font = Ui.Font;
            MinimumSize = Ui.S(760, 640);
            FitToScreen(800, 680);
            closeRect = new Rectangle((int)(ClientSize.Width / Ui.F) - 42, 0, 42, TopH - 2);
            BuildPages();
            FormClosing += delegate
            {
                StoreKeys();
#if SELFTEST || CHECKS
                if (NoSave) return;
#endif
                Settings.Current.Save();
            };
        }

        void StoreKeys()
        {
            var s = Settings.Current;
            foreach (var b in boxes) s.Hotkeys[b.Key] = b.Value.Value;
            foreach (var b in previewBoxes) s.PreviewKeys[b.Key] = b.Value.Value;
            foreach (var b in panelBoxes) s.PanelKeys[b.Key] = b.Value.Value;
        }

        public void Relocalize()
        {
            StoreKeys();
            int page = current;
            SuspendLayout();
            foreach (var old in pages) { var host = old.Viewport; Controls.Remove(host); host.Dispose(); }
            pages.Clear(); boxes.Clear(); previewBoxes.Clear(); panelBoxes.Clear();
            BuildPages(page);
            ResumeLayout();
            if (Tray.Instance != null) Tray.Instance.RefreshMenu();
        }

        void BuildPages(int initialPage = 0)
        {
            Text = L.T("Glint settings");
            PageNames = new[] { L.T("General"), L.T("Capture"), L.T("Screen recording"), L.T("Shortcuts"), L.T("Floating window"), L.T("Sounds"), L.T("Output"), L.T("Upload"), L.T("Appearance"), L.T("Info") };
            var s = Settings.Current;
            var size = new Size(ClientSize.Width - Ui.S(SideW), ClientSize.Height - Ui.S(TopH));

            var p = NewPage(L.T("General"), size, L.T("How Glint starts and runs."));
            string selected = s.Language == "auto" ? "auto" : L.Code;
            var lang = new LanguagePicker(selected);
            lang.Failed = ex =>
            {
                Log.Error("Language download", ex);
                if (!IsDisposed) ShowBanner(L.T("Could not download the language pack. Please try again."), 4500, true, null);
            };
            lang.Pick = code =>
            {
                L.Init(code);
                s.Language = code == "auto" ? "auto" : L.Code;
                s.Save();
                BeginInvoke(new Action(Relocalize));
            };
            p.AddRow(L.T("Language"), lang);
            var auto = new Toggle(Installer.Autostart);
            auto.Changed = () =>
            {
                try { Installer.SetAutostart(auto.On); }
                catch (Exception ex) { Toast.Error(L.T("Could not change autostart"), "Autostart", ex); }
            };
            p.AddRow(L.T("Start with Windows"), auto);
            var tray = new Toggle(s.ShowTray);
            tray.Changed = () => { s.ShowTray = tray.On; s.Save(); if (Tray.Instance != null) Tray.Instance.ApplyTrayVisibility(); };
            p.AddRow(L.T("Show tray icon"), tray);
            var startTray = new Toggle(s.StartInTray);
            startTray.Changed = () => { s.StartInTray = startTray.On; s.Save(); };
            p.AddRow(L.T("Stay in tray on start"), startTray);
            var updates = new Toggle(s.AutoUpdate);
            updates.Changed = () => { s.AutoUpdate = updates.On; s.Save(); };
            p.AddRow(L.T("Check for updates automatically"), updates);
            var channel = new Segmented(new[] { "stable", "nightly" }, new[] { "Stable", "Nightly" }, s.UpdateChannel, PickerMenu.ControlWidth);
            channel.Changed = () => { s.UpdateChannel = channel.Value; s.Save(); Invalidate(); };
            p.AddRow(L.T("Update channel"), channel);

            p = NewPage(L.T("Capture"), size, L.T("The direct clipboard and editor shortcuts skip these actions."));
            var after = new Segmented(new[] { "thumbnail", "editor", "none" },
                new[] { L.T("Preview"), L.T("Editor"), L.T("No window") }, s.After, 270);
            var autoSave = new Toggle(s.AutoSave);
            var autoCopy = new Toggle(s.AutoCopy);
            after.Changed = () =>
            {
                if (after.Value == "none" && !s.AutoSave && !s.AutoCopy)
                {
                    after.Index = s.After == "editor" ? 1 : 0;
                    after.Invalidate();
                    ShowBanner(L.T("Turn on automatic saving or copying first."), 3000, false, null);
                    return;
                }
                s.After = after.Value;
                s.Save();
            };
            autoSave.Changed = autoCopy.Changed = () =>
            {
                s.AutoSave = autoSave.On;
                s.AutoCopy = autoCopy.On;
                if (s.After == "none" && !s.AutoSave && !s.AutoCopy)
                {
                    s.After = "thumbnail";
                    after.Index = 0;
                    after.Invalidate();
                }
                s.Save();
            };
            p.AddRow(L.T("After capture"), after);
            p.AddRow(L.T("Save automatically"), autoSave);
            p.AddRow(L.T("Copy to clipboard automatically"), autoCopy);
            p.BeginGroup();
            var snap = new Toggle(s.Snap); snap.Changed = () => s.Snap = snap.On;
            p.AddRow(L.T("Window snap"), snap);
            var freeze = new Toggle(s.Freeze); freeze.Changed = () => s.Freeze = freeze.On;
            p.AddRow(L.T("Freeze screen"), freeze);
            var cross = new Toggle(s.Crosshair); cross.Changed = () => s.Crosshair = cross.On;
            p.AddRow(L.T("Large crosshair"), cross);
            var color = new Segmented(Colors.Formats, new[] { "HEX", "RGB", "HSL", "HSB", "OKLCH" }, s.ColorFormat, 300);
            color.Changed = () => s.ColorFormat = color.Value;
            p.AddRow(L.T("Color format"), color);
            var colorAfter = new Segmented(new[] { "panel", "copy" }, new[] { L.T("Panel"), L.T("Copy only") }, s.ColorAfter, 230);
            colorAfter.Changed = () => s.ColorAfter = colorAfter.Value;
            p.AddRow(L.T("After picking a color"), colorAfter);
            var mode = new Segmented(new[] { "auto", "manual" }, new[] { L.T("Automatic"), L.T("Manual") },
                s.ManualScroll ? "manual" : "auto", 230);
            mode.Changed = () => s.ManualScroll = mode.Value == "manual";
            p.AddRow(L.T("Scrolling capture"), mode);
            string[] heights = { "20000", "50000", "100000", "200000" };
            string nearest = heights.OrderBy(h => Math.Abs(int.Parse(h) - s.MaxScroll)).First();
            var scroll = new Segmented(heights, new[] { "20k", "50k", "100k", "200k" }, nearest, 230);
            scroll.Changed = () => s.MaxScroll = int.Parse(scroll.Value);
            p.AddRow(L.T("Max. scroll height"), scroll);
            p.AddBlock(L.T("Window capture background"), new WindowBgPicker(), 134);

            p = NewPage(L.T("Screen recording"), size, L.T("Right-click the speaker or microphone on the recording bar to switch devices."));
            var fps = new Segmented(new[] { "15", "30" }, new[] { "15 fps", "30 fps" }, s.RecordingFps.ToString(), PickerMenu.ControlWidth);
            fps.Changed = () => s.RecordingFps = int.Parse(fps.Value);
            p.AddRow(L.T("Frame rate"), fps);
            var cursor = new Toggle(s.RecordCursor);
            cursor.Changed = () => s.RecordCursor = cursor.On;
            p.AddRow(L.T("Show cursor in recordings"), cursor);
            p.BeginGroup();
            AddAudioSource(p, true);
            p.BeginGroup();
            AddAudioSource(p, false);

            p = NewPage(L.T("Shortcuts"), size, L.T("Click and press a key. Works everywhere in Windows."));
            foreach (var kv in Settings.Labels)
            {
                if (kv.Key == "RecordFullscreen" || kv.Key == "Window") p.BeginGroup();
                AddRecorder(p, boxes, kv.Key, L.T(kv.Value), s.Hotkeys.ContainsKey(kv.Key) ? s.Hotkeys[kv.Key] : "", true);
            }
            p.BeginGroup();
            foreach (var kv in Settings.PanelLabels) AddRecorder(p, panelBoxes, kv.Key, L.T(kv.Value), s.PanelKeys.ContainsKey(kv.Key) ? s.PanelKeys[kv.Key] : "");

            p = NewPage(L.T("Floating window"), size, L.T("These keys work while a floating window is open."));
            var global = new Toggle(s.GlobalKeys);
            global.Changed = () => { s.GlobalKeys = global.On; s.Save(); };
            p.AddRow(L.T("Also react in other apps"), global);
            var mainScreen = new Toggle(s.PreviewOnMain);
            mainScreen.Changed = () => { s.PreviewOnMain = mainScreen.On; s.Save(); };
            p.AddRow(L.T("Always on main screen"), mainScreen);
            foreach (var kv in Settings.PreviewLabels)
                AddRecorder(p, previewBoxes, kv.Key, L.T(kv.Value), s.PreviewKeys.ContainsKey(kv.Key) ? s.PreviewKeys[kv.Key] : "");

            p = NewPage(L.T("Sounds"), size, L.T("Click the speaker to hear a sound."));
            AddSound(p, L.T("Screenshot"), Sounds.Kind.Screenshot, s.SoundScreenshot, v => s.SoundScreenshot = v);
            AddSound(p, L.T("Upload finished"), Sounds.Kind.Upload, s.SoundUpload, v => s.SoundUpload = v);
            AddSound(p, L.T("Copied"), Sounds.Kind.Copy, s.SoundCopy, v => s.SoundCopy = v);
            p.BeginGroup();
            AddSound(p, L.T("Recording started or resumed"), Sounds.Kind.RecordStart, s.SoundRecordStart, v => s.SoundRecordStart = v);
            AddSound(p, L.T("Recording paused"), Sounds.Kind.RecordPause, s.SoundRecordPause, v => s.SoundRecordPause = v);
            AddSound(p, L.T("Recording stopped"), Sounds.Kind.RecordStop, s.SoundRecordStop, v => s.SoundRecordStop = v);
            p.AddRow(L.T("Recording sound output"), new AudioDevicePicker(AudioDevicePicker.Purpose.RecordingSounds));

            p = NewPage(L.T("Output"), size, L.T("How images are saved and copied."));
            var folder = new PillButton(s.SaveDir, 280);
            folder.Changed = () =>
            {
                using (var d = new FolderBrowserDialog { SelectedPath = s.SaveDir })
                    if (d.ShowDialog(this) == DialogResult.OK) { s.SaveDir = d.SelectedPath; folder.Caption = s.SaveDir; folder.Invalidate(); }
            };
            p.AddStretch(L.T("Save folder"), folder);
            var fmt = new Segmented(new[] { "auto", "png", "jpg", "webp" }, new[] { L.T("Auto"), "PNG", "JPEG", "WebP" }, s.Format, 230);
            p.AddRow(L.T("File format"), fmt);
            var quality = new Slider(10, 100, 5, s.JpegQuality, 230);
            quality.Changed = () => s.JpegQuality = quality.Value;
            p.AddRow(L.T("JPEG quality"), quality);
            quality.Enabled = s.Format == "auto" || s.Format == "jpg"; // auto can pick JPEG
            fmt.Changed = () => { s.Format = fmt.Value; quality.Enabled = fmt.Value == "auto" || fmt.Value == "jpg"; };
            var scale = new Segmented(new[] { "100", "75", "50", "25" }, new[] { "100 %", "75 %", "50 %", "25 %" }, s.OutputScale.ToString(), 230);
            scale.Changed = () => s.OutputScale = int.Parse(scale.Value);
            p.AddRow(L.T("Output size"), scale);
            var link = new Segmented(new[] { "url", "markdown" }, new[] { "URL", "Markdown" }, s.LinkFormat, 230);
            link.Changed = () => s.LinkFormat = link.Value;
            p.AddRow(L.T("Link after upload"), link);
            p.AddBlock(L.T("File name when saving"), new FileNameEditor(s.FileNameSave, false, ".png", v => s.FileNameSave = v), 104);
            p.AddBlock(L.T("File name when uploading"), new FileNameEditor(s.FileNameUpload, true, ".png", v => s.FileNameUpload = v), 104);
            p.AddBlock(L.T("Variables"), new FileNameVars(), 124);

            uploadPage = NewPage(L.T("Upload"), size, L.T("The switch picks the active target, hotkeys upload directly."));
            BuildUploadPage();

            p = NewPage(L.T("Appearance"), size, L.T("How Glint looks."));
            var glass = new Toggle(s.GlassBlur);
            glass.Changed = () => { s.GlassBlur = glass.On; s.Save(); Glass.ApplyBlurSetting(); };
            p.AddRow(L.T("Frosted glass effect"), glass);

            p = NewPage(L.T("Info"), size, L.T("Version, logs and setup."));
            var checkNow = new PillButton(L.T("Check now"), 110);
            checkNow.Changed = () => Updater.Check(true);
            p.AddRow(() => L.T("Version ") + Updater.CurrentText, checkNow);
            var logs = new PillButton(L.T("Open"), 110);
            logs.Changed = Log.Open;
            p.AddRow(L.T("Open logs"), logs);
            var setup = new PillButton(L.T("Open"), 110);
            setup.Changed = () => { Close(); if (Tray.Instance != null) Tray.Instance.RunSetupSoon(); };
            p.AddRow(L.T("Setup"), setup);
            var quit = new PillButton(L.T("Quit…"), 110);
            quit.Changed = () => { Close(); if (Tray.Instance != null) Tray.Instance.Quit(); };
            p.AddRow(L.T("Quit Glint"), quit);

            SelectPage(initialPage);
        }

        SettingsPage uploadPage;

        static void AddAudioSource(SettingsPage page, bool system)
        {
            var s = Settings.Current;
            var toggle = new Toggle(system ? s.RecordSystemAudio : s.RecordMicrophone);
            var volume = new Slider(5, 100, 5, system ? s.SystemAudioLevel : s.MicrophoneLevel, PickerMenu.ControlWidth - 44) { Enabled = toggle.On };
            var picker = new AudioDevicePicker(system);
            volume.Changed = () =>
            {
                if (system) s.SystemAudioLevel = volume.Value;
                else s.MicrophoneLevel = volume.Value;
            };
            toggle.Changed = () =>
            {
                volume.Enabled = toggle.On;
                if (system) s.RecordSystemAudio = toggle.On;
                else s.RecordMicrophone = toggle.On;
            };
            MouseEventHandler choose = (sender, e) => { if (e.Button == MouseButtons.Right) picker.Open(); };
            toggle.MouseUp += choose;
            volume.MouseUp += choose;
            page.AddRow(system ? L.T("System audio") : L.T("Microphone"), volume, toggle);
            page.AddRow(system ? L.T("Output devices") : L.T("Input device"), picker);
        }

        void AddSound(SettingsPage page, string label, Sounds.Kind kind, bool on, Action<bool> set)
        {
            var preview = new IconButton("volume-2", 24);
            preview.Changed = () => Sounds.Preview(kind);
            var toggle = new Toggle(on);
            toggle.Changed = () => { set(toggle.On); Settings.Current.Save(); };
            page.AddRow(label, preview, toggle);
        }

        // Imported settings open in the dialog first, nothing is saved or sent before that.
        Destination ImportShareX(out string notice)
        {
            notice = null;
            using (var dlg = new OpenFileDialog { Filter = "ShareX|*.sxcu;*.json" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return null;
                try
                {
                    var r = ShareXImport.Load(dlg.FileName);
                    var parts = new List<string>();
                    if (!r.ImageCapable) parts.Add(L.T("This file isn't meant for images."));
                    if (r.Unsupported.Count > 0) parts.Add(L.T("Not supported: ") + string.Join(" ", r.Unsupported));
                    notice = parts.Count > 0 ? string.Join(" ", parts) : L.T("Imported. Check the values before saving.");
                    return r.Target;
                }
                catch (Exception ex)
                {
                    Toast.Error(L.T("Could not read the ShareX file"), "ShareX import", ex);
                    return null;
                }
            }
        }

        void BuildUploadPage()
        {
            var s = Settings.Current;
            destRecorders.Clear();
            uploadPage.Reset();
            var active = Uploader.Active;
            foreach (var dest in s.Destinations)
            {
                var d = dest;
                var on = new Toggle(d == active);
                on.Changed = () => { s.ActiveDestination = d.Id; s.Save(); BeginInvoke(new Action(BuildUploadPage)); };
                var rec = new KeyRecorder(d.Hotkey) { Width = Ui.S(118), Height = Ui.S(28) };
                rec.Recorded = () => CheckGlobal(rec);
                rec.Taken = Tray.Instance != null && Tray.Instance.Failed.Contains("upload:" + d.Id);
                destRecorders[rec] = d;
                var edit = new IconButton("pencil", 24);
                edit.Changed = () =>
                {
                    var copy = d.Clone();
                    using (var f = DestinationEditor.Open(copy))
                        if (f.ShowDialog(this) == DialogResult.OK)
                        {
                            foreach (var field in Destination.Fields) d.Set(field, copy.Get(field));
                            s.Save();
                            BeginInvoke(new Action(BuildUploadPage));
                        }
                };
                var del = new IconButton("trash-2", 24);
                del.Changed = () =>
                {
                    if (MessageBox.Show(this, L.T("Remove target “") + d.Name + L.T("” and its credentials? Uploaded files are kept."), "Glint", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    s.Destinations.Remove(d);
                    s.Save();
                    BeginInvoke(new Action(BuildUploadPage));
                };
                uploadPage.AddRow(d.Name + "  ·  " + d.TypeName, rec, edit, del, on);
            }
            var names = new[] { "Zipline", "R2", "S3", "Discord", L.T("Custom"), "ShareX" };
            var types = new[] { "zipline", "r2", "s3", "discord", "custom", "sharex" };
            var pills = new Control[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string type = types[i];
                var pill = new PillButton(names[i], 64);
                pill.Changed = () =>
                {
                    string notice = null;
                    var d = type == "sharex" ? ImportShareX(out notice) : new Destination { Type = type };
                    if (d == null) return;
                    using (var f = DestinationEditor.Open(d))
                    {
                        if (notice != null) f.ShowNotice(notice);
                        if (f.ShowDialog(this) == DialogResult.OK)
                        {
                            s.Destinations.Add(d);
                            if (string.IsNullOrEmpty(s.ActiveDestination)) s.ActiveDestination = d.Id;
                            s.Save();
                            BeginInvoke(new Action(BuildUploadPage));
                        }
                    }
                };
                pills[i] = pill;
            }
            uploadPage.AddRow(L.T("New"), pills);
            uploadPage.Viewport?.Fit();
        }

        SettingsPage NewPage(string title, Size size, string subtitle)
        {
            var p = new SettingsPage(title, size, subtitle);
            var host = new SettingsViewport(p) { Location = new Point(Ui.S(SideW), Ui.S(TopH)), Size = size, Visible = false };
            pages.Add(p); Controls.Add(host);
            return p;
        }

        // Global hotkeys and upload hotkeys share one pool, a key can only do one of them.
        void CheckGlobal(KeyRecorder rec)
        {
            var s = Settings.Current;
            // KeyRecorder keeps Glint's own bindings suspended until this callback returns.
            rec.Taken = rec.Value != "" && ShortcutTaken(rec.Value);
            string moved = null;
            if (rec.Value != "")
            {
                foreach (var kv in boxes)
                    if (kv.Value != rec && kv.Value.Value == rec.Value) { kv.Value.Value = ""; kv.Value.Taken = false; moved = L.T(Settings.Labels[kv.Key]); }
                foreach (var kv in destRecorders)
                    if (kv.Key != rec && kv.Key.Value == rec.Value) { kv.Key.Value = ""; kv.Key.Taken = false; kv.Value.Hotkey = ""; moved = L.T("Upload") + " " + kv.Value.Name; }
            }
            if (destRecorders.TryGetValue(rec, out var destination)) destination.Hotkey = rec.Value;
            StoreKeys();
            s.Save();
            rec.Invalidate();
            if (rec.Taken) ShowBanner(L.T("Windows or another app already uses these keys"), 4000, true, null);
            else if (moved != null) ShowBanner(string.Format(L.T("Removed from “{0}”"), moved), 3000, false, null);
        }

        void AddRecorder(SettingsPage page, Dictionary<string, KeyRecorder> group, string key, string label, string value, bool global = false)
        {
            var rec = new KeyRecorder(value) { Width = Ui.S(170), Height = Ui.S(28) };
            if (global)
            {
                rec.Taken = Tray.Instance != null && Tray.Instance.Failed.Contains(key);
                rec.Recorded = () => CheckGlobal(rec);
                group[key] = rec;
                page.AddRow(label, rec);
                return;
            }
            rec.Recorded = () =>
            {
                // One key, one action per group.
                if (rec.Value == "") return;
                foreach (var other in group.Values) if (other != rec && other.Value == rec.Value) other.Value = "";
            };
            group[key] = rec;
            page.AddRow(label, rec);
        }

        public void SelectPage(int i)
        {
            var next = pages[i].Viewport;
            next.Fit();
            next.BringToFront();
            next.Visible = true;
            if (current != i) pages[current].Viewport.Visible = false;
            current = i;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            closeRect = new Rectangle((int)(ClientSize.Width / Ui.F) - 42, 0, 42, TopH - 2);
            foreach (var p in pages) { p.Viewport.Size = new Size(ClientSize.Width - Ui.S(SideW), ClientSize.Height - Ui.S(TopH)); p.Viewport.Fit(); }
            Invalidate();
        }

        static Point Logical(Point p) { return new Point((int)(p.X / Ui.F), (int)(p.Y / Ui.F)); }

        protected override bool IsControlAt(Point p)
        {
            var l = Logical(p);
            for (int i = 0; i < PageNames.Length; i++) if (ItemRect(i).Contains(l)) return true;
            return closeRect.Contains(l);
        }

        bool IsFooter(int i) { return i == PageNames.Length - 1; }
        Rectangle ItemRect(int i)
        {
            if (IsFooter(i)) return new Rectangle(12, (int)(ClientSize.Height / Ui.F) - 46, SideW - 24, 32);
            return new Rectangle(12, 56 + i * 38, SideW - 24, 34);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Ui.Prepare(g);
            g.ScaleTransform(Ui.F, Ui.F);
            Ui.Hairline(g, SideW - 1, 0, SideW - 1, (int)(ClientSize.Height / Ui.F));
            Brand.DrawMark(g, new Rectangle(22, 19, 16, 16), Ui.Text, Brand.Pixel);
            Ui.Prepare(g);
            Brand.DrawWordmark(g, 45, 22, 9.5f, Ui.Text, Brand.Pixel);
            Ui.Prepare(g);
            var footer = ItemRect(PageNames.Length - 1);
            Ui.Hairline(g, 22, footer.Y - 10, SideW - 22, footer.Y - 10);
            for (int i = 0; i < PageNames.Length; i++)
            {
                var r = ItemRect(i);
                if (i == current) Ui.Pill(g, r, Ui.Card, Ui.ControlRadius);
                else if (i == hoverItem) Ui.Pill(g, r, Ui.Side, Ui.ControlRadius);
                Icons.DrawLucide(g, PageIcons[i], r.X + 20, r.Y + r.Height / 2f, 16, 1.4f, i == current ? Ui.Text : Ui.Dim);
                using (var b = new SolidBrush(i == current ? Ui.Text : Ui.Dim))
                using (var sf = new StringFormat { LineAlignment = StringAlignment.Center })
                {
                    g.DrawString(PageNames[i], Ui.Small, b, new RectangleF(r.X + 36, r.Y, r.Width - 40, r.Height), sf);
                    if (IsFooter(i))
                        using (var v = new SolidBrush(Color.FromArgb(110, 110, 116)))
                            g.DrawString(Updater.CurrentText, Ui.Small, v, new RectangleF(r.X + 36 + g.MeasureString(PageNames[i], Ui.Small).Width + 4, r.Y, r.Width, r.Height), sf);
                }
                if (i == current) using (var b = new SolidBrush(Brand.Pixel)) g.FillRectangle(b, r.Right - 14, r.Y + r.Height / 2 - 3, 6, 6);
            }
            if (hoverClose) using (var b = new SolidBrush(Color.FromArgb(232, 17, 35))) g.FillRectangle(b, closeRect);
            Icons.DrawLucide(g, "x", closeRect.X + closeRect.Width / 2f, closeRect.Height / 2f, 15, 1.3f, hoverClose ? Ui.Text : Ui.Dim);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1;
            var l = Logical(e.Location);
            for (int i = 0; i < PageNames.Length; i++) if (ItemRect(i).Contains(l)) h = i;
            bool c = closeRect.Contains(l);
            Cursor = h >= 0 || c ? Cursors.Hand : Cursors.Default;
            if (h != hoverItem || c != hoverClose) { hoverItem = h; hoverClose = c; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { hoverItem = -1; hoverClose = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            var l = Logical(e.Location);
            if (closeRect.Contains(l)) { Close(); return; }
            for (int i = 0; i < PageNames.Length; i++) if (ItemRect(i).Contains(l)) { SelectPage(i); return; }
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref m, k);
        }
    }
}
