using System;
using System.Drawing;
using System.Windows.Forms;

namespace SeamlessMice
{
    // Only the selected display moves. Both rulers are temporary and use physical
    // desktop pixels, independent of the editor's DPI and Windows text scaling.
    internal sealed class AlignmentGuide : Form, IMessageFilter
    {
        private readonly Rectangle screen;
        private readonly GuideLayer line = new GuideLayer(), legend = new GuideLayer();
        private readonly GuideLayer actions = new GuideLayer(true);
        private readonly Button save = Theme.CreateButton("Save and apply", Theme.ButtonRole.Primary);
        private Font saveFont;
        private bool applyRequested;
        private readonly string caption;
        private readonly double mmPerPixel;
        private readonly int initialRow;
        private int row;
        private AlignmentGuide other, dialog;

        internal AlignmentGuide(Display display, int index, Calibration panel, double level, bool reference)
        {
            PixelRect p = display.Pixels;
            screen = new Rectangle(p.Left, p.Top, p.Width, p.Height);
            mmPerPixel = panel.HeightMm / p.Height;
            row = initialRow = Clamp((int)Math.Round((level - panel.TopMm) / mmPerPixel));
            caption = (index + 1) + "   " + display.Name + (reference ? "   /   Reference" : "   /   Adjust height");
            Text = AccessibleName = caption;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            Bounds = screen;
            BackColor = Color.Black;
            Opacity = 0.48;
            line.BackColor = Color.FromArgb(98, 234, 215);
            legend.BackColor = Color.FromArgb(23, 31, 34);
            legend.Paint += PaintLegend;
            save.AutoSize = false;
            save.MinimumSize = Size.Empty;
            save.Dock = DockStyle.Fill;
            save.Click += delegate
            {
                dialog.applyRequested = true;
                dialog.DialogResult = DialogResult.OK;
            };
            actions.Controls.Add(save);
            Cursor = Cursors.HSplit;
            TopMost = true;
        }

        internal static double Level(Calibration a, Calibration b)
        {
            double start = Math.Max(a.TopMm, b.TopMm);
            double end = Math.Min(a.TopMm + a.HeightMm, b.TopMm + b.HeightMm);
            return (start + end) / 2;
        }

        internal double AlignedTop(AlignmentGuide reference, double original, double anchor)
        {
            if (row == initialRow && reference.row == reference.initialRow) return original;
            return Math.Round(anchor + reference.row * reference.mmPerPixel - row * mmPerPixel, 1);
        }

        internal static double? Measure(Form owner, Display[] displays, Configuration config, int selected, int anchor, out bool apply)
        {
            apply = false;
            Calibration a = config.Screens[displays[selected].Id], b = config.Screens[displays[anchor].Id];
            double level = Level(a, b);
            using (var target = new AlignmentGuide(displays[selected], selected, a, level, false))
            using (var reference = new AlignmentGuide(displays[anchor], anchor, b, level, true))
            {
                target.dialog = reference.dialog = target;
                target.other = reference;
                reference.other = target;
                target.Shown += delegate
                {
                    target.Bounds = target.screen;
                    reference.Show(target);
                    reference.Bounds = reference.screen;
                    target.Activate();
                };
                Application.AddMessageFilter(target);
                try
                {
                    if (target.ShowDialog(owner) != DialogResult.OK) return null;
                    apply = target.applyRequested;
                }
                finally { Application.RemoveMessageFilter(target); }
                return target.AlignedTop(reference, a.TopMm, b.TopMm);
            }
        }

        // Escape may be routed to either monitor or an owned layer. Post a
        // close so the modal loop wakes even if the key message is consumed.
        bool IMessageFilter.PreFilterMessage(ref Message message)
        {
            const int keyDown = 0x100, systemKeyDown = 0x104;
            if ((message.Msg != keyDown && message.Msg != systemKeyDown) ||
                message.WParam != (IntPtr)Keys.Escape) return false;
            CancelAlignment();
            return true;
        }

