using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Glint
{
    sealed class RecordingBar : LayeredForm
    {
        const int W = 358, H = 46;
        static readonly Font ButtonFont = new Font("Segoe UI Semibold", 13, GraphicsUnit.Pixel);
        static readonly Cursor OpenHand = Hand("grab"), ClosedHand = Hand("grabbing");
        Rectangle area;
        float zoom;
        Bitmap artwork;
        long displayedSecond = -1;
        internal IntPtr Window;
        internal bool StartOnShow;
        readonly Timer timer = new Timer { Interval = 200 };
        readonly Rectangle main = new Rectangle(W - 117, 7, 110, 32);
        readonly Rectangle secondary = new Rectangle(W - 158, 7, 32, 32);
        readonly Rectangle speaker = new Rectangle(120, 7, 32, 32), mic = new Rectangle(156, 7, 32, 32);
        readonly ToolTip hint = new ToolTip { ShowAlways = true };
        PickerMenu devices;
        bool systemAudio, microphone;
        CaptureFrame outline;
        ScreenRecording session;
        Task completion;
        bool saving, dragging, excluded;
        Point offset;
        int hover = -1, pressed;

        public bool Ready => session == null;
        public string Command => Ready ? L.T("Start recording") : L.T("Stop recording");

        public RecordingBar(Rectangle area)
        {
            this.area = area;
            systemAudio = Settings.Current.RecordSystemAudio;
            microphone = Settings.Current.RecordMicrophone;
            Text = L.T("Screen recording");
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            var screen = Screen.FromRectangle(area);
            Fit(screen);
            Location = Place(area, screen.WorkingArea, Size, Px(12));
            timer.Tick += delegate
            {
                if (saving) return;
                if (Window != IntPtr.Zero) UpdateOutline();
                if (session == null) return;
                long second = session.Elapsed.Ticks / TimeSpan.TicksPerSecond;
                if (displayedSecond != second) { displayedSecond = second; Redraw(); }
            };
        }

        bool Uncovered(Rectangle bounds)
        {
            // Walk only the windows above the target. Ignore our controls and click-through edges.
            bool found = false;
            Native.EnumWindows((h, _) =>
            {
                if (h == Window) { found = true; return false; }
                if (h == Handle || !Native.IsShown(h) || (Native.GetWindowLong(h, -20) & 0x20) != 0) return true;
                var other = Native.WindowBounds(h);
                return other.IsEmpty || !other.IntersectsWith(bounds) || Native.IsDesktop(h);
            }, IntPtr.Zero);
            return found;
        }

        void UpdateOutline()
        {
            if (Window != IntPtr.Zero)
            {
                if (!RecordingTarget.TryArea(Window, out var bounds) || !Uncovered(bounds))
                {
                    outline?.Dispose();
                    outline = null;
                    return;
                }
                if (outline != null && area == bounds) return;
                area = bounds;
            }
            outline?.Dispose();
            outline = CaptureFrame.ShowAround(area, Window == IntPtr.Zero ? CaptureFrame.Kind.Area : CaptureFrame.Kind.Window);
            if (session?.Paused == true) outline.SetPaused(true);
        }

        static Cursor Hand(string name)
        {
            int size = SystemInformation.CursorSize.Width;
            using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    float center = size / 2f, width = size * .75f;
                    Ui.Prepare(g);
                    Icons.FillLucide(g, name, center, center, width, .1f, Color.White);
                    Icons.DrawLucide(g, name, center, center, width, size / 24f, Color.Black);
                }
                var handle = Native.CreateHandCursor(bitmap);
                return handle == IntPtr.Zero ? Cursors.Hand : new Cursor(handle);
            }
        }

        void Fit(Screen screen)
        {
            float scale = Math.Max(.9f, .86f * Ui.FactorFor(screen.Bounds.Height, 96 * Ui.MonitorScale(screen)));
            if (zoom == scale) return;
            zoom = scale;
            ClientSize = new Size(Px(W), Px(H));
            artwork?.Dispose();
            artwork = null;
        }

        int Px(float n) => (int)Math.Round(n * zoom);
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x8; return c; }
        }

        internal static Point Place(Rectangle area, Rectangle screen, Size size, int gap)
        {
            int x = area.Left + (area.Width - size.Width) / 2;
            int y = area.Top + (area.Height - size.Height) / 2;
            x = Math.Max(screen.Left, Math.Min(x, screen.Right - size.Width));
            y = Math.Max(screen.Top, Math.Min(y, screen.Bottom - size.Height));
            if (!area.IntersectsWith(screen)) return new Point(x, y);
            if (area.Bottom + gap + size.Height <= screen.Bottom) return new Point(x, area.Bottom + gap);
            if (area.Top - gap - size.Height >= screen.Top) return new Point(x, area.Top - gap - size.Height);
            if (area.Right + gap + size.Width <= screen.Right) return new Point(area.Right + gap, y);
            if (area.Left - gap - size.Width >= screen.Left) return new Point(area.Left - gap - size.Width, y);
            return new Point(x, screen.Top + gap);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            excluded = Window != IntPtr.Zero || Imaging.ExcludeFromCapture(Handle);
            if (!excluded && area.IntersectsWith(Bounds))
            {
                foreach (var screen in Screen.AllScreens)
                {
                    var point = Place(area, screen.WorkingArea, Size, Px(12));
                    var candidate = new Rectangle(point, Size);
                    if (area.IntersectsWith(candidate) || !screen.WorkingArea.Contains(candidate)) continue;
                    Location = point;
                    break;
                }
                if (area.IntersectsWith(Bounds))
                {
                    Toast.Show(L.T("Leave room outside the selection for the recording controls."), 4500);
                    Close();
                    return;
                }
            }
            UpdateOutline();
            if (Window != IntPtr.Zero) { timer.Interval = 100; timer.Start(); }
            Redraw();
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
            if (StartOnShow) Toggle();
        }

        public void Toggle()
        {
            if (IsDisposed || saving) return;
            if (Ready) completion = RecordAsync();
            else StopAsync();
        }

        public Task StopAsync()
        {
            if (Ready) Close();
            else if (!saving)
            {
                saving = true;
                session.Stop();
                Redraw();
            }
            return completion ?? Task.CompletedTask;
        }

        async Task RecordAsync()
        {
            hint.RemoveAll();
            session = new ScreenRecording(area, Settings.Current, systemAudio, microphone, Window);
            hover = -1;
            timer.Start();
            Redraw();
            try
            {
                string path = await session.RunAsync();
                if (path == null && session.WindowLost) Toast.Show(L.T("Select a visible window to record."), 4000);
                if (path != null)
                {
                    if (session.FrameError != null) Log.Error("Recording screen", session.FrameError);
                    if (session.AudioError != null) Log.Error("Recording audio", session.AudioError);
                    string message = session.FrameError != null ? L.T("Screen capture interrupted. Recording saved.") :
                        session.WindowLost ? L.T("Window closed. Recording saved.") :
                        session.AudioError == null ? L.T("Recording saved. Click to open the folder.") :
                        L.T("Audio device disconnected. Recording stopped and saved.");
                    Toast.Action(message, 6000, () =>
                    {
                        try { Process.Start("explorer.exe", "/select,\"" + path + "\"")?.Dispose(); }
                        catch (Exception ex) { Toast.Error(L.T("Could not open folder"), "Show recording", ex); }
                    });
                }
            }
            catch (Exception ex)
            {
                if (ex is WindowCaptureException)
                {
                    Toast.Error(L.T("Window capture unavailable. Check that the window is open and supports capture."), "Recording window", ex);
                    return;
                }
                if (ex is AudioSourceException audio)
                {
                    Toast.Error(audio.Loopback ? L.T("System audio unavailable. Check your output device.") :
                        L.T("Microphone unavailable. Check the device and microphone access."), "Recording audio", ex);
                    return;
                }
                bool missing = ex is DllNotFoundException || ex is EntryPointNotFoundException;
                Toast.Error(missing ? L.T("Screen recording needs Windows Media Foundation.") :
                    L.T("Could not record the screen"), "Screen recording", ex);
            }
            finally
            {
                session = null;
                Close();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!Ready) { e.Cancel = true; StopAsync(); }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                session?.Stop();
                devices?.Close();
                timer.Dispose();
                hint.Dispose();
                artwork?.Dispose();
                outline?.Dispose();
            }
            base.Dispose(disposing);
        }

        int Hit(Point p)
        {
            var q = new Point((int)(p.X / zoom), (int)(p.Y / zoom));
            if (saving) return 0;
            if (speaker.Contains(q)) return 3;
            if (mic.Contains(q)) return 4;
            return main.Contains(q) ? 1 : secondary.Contains(q) ? 2 : 0;
        }

        void UpdateCursor(int hit) => Cursor.Current = dragging ? ClosedHand : hit == 0 ? OpenHand : Cursors.Hand;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x20) // WM_SETCURSOR also runs over an inactive layered window.
            {
                UpdateCursor(Hit(PointToClient(Cursor.Position)));
                m.Result = new IntPtr(1);
                return;
            }
            base.WndProc(ref m);
            if ((m.Msg == 0x7e || m.Msg == 0x2e0) && Visible && !dragging && !IsDisposed)
            {
                var monitor = Screen.FromRectangle(Bounds);
                Fit(monitor);
                if (!monitor.WorkingArea.Contains(Bounds))
                    Location = Place(area, monitor.WorkingArea, Size, Px(12));
                Redraw();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int hit = Hit(e.Location);
            if (e.Button != MouseButtons.Left && !(e.Button == MouseButtons.Right && (hit == 3 || hit == 4))) return;
            hint.RemoveAll();
            hover = pressed = hit;
            dragging = pressed == 0;
            UpdateCursor(hit);
            offset = e.Location;
            Redraw();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging && e.Button == MouseButtons.Left)
            {
                Cursor.Current = ClosedHand;
                var location = Cursor.Position - new Size(offset);
                var monitor = Screen.FromPoint(Cursor.Position);
                var screen = monitor.WorkingArea;
                var previous = zoom;
                Fit(monitor);
                if (previous != zoom)
                {
                    offset = new Point(Px(offset.X / previous), Px(offset.Y / previous));
                    location = Cursor.Position - new Size(offset);
                    Redraw();
                }
                location.X = Math.Max(screen.Left, Math.Min(location.X, screen.Right - Width));
                location.Y = Math.Max(screen.Top, Math.Min(location.Y, screen.Bottom - Height));
                if (excluded || !area.IntersectsWith(new Rectangle(location, Size))) Location = location;
                return;
            }
            int h = Hit(e.Location);
            UpdateCursor(h);
            if (h == hover) return;
            hover = h;
            string label = h == 3 ? L.T("System audio") : h == 4 ? L.T("Microphone") : null;
            hint.SetToolTip(this, label == null || !Ready || devices != null || pressed != 0 ? null :
                label + " · " + L.T("Right-click to choose a device"));
            Redraw();
        }

        protected override void OnMouseLeave(EventArgs e) { hover = -1; hint.RemoveAll(); Redraw(); }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture || (!dragging && pressed == 0)) return;
            dragging = false;
            pressed = 0;
            if (!Disposing && !IsDisposed) UpdateCursor(Hit(PointToClient(Cursor.Position)));
            Redraw();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            int hit = Hit(e.Location);
            if (dragging)
            {
                dragging = false;
                UpdateCursor(hit);
                Redraw();
                return;
            }
            if (e.Button == MouseButtons.Right || (e.Button == MouseButtons.Left && !Ready && (hit == 3 || hit == 4)))
            {
                int buttonDown = pressed;
                pressed = 0;
                if (buttonDown == hit && (hit == 3 || hit == 4))
                {
                    hover = -1;
                    Redraw();
                    devices = AudioDevicePicker.ShowMenu(hit == 3, PointToScreen(e.Location),
                        closed: () => devices = null, nextRecording: !Ready);
                }
                else Redraw();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            int button = pressed;
            pressed = 0;
            if (button != hit) { Redraw(); return; }
            if (button == 3) systemAudio = !systemAudio;
            if (button == 4) microphone = !microphone;
            if (button == 1) { Toggle(); return; }
            if (button == 2)
            {
                if (Ready) { Close(); return; }
                else
                {
                    session.TogglePause();
                    outline?.SetPaused(session.Paused);
                }
            }
            Redraw();
        }

        void DrawAudio(Graphics g, Rectangle rect, string icon, bool on, int button)
        {
            bool hot = hover == button;
            if (hot || on)
                Ui.Pill(g, rect, hot ? (pressed == button ? Ui.Well : Ui.Line) :
                    Color.FromArgb(32, Ui.Accent), Ui.ControlRadius);
            var color = on ? Ui.Accent : hot ? Ui.Text : Ui.Dim;
            float x = rect.Left + 16;
            Icons.DrawLucide(g, icon, x, 23, 16, 1.5f, color);
            if (on) return;
            using (var gap = new Pen(hot ? (pressed == button ? Ui.Well : Ui.Line) : Ui.Side, 4))
            using (var slash = new Pen(color, 1.5f))
            {
                g.DrawLine(gap, x - 8, 15, x + 8, 31);
                g.DrawLine(slash, x - 8, 15, x + 8, 31);
            }
        }

        void Redraw()
        {
            if (!IsHandleCreated || IsDisposed || Disposing) return;
            using (var g = Graphics.FromImage(EnsureFrame())) Render(g);
            PresentFrame();
        }

        protected override void OnPaint(PaintEventArgs e) => Render(e.Graphics);

        void Render(Graphics g)
        {
            // Supersample the small vector strokes. Text stays on the monitor's pixel grid.
            if (artwork == null) artwork = new Bitmap(Width * 3, Height * 3, PixelFormat.Format32bppPArgb);
            using (var art = Graphics.FromImage(artwork))
            {
                art.Clear(Color.Transparent);
                Ui.Prepare(art);
                art.ScaleTransform(artwork.Width / (float)W, artwork.Height / (float)H);
                DrawControls(art);
            }
            g.CompositingMode = CompositingMode.SourceCopy;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(artwork, ClientRectangle, 0, 0, artwork.Width, artwork.Height, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.ScaleTransform(zoom, zoom);
            if (saving)
            {
                Ui.Center(g, L.T("Saving recording…"), Ui.Font, Ui.Text, new Rectangle(22, 0, W - 36, H));
                return;
            }
            if (Ready)
                Ui.Center(g, area.Width + " × " + area.Height, Ui.Font, Ui.Text, new Rectangle(21, 0, 92, H));
            else
            {
                var elapsed = session.Elapsed;
                string time = ((int)elapsed.TotalMinutes).ToString("00") + ":" + elapsed.Seconds.ToString("00");
                Ui.Center(g, time, Ui.Font, session.Paused ? Ui.Dim : Ui.Text, new Rectangle(43, 0, 62, H));
            }
            Ui.Center(g, Ready ? L.T("Record") : L.T("Stop"), ButtonFont, Color.White,
                new Rectangle(main.Left + 16, main.Y, main.Width - 16, main.Height));
        }

        void DrawControls(Graphics g)
        {
            Ui.Pill(g, new Rectangle(0, 0, W, H), Ui.Side, Ui.CardRadius);
            using (var p = Renderer.Round(new RectangleF(.5f, .5f, W - 1, H - 1), Ui.CardRadius - 1))
            using (var pen = new Pen(Color.FromArgb(78, 78, 84))) g.DrawPath(pen, p);
            Icons.DrawLucide(g, "grip-vertical", 15, 23, 16, 1.5f, dragging ? Ui.Accent : hover == 0 ? Ui.Text : Ui.Dim);
            if (saving) return;
            bool paused = !Ready && session.Paused;
            if (!Ready) Ui.Pill(g, new Rectangle(39, 19, 8, 8), paused ? Ui.Dim : Ui.Accent, 8);
            using (var b = new SolidBrush(Ui.Line)) g.FillRectangle(b, 114, 12, 1, 22);
            DrawAudio(g, speaker, "volume-2", systemAudio, 3);
            DrawAudio(g, mic, "mic", microphone, 4);
            using (var b = new SolidBrush(Ui.Line)) g.FillRectangle(b, 194, 12, 1, 22);
            int cx = secondary.Left + 16;
            if (hover == 2) Ui.Pill(g, secondary, pressed == 2 ? Ui.Well : Ui.Line, Ui.ControlRadius);
            if (Ready) Icons.DrawLucide(g, "x", cx, 23, 16, 1.6f, hover == 2 ? Ui.Text : Ui.Dim);
            else if (paused)
            {
                using (var b = new SolidBrush(Ui.Text))
                    g.FillPolygon(b, new[] { new Point(cx - 4, 16), new Point(cx + 7, 23), new Point(cx - 4, 30) });
            }
            else
            {
                Ui.Pill(g, new Rectangle(cx - 5, 17, 3, 12), Ui.Text, 2);
                Ui.Pill(g, new Rectangle(cx + 2, 17, 3, 12), Ui.Text, 2);
            }
            var color = hover != 1 ? Ui.Accent : pressed == 1 ? ControlPaint.Dark(Ui.Accent, .12f) : ControlPaint.Light(Ui.Accent, .15f);
            Ui.Pill(g, main, color, Ui.ControlRadius);
            // Center the symbol and translated caption together, including the shorter Stop label.
            float label = g.MeasureString(Ready ? L.T("Record") : L.T("Stop"), ButtonFont).Width;
            float inset = Math.Max(7, (main.Width - label - 16) / 2);
            Ui.Pill(g, new RectangleF(main.Left + inset, 18, 10, 10), Color.White, Ready ? 10 : 3);
        }
    }
}
