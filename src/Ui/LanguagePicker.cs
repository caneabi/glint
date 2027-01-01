using System;
using System.Drawing;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Glint
{
    sealed class LanguagePicker : UiControl
    {
        readonly string selected;
        bool expanded;
        public Action<string> Pick;
        public Action<Exception> Failed;
        internal Func<string, Task> Download = L.Download;
        bool pending;

        public LanguagePicker(string selected)
        {
            this.selected = selected;
            Size = Ui.S(210, 28);
            Text = NameOf(selected);
            TabStop = true;
            AccessibleName = L.T("Language");
            AccessibleRole = AccessibleRole.ButtonDropDown;
        }

        static string NameOf(string code)
        {
            string name = code == "auto" ? L.T("Auto") : L.Names[code];
            return name.Length == 0 ? code : char.ToUpperInvariant(name[0]) + name.Substring(1);
        }

        static void Label(Graphics g, string text, float width, float height, float left, float right, Color color)
        {
            using (var ink = new SolidBrush(color))
            using (var format = new StringFormat { LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(text, Ui.Small, ink, new RectangleF(left, 0, width - left - right, height), format);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = Begin(e);
            var fill = hot || expanded ? Color.FromArgb(72, 72, 78) : Ui.Well;
            Ui.Pill(g, new RectangleF(0, 0, LW, LH), fill, Ui.ControlRadius);
            if (Focused && ShowFocusCues)
            {
                using (var path = Renderer.Round(new RectangleF(1, 1, LW - 2, LH - 2), Ui.ControlRadius - 2))
                using (var pen = new Pen(Ui.Dim)) g.DrawPath(pen, path);
            }
            Label(g, Text, LW, LH, 10, 32, Enabled ? Ui.Text : Ui.Dim);
            float x = LW - 16, y = LH / 2;
            using (var pen = new Pen(expanded ? Ui.Text : Ui.Dim, 1.15f))
            {
                g.DrawEllipse(pen, x - 6, y - 6, 12, 12);
                g.DrawEllipse(pen, x - 2.6f, y - 6, 5.2f, 12);
                g.DrawLine(pen, x - 6, y, x + 6, y);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location)) Open();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Enter || key == Keys.Space || key == Keys.F4 || key == (Keys.Alt | Keys.Down))
            { Open(); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }

        sealed class PopupRenderer : DarkRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                // A window region clips partially covered pixels at the corners.
                // Composite both rounded fills against the settings card instead.
                var g = e.Graphics;
                var state = g.Save();
                Ui.Prepare(g);
                g.Clear(Ui.Card);
                var rect = new RectangleF(0, 0, e.ToolStrip.Width, e.ToolStrip.Height);
                float diameter = Ui.S(Ui.ControlRadius);
                Ui.Pill(g, rect, Color.FromArgb(78, 78, 83), diameter);
                rect.Inflate(-1, -1);
                Ui.Pill(g, rect, Segmented.Track, diameter - 2);
                g.Restore(state);
            }
        }

        internal ContextMenuStrip CreatePopup()
        {
            var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = false,
                DropShadowEnabled = false, Padding = new Padding(Ui.S(4)),
                BackColor = Segmented.Track, Renderer = new PopupRenderer(),
                MinimumSize = new Size(Width, 0), MaximumSize = new Size(Width, 0) };
            menu.HandleCreated += delegate
            {
                // Only the Glint renderer draws the outline. Suppress the DWM frame and shadow.
                int disabled = 1, noBorder = -2;
                Native.DwmSetWindowAttribute(menu.Handle, 2, ref disabled, 4);
                Native.DwmSetWindowAttribute(menu.Handle, 33, ref disabled, 4);
                Native.DwmSetWindowAttribute(menu.Handle, 34, ref noBorder, 4);
            };
            // An item click normally dismisses the menu before the Click event.
            // Keep outside clicks and Escape working throughout the download.
            menu.Closing += (sender, e) =>
            {
                if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true;
            };
            foreach (var code in L.Names.Keys)
            {
                var row = new LanguageRow(code, code == selected, Width);
                row.Click += async delegate { await Choose(menu, row, code); };
                menu.Items.Add(row);
            }
            return menu;
        }

        async Task Choose(ContextMenuStrip menu, LanguageRow row, string code)
        {
            if (pending) return;
            if (L.NeedsDownload(code))
            {
                using var work = new BackgroundWork();
                pending = true;
                try
                {
                    row.Animate(ButtonFx.State.Busy);
                    try
                    {
                        // Start immediately, but allow a fast response to finish the press transition.
                        await Task.WhenAll(Download(code), Task.Delay(480));
                    }
                    catch (Exception ex)
                    {
                        if (IsDisposed) return;
                        if (!menu.IsDisposed && menu.Visible) row.Animate(ButtonFx.State.Fail);
                        Failed?.Invoke(ex);
                        return;
                    }
                    if (IsDisposed) return;
                    if (!menu.IsDisposed && menu.Visible)
                    {
                        foreach (LanguageRow item in menu.Items) item.Checked = item == row;
                        row.Animate(ButtonFx.State.Done);
                        await Task.Delay(850);
                    }
                }
                finally { pending = false; }
            }
            if (IsDisposed) return;
            if (!menu.IsDisposed && menu.Visible) menu.Close(ToolStripDropDownCloseReason.CloseCalled);
            if (code != selected) Pick?.Invoke(code);
        }

        void Open()
        {
            if (expanded || pending || !Enabled) return;
            expanded = true;
            Invalidate();
            var menu = CreatePopup();
            menu.Closed += delegate
            {
                expanded = false;
                Invalidate();
                menu.BeginInvoke(new Action(menu.Dispose));
            };
            menu.Show(this, 0, Height + Ui.S(4));
        }

        sealed class LanguageRow : ToolStripMenuItem
        {
            readonly bool download;
            readonly Timer timer = new Timer { Interval = 16 };
            readonly Stopwatch clock = Stopwatch.StartNew();
            long lastTick, started;
            float hover;
            ButtonFx.State? effect;

            public void Animate(ButtonFx.State kind)
            {
                effect = kind;
                started = clock.ElapsedMilliseconds;
                AccessibleName = Text + " " + (kind == ButtonFx.State.Busy ? L.T("Downloading…") :
                    kind == ButtonFx.State.Fail ? L.T("Download") : "");
                StartTimer();
            }

            void StartTimer()
            {
                if (!timer.Enabled) lastTick = clock.ElapsedMilliseconds;
                timer.Start();
                Invalidate();
            }

            void Tick(object sender, EventArgs e)
            {
                long now = clock.ElapsedMilliseconds;
                float step = (now - lastTick) / 130f;
                hover = Selected ? Math.Min(1, hover + step) : Math.Max(0, hover - step);
                lastTick = now;
                if (effect == ButtonFx.State.Fail && now - started >= 1100) effect = null;
                if (effect == null && hover == (Selected ? 1 : 0)) timer.Stop();
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); StartTimer(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); StartTimer(); }
            protected override void Dispose(bool disposing)
            {
                if (disposing) timer.Dispose();
                base.Dispose(disposing);
            }

            public LanguageRow(string code, bool current, int width) : base(NameOf(code))
            {
                Name = code;
                timer.Tick += Tick;
                download = L.NeedsDownload(code);
                AutoSize = false;
                Size = new Size(width, Ui.S(32));
                Padding = Margin = Padding.Empty;
                Checked = current;
                AccessibleName = download ? Text + " " + L.T("Download") : Text;
                ToolTipText = "";
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                var state = g.Save();
                Ui.Prepare(g);
                g.ScaleTransform(Ui.F, Ui.F);
                float w = Width / Ui.F, h = Height / Ui.F;
                float ms = clock.ElapsedMilliseconds - started;
                bool active = Checked;
                if (!timer.Enabled && hover != (Selected ? 1 : 0)) StartTimer();
                float t = 1 - (1 - hover) * (1 - hover);
                if (active || Selected || effect != null || t > 0)
                    Ui.Pill(g, new RectangleF(3, 2, w - 6, h - 4),
                        active || Pressed ? Ui.Well : effect != null ? Ui.Card :
                        Color.FromArgb((int)(255 * t), Ui.Card), Ui.ControlRadius);
                Label(g, Text, w, h, 10, 32, active || Selected || effect != null ? Ui.Text : Ui.Dim);
                float x = w - 16, y = h / 2;
                if (effect.HasValue)
                {
                    if (effect == ButtonFx.State.Busy && ms < 110)
                    {
                        float scale = 1 - ms / 110f;
                        Icons.DrawLucide(g, "download", x, y, 14 * scale, 1.5f * scale, Ui.Text);
                    }
                    else
                    {
                        g.TranslateTransform(x, y);
                        float scale = effect == ButtonFx.State.Busy ? .54f * Math.Min(1, (ms - 109) / 90f) : .59f;
                        g.ScaleTransform(scale, scale);
                        ButtonFx.DrawAt(g, 0, 0, effect.Value, ms);
                    }
                }
                else if (download)
                {
                    if (t > 0)
                        Ui.Pill(g, new RectangleF(x - 11, y - 11, 22, 22),
                            Color.FromArgb((int)(255 * t), Pressed ? Ui.Accent : Ui.Well), 22);
                    float size = Pressed ? 12 : 15 + t;
                    Icons.DrawLucide(g, "download", x, y, size, 1.45f, Selected ? Ui.Text : Ui.Dim);
                }
                else if (Checked) Icons.DrawLucide(g, "check", x, y, 15, 1.45f, Ui.Accent);
                g.Restore(state);
            }
        }
    }
}
