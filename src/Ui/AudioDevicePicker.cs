using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Glint
{
    sealed class AudioDevicePicker : UiControl
    {
        internal enum Purpose { SystemAudio, Microphone, RecordingSounds }
        readonly Purpose purpose;
        bool expanded;

        public AudioDevicePicker(bool system) : this(system ? Purpose.SystemAudio : Purpose.Microphone) { }

        internal AudioDevicePicker(Purpose purpose)
        {
            this.purpose = purpose;
            Size = Ui.S(PickerMenu.ControlWidth, 28);
            TabStop = true;
            AccessibleName = purpose == Purpose.RecordingSounds ? L.T("Recording sound output") :
                purpose == Purpose.SystemAudio ? L.T("Output devices") : L.T("Input device");
            AccessibleRole = AccessibleRole.ButtonDropDown;
        }

        static List<KeyValuePair<string, string>> ListDevices(bool system)
        {
            try { return AudioSource.Devices(system); }
            catch (AudioSourceException ex)
            {
                Log.Error("Listing audio devices", ex);
                return new List<KeyValuePair<string, string>>();
            }
        }

        static string SelectedDevice(Purpose purpose, Settings s) =>
            purpose == Purpose.SystemAudio ? s.AudioOutputs.Keys.FirstOrDefault() :
            purpose == Purpose.RecordingSounds ? s.RecordingSoundDevice : s.MicrophoneDevice;

        void RefreshName(List<KeyValuePair<string, string>> devices = null)
        {
            var s = Settings.Current;
            string id = SelectedDevice(purpose, s);
            Text = purpose == Purpose.SystemAudio && s.AudioOutputs.Count > 1 ? string.Format(L.T("{0} devices"), s.AudioOutputs.Count) :
                string.IsNullOrEmpty(id) ? L.T("Windows default") :
                (devices ?? ListDevices(purpose != Purpose.Microphone)).Find(d => d.Key == id).Value ?? L.T("Device unavailable");
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) RefreshName();
        }

        internal static PickerMenu CreateMenu(bool system, List<KeyValuePair<string, string>> devices, int width, Action changed) =>
            BuildMenu(system ? Purpose.SystemAudio : Purpose.Microphone, devices, width, changed);

        static PickerMenu BuildMenu(Purpose purpose, List<KeyValuePair<string, string>> devices, int width, Action changed)
        {
            var s = Settings.Current;
            bool multi = purpose == Purpose.SystemAudio;
            var outputs = s.AudioOutputs;
            var menu = new PickerMenu(width);
            bool dirty = false;
            void UpdateRows()
            {
                menu.SuspendLayout();
                foreach (var row in menu.Items.OfType<DeviceRow>())
                {
                    if (!row.Enabled) continue;
                    bool active = multi ? (row.Name == "" ? outputs.Count == 0 : outputs.ContainsKey(row.Name)) :
                        row.Name == SelectedDevice(purpose, s);
                    row.Checked = active;
                    if (row.Gain != null) row.Gain.Available = active;
                }
                menu.ResumeLayout(true);
            }
            void Add(string id, string name, bool missing = false)
            {
                var row = new DeviceRow(id, name, menu) { Enabled = !missing || multi };
                menu.Items.Add(row);
                if (multi && id != "" && !missing)
                {
                    var volume = new Slider(5, 100, 5, outputs.TryGetValue(id, out int level) ? level : 100,
                        PickerMenu.ControlWidth - 18, menu.ScaleFactor) { BackColor = Segmented.Track, AccessibleName = name };
                    volume.Changed = () => { outputs[id] = volume.Value; dirty = true; };
                    row.Gain = new ToolStripControlHost(volume) { AutoSize = false, Size = volume.Size,
                        Padding = Padding.Empty, Margin = new Padding((int)Math.Round(6 * menu.ScaleFactor), 0, 0, 0) };
                    menu.Items.Add(row.Gain);
                }
                row.Click += delegate
                {
                    if (purpose == Purpose.RecordingSounds) s.RecordingSoundDevice = id;
                    else if (purpose == Purpose.Microphone) s.MicrophoneDevice = id;
                    else if (id == "") outputs.Clear();
                    else if (!outputs.Remove(id) && row.Gain != null) outputs.Add(id, ((Slider)row.Gain.Control).Value);
                    dirty = true;
                    UpdateRows();
                    changed?.Invoke();
                    if (!multi) menu.Close();
                };
            }

            Add("", L.T("Windows default"));
            foreach (var device in devices) Add(device.Key, device.Value);
            if (multi)
            {
                foreach (string id in outputs.Keys)
                    if (!devices.Exists(d => d.Key == id)) Add(id, L.T("Device unavailable"), true);
            }
            else
            {
                string id = SelectedDevice(purpose, s);
                if (id != "" && !devices.Exists(d => d.Key == id)) Add(id, L.T("Device unavailable"), true);
            }
            UpdateRows();
            menu.Closed += delegate { if (dirty) s.Save(); };
            return menu;
        }

        internal static PickerMenu ShowMenu(bool system, Point location, Action changed = null, int width = 0,
            Action closed = null, bool nextRecording = false)
        {
            if (width == 0)
            {
                var screen = Screen.FromPoint(location);
                float zoom = Ui.FactorFor(screen.Bounds.Height, 96 * Ui.MonitorScale(screen));
                width = (int)Math.Round(PickerMenu.ControlWidth * zoom);
            }
            return Display(CreateMenu(system, ListDevices(system), width, changed), location, closed, nextRecording);
        }

        static PickerMenu Display(PickerMenu menu, Point location, Action closed, bool nextRecording)
        {
            if (nextRecording)
            {
                var heading = new DeviceRow(null, L.T("Next recording"), menu) { Enabled = false };
                menu.Items.Insert(0, heading);
                menu.ShowItemToolTips = false;
                menu.HandleCreated += delegate { Imaging.ExcludeFromCapture(menu.Handle); };
            }
            menu.Closed += delegate
            {
                closed?.Invoke();
                menu.BeginInvoke(new Action(menu.Dispose));
            };
            menu.Show(location);
            return menu;
        }

        internal PickerMenu CreatePopup(List<KeyValuePair<string, string>> devices) =>
            BuildMenu(purpose, devices, Width, () => RefreshName(devices));

        internal void Open()
        {
            if (expanded || !Enabled) return;
            expanded = true;
            Invalidate();
            var menu = CreatePopup(ListDevices(purpose != Purpose.Microphone));
            Display(menu, PointToScreen(new Point(0, Height + Ui.S(4))),
                () => { expanded = false; Invalidate(); }, false);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (ClientRectangle.Contains(e.Location) && (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right)) Open();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Enter || key == Keys.Space || key == Keys.F4 || key == (Keys.Alt | Keys.Down))
            { Open(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Begin(e);
            bool active = hot || expanded || (Focused && ShowFocusCues);
            Ui.Pill(g, new RectangleF(0, 0, LW, LH), active ? Color.FromArgb(72, 72, 78) : Ui.Well, Ui.ControlRadius);
            Icons.DrawLucide(g, purpose == Purpose.Microphone ? "mic" : "volume-2", LW - 16, LH / 2, 15, 1.4f, active ? Ui.Text : Ui.Dim);
            PickerMenu.Label(g, Text, LW, LH, 10, 32, Ui.Text);
        }

        sealed class DeviceRow : ToolStripMenuItem
        {
            readonly float scale;
            internal ToolStripControlHost Gain;

            public DeviceRow(string id, string name, PickerMenu menu) : base(name)
            {
                Name = id;
                ToolTipText = AccessibleName = name;
                scale = menu.ScaleFactor;
                AutoSize = false;
                Size = new Size(menu.MinimumSize.Width, (int)Math.Round(32 * scale));
                Padding = Margin = Padding.Empty;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var state = g.Save();
                Ui.Prepare(g);
                g.ScaleTransform(scale, scale);
                float w = Width / scale, h = Height / scale;
                if (Selected || Checked)
                    Ui.Pill(g, new RectangleF(3, 2, w - 6, h - 4), Pressed || Checked ? Ui.Well : Ui.Card, Ui.ControlRadius);
                PickerMenu.Label(g, Text, w, h, 10, Enabled ? 30 : 10, Checked || Selected ? Ui.Text : Ui.Dim);
                if (Checked) Icons.DrawLucide(g, "check", w - 16, h / 2, 15, 1.5f, Ui.Accent);
                g.Restore(state);
            }
        }
    }
}