        private void CancelAlignment()
        {
            Capture = false;
            other.Capture = false;
            dialog.applyRequested = false;
            dialog.DialogResult = DialogResult.Cancel;
            Native.PostMessageW(dialog.Handle, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        private int Clamp(int y) { return Math.Max(0, Math.Min(screen.Height - 1, y)); }
        internal void MoveLine(int y)
        {
            y = Clamp(y);
            if (row == y) return;
            row = y;
            if (line.Visible) PositionLayers();
        }

        // The dimmer handles drags. Two small, click-through windows keep
        // the rule and instructions legible without copying desktop pixels.
        private sealed class GuideLayer : Form
        {
            private readonly bool interactive;

            internal GuideLayer(bool interactive = false)
            {
                this.interactive = interactive;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                ShowInTaskbar = false;
                if (!interactive) Opacity = 0.99;
                TopMost = true;
            }

            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
                    if (!interactive) cp.ExStyle |= 0x20; // WS_EX_TRANSPARENT
                    return cp;
                }
            }
        }

        private void PositionLayers()
        {
            int thickness = Math.Max(2, (int)Math.Round(scale * 2));
            int y = Math.Min(screen.Height - thickness, Math.Max(0, row - thickness / 2));
            line.Bounds = new Rectangle(screen.Left, screen.Top + y, screen.Width, thickness);
            int w = Math.Min(screen.Width, (int)(480 * scale));
            int h = Math.Min(screen.Height / 2, (int)(118 * scale));
            int offset = Math.Min((int)(28 * scale), screen.Height / 2 - h);
            legend.Bounds = new Rectangle(screen.Left + (screen.Width - w) / 2,
                row < screen.Height / 2 ? screen.Bottom - h - offset : screen.Top + offset, w, h);
        }

        private float scale = 1;
        protected override void OnShown(EventArgs e)
        {
            scale = Native.WindowDpi(Handle) / 96f;
            PositionLayers();
            line.Show(this);
            legend.Show(this);
            saveFont = new Font("Segoe UI", 14 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
            save.Font = saveFont;
            int margin = (int)Math.Round(24 * scale);
            int width = (int)Math.Round(160 * scale), height = (int)Math.Round(40 * scale);
            var bounds = new Rectangle(screen.Right - margin - width, screen.Bottom - margin - height, width, height);
            actions.Bounds = bounds;
            actions.Show(this);
            actions.Bounds = bounds;
            PositionLayers();
            base.OnShown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { line.Dispose(); legend.Dispose(); actions.Dispose(); saveFont?.Dispose(); }
            base.Dispose(disposing);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right) CancelAlignment();
            if (e.Button == MouseButtons.Left)
            {
                MoveLine(e.Y);
                if (e.Clicks == 2) dialog.DialogResult = DialogResult.OK;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Capture && e.Button == MouseButtons.Left) MoveLine(e.Y);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            int step = (keyData & Keys.Shift) != 0 ? 10 : 1;
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: MoveLine(row - step); return true;
                case Keys.Down: MoveLine(row + step); return true;
                case Keys.Tab: other.Activate(); return true;
                case Keys.Enter: dialog.DialogResult = DialogResult.OK; return true;
                case Keys.Escape: CancelAlignment(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_DISPLAYCHANGE && dialog != null) dialog.DialogResult = DialogResult.Cancel;
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (dialog != null && dialog != this && dialog.Visible && dialog.DialogResult == DialogResult.None)
                dialog.DialogResult = DialogResult.Cancel;
            base.OnFormClosing(e);
        }

        protected override void OnActivated(EventArgs e) { base.OnActivated(e); legend.Invalidate(); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); legend.Invalidate(); }

        private void PaintLegend(object sender, PaintEventArgs e)
        {
            var area = legend.ClientRectangle;
            const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            using (var title = new Font("Segoe UI", 18 * scale, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var hint = new Font("Segoe UI", 14 * scale, GraphicsUnit.Pixel))
            {
                area.Height = (int)(42 * scale);
                TextRenderer.DrawText(e.Graphics, caption, title, area, ContainsFocus ? Color.Turquoise : Color.White,
                    flags | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
                area.Y = area.Height;
                area.Height = legend.Height - area.Y - (int)(8 * scale);
                TextRenderer.DrawText(e.Graphics, "Drag the lines until they match across both screens.\r\n" +
                    "Tab switches screens.  ↑ ↓ move 1 px.  Shift moves 10 px.\r\n" +
                    "Enter or double-click to preview.  Esc or right-click to cancel.", hint, area, Color.Gainsboro, flags);
            }
        }
    }
}
