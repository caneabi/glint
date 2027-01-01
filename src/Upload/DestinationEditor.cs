using System;
using System.Drawing;
using System.Windows.Forms;

namespace Glint
{
    abstract class DestinationEditor : ResizableForm
    {
        readonly Destination target;
        string status = "", hint;
        bool statusBad;
        public bool Testing { get; private set; }
        protected virtual Control StatusArea => this;

        public static DestinationEditor Open(Destination target)
        {
            return target.Type == "custom" ? new CustomDestinationForm(target) : new DestinationForm(target);
        }

        protected DestinationEditor(Destination target)
        {
            this.target = target;
            Text = L.T("Glint upload target");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            Font = Ui.Font;
        }

        protected abstract void Apply(Destination destination);

        protected void SaveTarget()
        {
            Apply(target);
            if (string.IsNullOrWhiteSpace(target.Name)) target.Name = target.TypeName;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected void CancelEdit()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k != Keys.Escape) return base.ProcessCmdKey(ref m, k);
            CancelEdit();
            return true;
        }

        public void ShowNotice(string text)
        {
            status = text;
            StatusArea.Invalidate();
        }

        protected void ShowHint(string text)
        {
            hint = text;
            StatusArea.Invalidate();
        }

        protected void DrawStatus(Graphics g, RectangleF bounds)
        {
            using (var b = new SolidBrush(hint == null && statusBad ? Ui.Accent : Ui.Dim))
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisPath, FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(hint ?? status, Ui.Small, b, bounds, sf);
        }

        protected async void RunTest()
        {
            if (Testing) return;
            using var work = new BackgroundWork();
            var probe = target.Clone();
            Testing = true;
            try
            {
                Apply(probe);
                statusBad = false;
                ShowNotice(L.T("Uploading a 1×1 px test image…"));
                var result = await Uploader.TestAsync(probe);
                status = L.T("Success: ") + result.Link;
                if (!string.IsNullOrEmpty(result.Deletion)) status += "  ·  " + L.T("Deletion: ") + result.Deletion;
                Log.Info("Test upload to " + probe.Name + ": " + result.Link, probe);
            }
            catch (Exception ex)
            {
                statusBad = true;
                status = L.T("Failed, details are in the log");
                Log.Error("Test upload to " + probe.Name + " (" + probe.TypeName + ")", ex, probe);
            }
            finally
            {
                Testing = false;
                if (!IsDisposed) StatusArea.Invalidate();
            }
        }

#if SELFTEST || CHECKS
        public string Status => status;
        public void TestStart() { RunTest(); }
        public void TestSave() { SaveTarget(); }
#endif
    }
}
