using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Glint
{
    // Run with dotnet build -c Checks, then bin/Checks/net48/Glint.Checks.exe.
    static partial class Regression
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
            Console.WriteLine("PASS " + name);
        }

        static Color Row(int i) { return Color.FromArgb(unchecked(i * 7919) | unchecked((int)0xff000000)); }
        static Bitmap Frame(int offset, bool dynamic = false)
        {
            var b = new Bitmap(100, 400);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.Gray);
                for (int y = 0; y < 330; y++)
                    using (var pen = new Pen(Row(offset + y))) g.DrawLine(pen, 0, y + 40, 99, y + 40);
                if (dynamic) g.FillRectangle(Brushes.Red, 20, 120, 10, 20);
            }
            return b;
        }

        static Bitmap TextFrame(Bitmap page, int start)
        {
            var b = new Bitmap(600, 400);
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.Gray);
                g.DrawImage(page, new Rectangle(0, 40, 600, 330), new Rectangle(0, start, 600, 330), GraphicsUnit.Pixel);
            }
            return b;
        }

        static Bitmap SidebarFrame(int offset, int tick)
        {
            var b = Frame(offset);
            using (var g = Graphics.FromImage(b))
            using (var brush = new SolidBrush(Row(tick)))
                g.FillRectangle(brush, 10, 0, 19, b.Height);
            return b;
        }

        static void StickyPanels()
        {
            using (var st = new Stitcher())
            {
                for (int i = 0; i < 5; i++)
                {
                    var frame = Frame(i * 120);
                    using (var g = Graphics.FromImage(frame))
                    {
                        g.FillRectangle(Brushes.White, 0, 0, 24, 400);
                        g.FillRectangle(Brushes.Black, 76, 0, 24, 400);
                        for (int y = 10; y < 400; y += 6)
                        using (var pen = new Pen(Row(y)))
                        {
                            g.DrawLine(pen, 1, y + (i == 0 ? 30 : 0), 22, y + (i == 0 ? 30 : 0));
                            g.DrawLine(pen, 77, y, 98, y);
                        }
                    }
                    if (!st.Add(frame)) throw new Exception("Sticky panels " + i);
                }
                using (var image = st.Result())
                {
                    for (int y = 0; y < image.Height; y++)
                    {
                        int left = y - 30;
                        var a = left >= 10 && left < 400 && (left - 10) % 6 == 0 ? Row(left) : Color.White;
                        var b = y >= 10 && y < 400 && (y - 10) % 6 == 0 ? Row(y) : Color.Black;
                        if (image.GetPixel(10, y).ToArgb() != a.ToArgb() || image.GetPixel(90, y).ToArgb() != b.ToArgb())
                            throw new Exception("Panel row " + y);
                        if (y >= 40 && y < image.Height - 30 && image.GetPixel(24, y).ToArgb() != Row(y - 40).ToArgb())
                            throw new Exception("Content clipped at " + y);
                    }
                    Check(image.Height == 880, "Fixed and sticky panels appear once on both sides");
                }
            }
        }

        static void DynamicPage()
        {
            using (var st = new Stitcher())
            {
                st.Add(SidebarFrame(0, 0));
                for (int i = 1; i <= 126; i++)
                    if (!st.Add(SidebarFrame(i * 120, i))) throw new Exception("Changing sidebar at frame " + i);
                Check(st.Add(SidebarFrame(15129, 127)), "Nine-pixel final scroll with a changing sidebar");
                Check(st.TryAdd(SidebarFrame(15129, 128)) == Stitcher.Match.Unchanged, "Sidebar keeps changing at the bottom");
                using (var result = st.Result())
                {
                    Check(result.Height == 15529, "Full page with changing sidebar");
                    for (int y = 40; y < result.Height - 30; y++)
                        if (result.GetPixel(50, y).ToArgb() != Row(y - 40).ToArgb()) throw new Exception("Sidebar seam " + y);
                }
            }
        }

        static void TextPage()
        {
            using (var page = new Bitmap(600, 3000))
            using (var st = new Stitcher())
            {
                using (var g = Graphics.FromImage(page))
                using (var font = new Font("Consolas", 12))
                {
                    g.Clear(Color.White);
                    for (int y = 0; y < 3000; y += 37)
                        g.DrawString("Search result " + y, font, Brushes.Black, 70, y);
                }
                for (int i = 0; i <= 20; i++)
                    if (!st.Add(TextFrame(page, i * 120))) throw new Exception("Text frame " + i);
                Check(st.Add(TextFrame(page, 2413)), "Short final scroll");
                using (var res = st.Result())
                {
                    Check(res.Height == 2813, "Repeated text blocks");
                    for (int y = 0; y < 2743; y++)
                        for (int x = 70; x < 280; x += 3)
                            if (res.GetPixel(x, y + 40) != page.GetPixel(x, y)) throw new Exception("Text seam " + y);
                    Console.WriteLine("PASS text rows and whitespace");
                }
                using (var results = new Stitcher())
                {
                    for (int i = 0; i <= 20; i++)
                    {
                        var frame = TextFrame(page, i * 120);
                        using (var g = Graphics.FromImage(frame))
                        using (var hover = new SolidBrush(Color.FromArgb(32, Color.Blue)))
                        {
                            g.FillRectangle(hover, 60, 170, 480, 52);
                            g.FillRectangle(i % 2 == 0 ? Brushes.Red : Brushes.Blue, 480, 0, 40, 400);
                        }
                        if (!results.Add(frame) || results.Height != 400 + i * 120)
                            throw new Exception("Highlighted search result " + i + " at " + results.Height);
                    }
                    Console.WriteLine("PASS search results with a hover highlight and changing sidebar");
                }
            }
        }

        static void PumpUntil(Func<bool> ready)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!ready())
            {
                if (watch.ElapsedMilliseconds > 4000) throw new Exception("UI action timed out");
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
        }

        static void DownloadFeedback(string dir, Func<string, Dictionary<string, string>> local)
        {
            using (var picker = new LanguagePicker("en"))
            using (var popup = picker.CreatePopup())
            {
                int attempts = 0, failures = 0;
                string picked = null;
                picker.Failed = ex => failures++;
                picker.Pick = code => picked = code;
                picker.Download = code =>
                {
                    attempts++;
                    if (attempts == 1) return Task.FromException(new IOException("Offline"));
                    return Task.Run(() => LanguagePacks.Install(code, dir, local));
                };
                var row = (ToolStripMenuItem)popup.Items["de"];
                popup.Show(new Point(-10000, -10000));
                row.PerformClick();
                row.PerformClick();
                Check(popup.Visible && attempts == 1 && row.AccessibleName.Contains("Downloading"), "Busy menu blocks duplicate requests");
                PumpUntil(() => failures == 1);
                Check(popup.Visible && picked == null, "Retry without closing on error");
                row.PerformClick();
                PumpUntil(() => row.Checked);
                Check(popup.Visible && picked == null && !((ToolStripMenuItem)popup.Items[1]).Checked, "Success before switching");
                PumpUntil(() => picked != null);
                Check(!popup.Visible && picked == "de" && attempts == 2, "Switch after feedback");
                File.Delete(Path.Combine(dir, "de.json"));
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            Program.Initialize();
            return RunChecks(args);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int RunChecks(string[] args)
        {
            if (args.Length != 0) return VerifyRelease(args);
            // Use the tray app's message loop so async continuations run on the UI thread.
            int result = 0;
            using (var context = new ApplicationContext())
            {
                void RunOnIdle(object sender, EventArgs e)
                {
                    Application.Idle -= RunOnIdle;
                    try { Run(); }
                    catch (Exception ex) { Console.Error.WriteLine(ex); result = 1; }
                    finally { context.ExitThread(); }
                }
                Application.Idle += RunOnIdle;
                Application.Run(context);
            }
            return result;
        }

        static void AreaShortcuts()
        {
            var original = Settings.Current;
            string file = Path.GetTempFileName();
            Settings.FileOverride = file;
            try
            {
                File.WriteAllText(file, "hotkey.Area=Ctrl+Shift+A");
                Settings.Current = new Settings();
                Settings.Load();
                var s = Settings.Current;
                Check(s.Hotkeys["Area"] == "Ctrl+Shift+A" && s.Hotkeys["AreaCopy"] == "" &&
                    s.Hotkeys["AreaEditor"] == "", "Keep existing area key and leave direct actions unassigned");
                s.Hotkeys["AreaCopy"] = "PrintScreen";
                s.Hotkeys["AreaEditor"] = "Shift+PrintScreen";
                s.Save();
                Settings.Current = new Settings();
                Settings.Load();
                s = Settings.Current;
                Check(s.Hotkeys["Area"] == "Ctrl+Shift+A" && s.Hotkeys["AreaCopy"] == "PrintScreen" &&
                    s.Hotkeys["AreaEditor"] == "Shift+PrintScreen", "Save three independent area shortcuts");
                File.WriteAllText(file, "after=copy");
                Settings.Current = s = new Settings();
                Settings.Load();
                Check(s.AfterCapture(null) == ("none", false, true), "Keep clipboard-only capture on upgrade");
                foreach (string mode in new[] { "none", "editor", "thumbnail" })
                foreach (bool save in new[] { false, true })
                foreach (bool copy in new[] { false, true })
                {
                    s.After = mode;
                    s.AutoSave = save;
                    s.AutoCopy = copy;
                    var view = mode == "none" && !save && !copy ? "thumbnail" : mode;
                    Check(s.AfterCapture("AreaCopy") == ("none", false, true) &&
                        s.AfterCapture("AreaEditor") == ("editor", false, false) &&
                        s.AfterCapture("Area") == (view, save, copy) && s.AfterCapture(null) == (view, save, copy) &&
                        s.After == mode, $"Direct shortcuts override {mode}, save={save}, copy={copy}");
                }
                s.Save();
                Settings.Current = new Settings();
                Settings.Load();
                Check(Settings.Current.AfterCapture(null) == ("thumbnail", true, true), "Remember both automatic actions");
            }
            finally
            {
                Settings.Current = original;
                Settings.FileOverride = null;
                File.Delete(file);
            }
        }

        static UpdateRelease LocalRelease(byte[] bytes, string tag)
        {
            using (var stream = new MemoryStream(bytes)) return LocalRelease(UpdateRelease.ComputeDigest(stream), tag);
        }

        static void RejectUpdate(string path, UpdateRelease release, byte[] bytes, string test)
        {
            try
            {
                new UpdateFile(path, release).Apply(bytes, () => { throw new Exception("Offered invalid update"); });
                throw new Exception("Accepted invalid update");
            }
            catch (InvalidDataException) { }
            Check(File.ReadAllText(path) == "original" && Directory.GetFiles(Path.GetDirectoryName(path), "*.tmp").Length == 0, test);
        }

        static void Updates()
        {
            string dir = Path.Combine(Path.GetTempPath(), "Glint portable " + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, "My Glint.exe");
            try
            {
                File.WriteAllText(target, "original");
                byte[] sample = { 1, 2 };
                var release = LocalRelease(sample, "v1.3.1");
                Check(release.Newer && !LocalRelease(sample, "v1.3.0").Newer, "Stable version comparison");
                RejectUpdate(target, release, new byte[] { 1 }, "Reject damaged update before confirmation");
                try
                {
                    LocalRelease(sample, "v1.3.2/other");
                    throw new Exception("Untrusted release path accepted");
                }
                catch (InvalidDataException) { }
                File.SetAttributes(target, FileAttributes.ReadOnly);
                try
                {
                    new UpdateFile(target, release).Apply(sample, () => true);
                    throw new Exception("Replaced read-only executable");
                }
                catch (UnauthorizedAccessException) { Check(File.ReadAllText(target) == "original", "Read-only portable fallback"); }
                finally { File.SetAttributes(target, FileAttributes.Normal); }

                var fixture = Environment.GetEnvironmentVariable("GLINT_CHECK_SIGNED_EXE");
                if (!string.IsNullOrEmpty(fixture))
                {
                    var bytes = File.ReadAllBytes(fixture);
                    var tag = "v" + System.Diagnostics.FileVersionInfo.GetVersionInfo(fixture).ProductVersion.Split('+')[0];
                    release = LocalRelease(bytes, tag);
                    var changed = (byte[])bytes.Clone();
                    changed[8192] ^= 1;
                    RejectUpdate(target, LocalRelease(changed, tag), changed, "Reject changed binary even with matching download digest");
                    RejectUpdate(target, LocalRelease(bytes, "v99.1.1"), bytes, "Reject wrong version");
                    var update = new UpdateFile(target, release);
                    Check(!update.Apply(bytes, () => false) && Directory.GetFiles(dir).Length == 1 &&
                        File.ReadAllText(target) == "original", "Later keeps original and removes staged file");
                    try
                    {
                        update.Apply(bytes, () =>
                        {
                            File.WriteAllBytes(Directory.GetFiles(dir, "*.tmp")[0], changed);
                            return true;
                        });
                        throw new Exception("Staged file changed while waiting for confirmation");
                    }
                    catch (InvalidDataException)
                    {
                        Check(File.ReadAllText(target) == "original" && Directory.GetFiles(dir).Length == 1,
                            "Recheck staged file after confirmation");
                    }
                    File.WriteAllText(target + ".previous", "unrelated");
                    Check(update.Apply(bytes, () => true) && File.ReadAllText(update.Backup) == "original" &&
                        File.ReadAllText(target + ".previous") == "unrelated", "Keep unrelated file beside renamed portable executable");
                    release.VerifyFile(target);
                    File.WriteAllText(target, "broken update");
                    File.WriteAllText(update.Backup, "broken backup");
                    Exception failure = null;
                    update.Restart(ex => failure = ex);
                    Check(failure is AggregateException && File.ReadAllText(target) == "broken update" &&
                        Directory.GetFiles(dir, "*.tmp").Length == 0, "Never restore a modified backup");
                }
                if (Environment.GetEnvironmentVariable("GLINT_CHECK_UPDATES") != "1") return;
                foreach (string channel in new[] { "stable", "nightly" })
                {
                    var info = UpdateRelease.Fetch(channel == "nightly", new Version(1, 0, 0), "");
                    var bytes = info.Download();
                    var old = File.ReadAllBytes(target);
                    var update = new UpdateFile(target, info);
                    update.Apply(bytes, () => true);
                    info.VerifyFile(target);
                    Check(System.Linq.Enumerable.SequenceEqual(old, File.ReadAllBytes(update.Backup)), "Verified update and backup " + info.Label);
                }
            }
            finally { Directory.Delete(dir, true); }
        }

        static void Uploads()
        {
            using (var stream = new MemoryStream(new byte[8193]))
            {
                Check(stream.ReadLimited(8193).Length == 8193, "Response at size limit");
                stream.Position = 0;
                try { stream.ReadLimited(8192); throw new Exception("Oversized response accepted"); }
                catch (InvalidDataException) { Check(stream.CanRead, "Oversized response rejected without closing caller's stream"); }
            }
            var unsaved = new Destination { Token = "test-key-123" };
            Check(Log.Scrub(unsaved.Token, unsaved) == "***" && Log.Scrub(unsaved.Token) == unsaved.Token,
                "Redact credentials only for the current upload test");

            // Optional loopback server. POST /api/upload and / both return
            // {"files":[{"url":"https://example.test/image.png"}],"url":"https://example.test/image.png","delete":"delete-only"}.
            if (!ushort.TryParse(Environment.GetEnvironmentVariable("GLINT_CHECK_UPLOAD_PORT"), out var port)) return;
            string folder = Log.Folder;
            Log.Folder = Path.Combine(Path.GetTempPath(), "Glint test " + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string type in new[] { "zipline", "custom" })
                {
                    var target = new Destination { Type = type, Url = "http://127.0.0.1:" + port, DeleteUrl = "{json:delete}" };
                    using (var editor = DestinationEditor.Open(target))
                    {
                        editor.Show();
                        editor.TestStart();
                        PumpUntil(() => !editor.Testing);
                        Check(editor.Status.Contains("https://example.test/image.png") && target.Name == "" &&
                            editor.Status.Contains("delete-only") == (type == "custom"), "Test without saving " + type);
                        editor.TestSave();
                        Check(target.Name == target.TypeName && editor.DialogResult == DialogResult.OK, "Save " + type);
                    }
                }
                Check(!File.ReadAllText(Log.FilePath).Contains("delete-only"), "Keep deletion links out of logs");
            }
            finally
            {
                if (Directory.Exists(Log.Folder)) Directory.Delete(Log.Folder, true);
                Log.Folder = folder;
            }
        }

        static void Run()
        {
            AreaShortcuts();
            TemporaryFileChecks();
            CaptureChecks();
            RecordingChecks();
            Updates();
            UploadChecks();
            OutputChecks();
            Uploads();
            var originals = File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "lucide.paths"));
            Check(originals.Length == IconData.Paths.Count, "All vector icons present");
            foreach (var line in originals)
            {
                int split = line.IndexOf(' ');
                if (IconData.Paths[line.Substring(0, split)] != line.Substring(split + 1))
                    throw new Exception("Icon changed: " + line.Substring(0, split));
            }
            using (var icon = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(icon))
            {
                foreach (var name in IconData.Paths.Keys)
                    Icons.DrawLucide(g, name, 16, 16, 24, 1.5f, Color.White);
                Check(IconData.Paths.Count > 0, "Embedded icon paths render");
            }
            TextPage();
            DynamicPage();
            StickyPanels();
            using (var st = new Stitcher())
            {
                st.Add(Frame(0));
                for (int i = 1; i <= 130; i++)
                    if (!st.Add(Frame(i * 120))) throw new Exception("Long page " + i);
                Check(st.TryAdd(Frame(15600)) == Stitcher.Match.Unchanged, "End of page");
                using (var res = st.Result())
                {
                    Check(res.Height == 16000, "16k capture");
                    for (int y = 0; y < res.Height; y++)
                    {
                        var expected = y < 40 || y >= res.Height - 30 ? Color.Gray : Row(y - 40);
                        if (res.GetPixel(50, y).ToArgb() != expected.ToArgb()) throw new Exception("Seam " + y);
                    }
                    Console.WriteLine("PASS all rows including fixed header and footer");
                }
            }
            using (var st = new Stitcher())
            {
                st.Add(Frame(0));
                int wheels = 0, grabs = 0;
                bool failed = ScrollCapture.Advance(st, 20000,
                    () => ++grabs == 1 ? Frame(900) : Frame(120, true),
                    () => wheels++, ms => Task.FromResult(false)).GetAwaiter().GetResult();
                Check(!failed && wheels == 3 && grabs == 10, "Retry before advancing, dynamic content and bounded stop");
                using (var res = st.Result()) Check(res.Height == 520, "Recovered height");
                wheels = 0;
                failed = ScrollCapture.Advance(st, 20000, () => Frame(900), () => wheels++,
                    ms => Task.FromResult(false)).GetAwaiter().GetResult();
                Check(failed && wheels == 1, "No blind scrolling on mismatch");
                Check(!ScrollCapture.Advance(st, 20000, () => { throw new Exception(); }, () => {}, ms => Task.FromResult(true)).Result, "Esc");
            }

            var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "fr.json");
            try
            {
                var fr = new CultureInfo("fr-FR");
                L.Load("auto", new CultureInfo("ru-RU"), dir);
                Check(L.Code == "en" && L.T("Language") == "Language", "English without installed packs");
                Check(L.NeedsDownload("de") && L.NeedsDownload("ru") && !L.NeedsDownload("en"), "Offline catalog");
                float scale = Ui.F;
                foreach (float factor in new[] { 1f, 1.35f, 1.5f })
                {
                    Ui.F = factor;
                    using (var picker = new LanguagePicker("auto"))
                    using (var popup = picker.CreatePopup())
                    {
                        popup.PerformLayout();
                        popup.Size = popup.GetPreferredSize(Size.Empty);
                        using (var frame = new Bitmap(popup.Width, popup.Height))
                        {
                            popup.DrawToBitmap(frame, popup.ClientRectangle);
                            Check(frame.GetPixel(frame.Width / 2, popup.Items[0].Bounds.Top + Ui.S(16)).ToArgb() == Ui.Well.ToArgb()
                                && frame.GetPixel(frame.Width / 2, popup.Items[1].Bounds.Top + Ui.S(16)).ToArgb() == Segmented.Track.ToArgb(),
                                "Language menu matches channel colors at " + factor);
                            int radius = (Ui.S(Ui.ControlRadius) + 1) / 2;
                            bool continuous = popup.Region != null && !popup.Region.IsVisible(0, 0);
                            for (int corner = 0; corner < 4; corner++)
                            for (int y = 0; y <= radius; y++)
                            {
                                int peak = 0;
                                for (int x = 0; x <= radius; x++)
                                {
                                    int px = (corner & 1) == 0 ? x : frame.Width - 1 - x;
                                    int py = (corner & 2) == 0 ? y : frame.Height - 1 - y;
                                    bool visible = popup.Region.IsVisible(px, py);
                                    continuous &= visible == popup.Region.IsVisible(x, y);
                                    if (visible) peak = Math.Max(peak, frame.GetPixel(px, py).R);
                                }
                                continuous &= peak > Ui.Card.R + 8;
                            }
                            Check(continuous, "Continuous language menu corners at " + factor);
                        }
                        Check(!popup.DropShadowEnabled && popup.Width == picker.Width && popup.Items.Count == L.Names.Count &&
                            popup.Items[0].Width == picker.Width && popup.Items[0].Height == Ui.S(32),
                            "Language menu layout at " + factor);
                    }
                }
                Ui.F = scale;
                Dictionary<string, string> Local(string tag)
                {
                    using (var input = File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "languages", tag + ".json")))
                        return LanguagePacks.Read(input);
                }
                if (Environment.GetEnvironmentVariable("GLINT_CHECK_POPUP") == "1") DownloadFeedback(dir, Local);
                var keys = Local("en");
                foreach (var tag in new[] { "de", "ru" })
                {
                    var translations = Local(tag);
                    Check(translations.Count == keys.Count && System.Linq.Enumerable.All(keys.Keys, translations.ContainsKey),
                        "Complete language pack: " + tag);
                }
                LanguagePacks.Install("ru", dir, Local);
                Check(!File.Exists(Path.Combine(dir, "de.json")), "Only selected pack installed");
                L.Load("auto", new CultureInfo("ru-RU"), dir);
                Check(L.T("Language") == "Язык" && !L.NeedsDownload("ru"), "Offline Russian");
                try { LanguagePacks.Install("ru", dir, tag => LanguagePacks.Read(new MemoryStream(new byte[524289]))); throw new Exception("Size limit"); }
                catch (InvalidDataException) { }
                try { LanguagePacks.Install("ru", dir, tag => LanguagePacks.Read(new MemoryStream(new byte[] { 123 }))); throw new Exception("Malformed download"); }
                catch (InvalidDataException) { }
                L.Load("ru", fr, dir);
                Check(L.T("Language") == "Язык", "Failed download preserves installed pack");
                try { LanguagePacks.Install("../de", dir, Local); throw new Exception("Bad tag accepted"); }
                catch (ArgumentException) { }
                LanguagePacks.Install("de", dir, Local);
                L.Load("de", fr, dir);
                Check(L.T("Images") == "Bilder" && string.Format(L.T("OCR error: {0}"), 17) == "OCR-Fehler: 17",
                    "Localized image dialog and OCR error");
                Check(L.T("Language") == "Sprache" && Settings.Pretty("Ctrl+Shift+D2") == "Strg+Umschalt+2", "Downloaded German");
                var oldPack = Local("de");
                oldPack.Remove("Save automatically");
                oldPack["Preview"] = "Eigene Vorschau";
                File.Delete(Path.Combine(dir, "de.json"));
                LanguagePacks.Install("de", dir, _ => oldPack);
                L.Load("de", fr, dir);
                Check(L.NeedsDownload("de") && L.T("Preview") == "Eigene Vorschau", "Offer refresh for incomplete active pack");
                using (var picker = new LanguagePicker("de"))
                using (var popup = picker.CreatePopup())
                {
                    bool refreshed = false;
                    picker.Download = code => Task.Run(() => LanguagePacks.Install(code, dir, Local));
                    picker.Pick = code => { L.Load(code, fr, dir); refreshed = true; };
                    popup.Items["de"].PerformClick();
                    PumpUntil(() => refreshed);
                    Check(!L.NeedsDownload("de") && L.T("Save automatically") == "Automatisch speichern" &&
                        L.T("Preview") == "Eigene Vorschau", "Refresh selected language without losing custom translations");
                }
                LanguagePacks.Install("de", dir, Local);
                File.WriteAllText(file, "{\"Language\":\"Langue\",\"Removed from “{0}”\":\"{999}\"}");
                L.Load("auto", fr, dir);
                Check(L.T("Language") == "Langue" && L.T("General") == "General", "Parent language and missing keys");
                Check(L.T("Removed from “{0}”") == "Removed from “{0}”", "Invalid format tokens");
                var page = new SettingsPage("Scrolling", new Size(480, 300));
                using (var viewport = new SettingsViewport(page))
                {
                    viewport.Size = page.Size;
                    for (int i = 0; i < 20; i++) page.AddRow("Row");
                    viewport.CreateControl();
                    viewport.Fit();
                    var bar = viewport.Controls[0];
                    Check(bar.Visible && page.Width == viewport.Width && bar.Left >= page.Width - Ui.S(Ui.Pad) && bar.Right < page.Width, "Scrollbar stays inside padding");
                    using (var pixels = new Bitmap(bar.Width, bar.Height))
                    {
                        bar.DrawToBitmap(pixels, bar.ClientRectangle);
                        Check(pixels.GetPixel(0, 20).ToArgb() == Ui.Bg.ToArgb() &&
                            pixels.GetPixel(bar.Width / 2, 20).ToArgb() == Ui.Well.ToArgb(), "Scrollbar colors");
                    }
                    var scroll = (ScrollableControl)page.Parent;
                    scroll.AutoScrollPosition = new Point(0, 120);
                    Check(page.Top == -120 && !scroll.HorizontalScroll.Visible, "Vertical scrolling");
                    viewport.Height = page.Height + 50;
                    viewport.Fit();
                    Check(!bar.Visible && page.Top == 0 && page.Width == viewport.Width, "Scrollbar hides after resizing");
                }
                SettingsForm.NoSave = true;
                SettingsChecks();
                using (var form = new SettingsForm())
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-10000, -10000);
                    form.Show();
                    var previous = (SettingsViewport)form.Controls[0];
                    bool gap = false;
                    previous.VisibleChanged += delegate
                    {
                        if (!previous.Visible && !form.Controls[0].Visible) gap = true;
                    };
                    foreach (int index in new[] { 1, 8, 2, 0, 9, 3, 7, 4, 5, 6 })
                    {
                        form.SelectPage(index);
                        form.Update();
                        int visible = 0;
                        foreach (Control host in form.Controls) if (host.Visible) visible++;
                        if (visible != 1 || !form.Controls[0].Visible) throw new Exception("Settings page visibility");
                    }
                    Check(!gap && !previous.Visible, "Settings switch without an empty viewport");
                    L.Load("ru", fr, dir);
                    form.Relocalize();
                    Check(form.Text == "Настройки Glint", "Rebuild settings in Russian");
                }
                File.WriteAllText(file, "{bad");
                L.Load("fr", fr, dir);
                Check(L.T("Language") == "Language", "Malformed pack");
                L.Load("de", fr, dir);
                Check(L.T("Language") == "Sprache", "Explicit language");
                CheckLanguageUpdates(dir, Local);
            }
            finally
            {
                File.Delete(file);
                File.Delete(Path.Combine(dir, "de.json"));
                File.Delete(Path.Combine(dir, "ru.json"));
                File.Delete(Path.Combine(dir, "de.base"));
                File.Delete(Path.Combine(dir, "ru.base"));
                Directory.Delete(dir);
            }
        }

        static void CheckLanguageUpdates(string dir, Func<string, Dictionary<string, string>> local)
        {
            string first = new string('a', 40), second = new string('b', 40);
            string german = Path.Combine(dir, "de.json");
            string russian = Path.Combine(dir, "ru.json");
            File.Delete(russian);
            int calls = 0;
            Dictionary<string, string> Fetch(string tag)
            {
                calls++;
                var pack = local(tag);
                if (tag == "de") pack["Language"] = "Anzeigesprache";
                return pack;
            }
            LanguagePacks.UpdateInstalled(dir, first, local);
            LanguagePacks.UpdateInstalled(dir, first, Fetch);
            Check(calls == 0 && !File.Exists(russian), "Skip absent packs and already synced builds");
            LanguagePacks.Install("ru", dir, local, first);
            var before = File.ReadAllText(russian);
            var folder = Log.Folder;
            try
            {
                Log.Folder = dir;
                var updated = LanguagePacks.UpdateInstalled(dir, second, tag =>
                    tag == "ru" ? throw new IOException("Offline") : Fetch(tag));
                Check(updated.Count == 1 && updated.Contains("de") && File.ReadAllText(russian) == before,
                    "A failed language update keeps the old file and does not block other packs");
            }
            finally { File.Delete(Log.FilePath); Log.Folder = folder; }
            using (var stream = File.OpenRead(german))
            {
                var pack = LanguagePacks.Read(stream);
                Check(pack["Language"] == "Anzeigesprache" && pack["Preview"] == "Eigene Vorschau",
                    "Refresh official translations and keep local wording");
            }
            var retry = LanguagePacks.UpdateInstalled(dir, second, Fetch);
            Check(calls == 2 && retry.Count == 1 && retry.Contains("ru"), "Retry only the failed inactive language");
            if (Environment.GetEnvironmentVariable("GLINT_CHECK_LANGUAGES") == "1")
            {
                File.WriteAllText(german, "{\"Preview\":\"Eigene Vorschau\"}");
                File.WriteAllText(russian, "{\"Language\":\"Язык\"}");
                var live = LanguagePacks.UpdateInstalled(dir, LanguagePacks.Revision, LanguagePacks.Fetch);
                Check(live.Contains("de") && live.Contains("ru"), "Download both installed packs for the exact build");
                foreach (string tag in live)
                {
                    using var stream = File.OpenRead(Path.Combine(dir, tag + ".json"));
                    var pack = LanguagePacks.Read(stream);
                    Check(System.Linq.Enumerable.All(local("en").Keys, pack.ContainsKey) && (tag != "de" || pack["Preview"] == "Eigene Vorschau"),
                        "Complete downloaded language update: " + tag);
                }
            }
        }
    }
}
