using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SeamlessMice
{
    internal sealed partial class SettingsForm : Form
    {
        private Display[] displays;
        private Configuration config;
        private readonly ScreenPicker selected = new ScreenPicker();
        private readonly NumericField width = Number(50, 5000), height = Number(50, 5000), left = Number(-10000, 10000), top = Number(-10000, 10000), diagonal = Number(5, 150);
        private readonly CheckBox enabled = new CheckBox(), fullscreen = new CheckBox(), startup = new CheckBox();
        private readonly Label message = new Label();
        private readonly LayoutCanvas canvas = new LayoutCanvas();
        private readonly Button apply = Theme.CreateButton("Apply layout", Theme.ButtonRole.Primary);
        private readonly Button themeToggle = Theme.CreateButton("Dark theme");
        private readonly Button guide = Theme.CreateButton("Align by line");
        private const int DesignWidth = 980, DesignHeight = 760;
        private bool loading;
        private int currentDpi = Theme.Dpi;
        private bool scaling;
        private string configurationError;
        private bool initialStartup;
        private MessageTone tone = MessageTone.Muted;

        private static readonly string[] Alignments = { "Top", "Center", "Bottom" };

        private enum MessageTone { Muted, Caution, Accent, Error }

        private static NumericField Number(decimal min, decimal max)
        { return new NumericField { Minimum = min, Maximum = max, DecimalPlaces = 1, Increment = 1 }; }

        internal SettingsForm()
        {
            Text = "Seamless Mice - Settings";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = Theme.Body;
            BackColor = Theme.Page;
            ForeColor = Theme.Ink;
            // Designed in 96-DPI logical units; ApplyDpiChange scales the whole tree
            // (AutoScaleMode.Dpi on .NET Framework shrinks the window on higher-DPI monitors).
            ClientSize = new Size(DesignWidth, DesignHeight);
            MinimumSize = new Size(940, 700);
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = true;
            DoubleBuffered = true;
            layoutPage = BuildContent();
            preferences = BuildPreferences();
            Controls.Add(layoutPage);
            Controls.Add(preferences);
            AcceptButton = apply;
            ApplyTheme();
            LoadScreens();
        }

        protected override void CreateHandle()
        {
            // Capture the designed client size before WinForms sizes the frame with
            // system-DPI metrics, which differ from the start-up monitor's frame.
            if (logicalClient.IsEmpty)
                logicalClient = new SizeF(ClientSize.Width * 96f / currentDpi, ClientSize.Height * 96f / currentDpi);
            base.CreateHandle();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.ApplyDarkTitleBar(Handle, Theme.IsDark);
            Native.ApplyRoundedCorners(Handle);
        }

        protected override void OnCreateControl()
        {
            // The window is created at its design size on the start-up monitor: scale to that
            // monitor's real DPI and centre it there before it is shown. This runs after
            // CreateWindowEx returns; resizing inside WM_CREATE leaves a stale frame DPI.
            ApplyDpiChange(Native.WindowDpi(Handle), null);
            if (!initiallyPlaced && StartPosition == FormStartPosition.CenterScreen && WindowState == FormWindowState.Normal)
            {
                Rectangle area = Screen.FromHandle(Handle).WorkingArea;
                Location = new Point(area.X + Math.Max(0, (area.Width - Width) / 2), area.Y + Math.Max(0, (area.Height - Height) / 2));
            }
            initiallyPlaced = true;
            SyncWindowDpi();
            base.OnCreateControl();
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_DPICHANGED = 0x02E0;
            if (m.Msg == WM_DPICHANGED)
            {
                int newDpi = (int)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                if (newDpi <= 0) newDpi = (int)(m.WParam.ToInt64() & 0xFFFF);
                Native.RECT suggested = Marshal.PtrToStructure<Native.RECT>(m.LParam);
                if (!scaling)
                {
                    ApplyDpiChange(newDpi, Rectangle.FromLTRB(suggested.Left, suggested.Top, suggested.Right, suggested.Bottom));
                    // A DPI change raised by our own resize was ignored while scaling; catch up.
                    BeginInvoke((MethodInvoker)SyncWindowDpi);
                }
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        private bool initiallyPlaced;
        private SizeF logicalClient;
        private Size appliedClient;
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, LogicalMetrics> logicalMetrics =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Control, LogicalMetrics>();

        // Every scaled value keeps its 96-DPI logical size; each DPI change maps logical ->
        // device from that baseline, so repeated monitor moves never accumulate rounding.
        // A value changed by code or layout since the last scale is re-read as the new baseline.
        private sealed class LogicalMetrics
        {
            internal float[] Logical;
            internal float[] Applied;
        }

        private void SyncWindowDpi()
        {
            if (!IsHandleCreated || scaling) return;
            int dpi = Native.WindowDpi(Handle);
            if (dpi != currentDpi) ApplyDpiChange(dpi, null);
        }

        // Rescales the editor for a DPI (also used by --preview to render other scales).
        internal void ApplyDpiChange(int newDpi) { ApplyDpiChange(newDpi, null); }

        private void ApplyDpiChange(int newDpi, Rectangle? suggested)
        {
            if (newDpi <= 0 || newDpi == currentDpi || scaling) return;
            scaling = true;
            int oldDpi = currentDpi;
            currentDpi = newDpi;
            Font[] replaced = Theme.SetDpi(newDpi);
            // Suspend every control first: resizing a TableLayoutPanel child otherwise
            // triggers intermediate layouts at inconsistent row heights.
            var all = new List<Control>();
            CollectControls(this, all);
            foreach (Control control in all) control.SuspendLayout();
            try
            {
                MinimumSize = Size.Empty;
                ScaleControlTree(this, oldDpi, newDpi, replaced);
                Rectangle area = ResizeForDpi(oldDpi, newDpi, suggested);
                MinimumSize = new Size(Math.Min(Theme.Scaled(940), area.Width), Math.Min(Theme.Scaled(700), area.Height));
            }
            finally
            {
                try { for (int i = all.Count - 1; i >= 0; i--) all[i].ResumeLayout(true); }
                finally { scaling = false; }
            }
            Theme.DisposeFonts(replaced);
            Invalidate(true);
        }

        // Sizes the window from its logical client size; returns the target monitor's work area.
        private Rectangle ResizeForDpi(int oldDpi, int newDpi, Rectangle? suggested)
        {
            if (!IsHandleCreated || WindowState != FormWindowState.Normal)
            {
                if (suggested.HasValue && IsHandleCreated)
                    Native.SetWindowPos(Handle, IntPtr.Zero, suggested.Value.X, suggested.Value.Y, Math.Max(1, suggested.Value.Width), Math.Max(1, suggested.Value.Height), 0x0014);
                return Screen.FromControl(this).WorkingArea;
            }
            if (logicalClient.IsEmpty || (!appliedClient.IsEmpty && ClientSize != appliedClient))
                logicalClient = new SizeF(ClientSize.Width * 96f / oldDpi, ClientSize.Height * 96f / oldDpi);
            var client = new Size(Math.Max(1, (int)Math.Round(logicalClient.Width * newDpi / 96f)), Math.Max(1, (int)Math.Round(logicalClient.Height * newDpi / 96f)));
            int width, height;
            if (!Native.WindowSizeForClient(Handle, client.Width, client.Height, newDpi, out width, out height))
            {
                width = Width - ClientSize.Width + client.Width;
                height = Height - ClientSize.Height + client.Height;
            }
            Point origin = suggested.HasValue ? suggested.Value.Location : Location;
            Rectangle area = suggested.HasValue ? Screen.FromRectangle(suggested.Value).WorkingArea : Screen.FromHandle(Handle).WorkingArea;
            width = Math.Min(width, area.Width);
            height = Math.Min(height, area.Height);
            // SWP_NOZORDER | SWP_NOACTIVATE
            Native.SetWindowPos(Handle, IntPtr.Zero, origin.X, origin.Y, width, height, 0x0014);
            // DWM frames can differ from AdjustWindowRectExForDpi; correct against the real client area.
            Size actual = ClientSize;
            int fixedWidth = Math.Min(width + client.Width - actual.Width, area.Width), fixedHeight = Math.Min(height + client.Height - actual.Height, area.Height);
            if (fixedWidth != width || fixedHeight != height)
                Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, fixedWidth, fixedHeight, 0x0016);
            appliedClient = ClientSize;
            return area;
        }

        private void ScaleControlTree(Control control, int oldDpi, int newDpi, Font[] replaced)
        {
            bool[] scalable;
            float[] current = ReadMetrics(control, out scalable);
            LogicalMetrics metrics = logicalMetrics.GetValue(control, delegate { return new LogicalMetrics(); });
            if (metrics.Logical == null || metrics.Logical.Length != current.Length)
            {
                metrics.Logical = new float[current.Length];
                metrics.Applied = null;
            }
            var target = new float[current.Length];
            for (int i = 0; i < current.Length; i++)
            {
                if (!scalable[i]) { target[i] = current[i]; continue; }
                if (metrics.Applied == null || Math.Abs(current[i] - metrics.Applied[i]) > 0.01f)
                    metrics.Logical[i] = current[i] * 96f / oldDpi;
                target[i] = (float)Math.Round(metrics.Logical[i] * newDpi / 96f);
            }
            WriteMetrics(control, target, scalable);
            metrics.Applied = target;
            ReassignThemeFont(control, replaced);
            if (control is Button button) Theme.StyleButton(button);
            var layoutCanvas = control as LayoutCanvas;
            if (layoutCanvas != null) layoutCanvas.RefreshScaleFonts();
            // NumericField lays out its inner TextBox itself on resize/font changes; scaling it here would double-scale.
            if (control is NumericField) return;
            foreach (Control child in control.Controls) ScaleControlTree(child, oldDpi, newDpi, replaced);
        }

        // [x, y, width, height, padding LTRB, margin LTRB, minimum WH, table rows..., table columns...]
        private float[] ReadMetrics(Control control, out bool[] scalable)
        {
            var table = control as TableLayoutPanel;
            int rows = table != null ? table.RowStyles.Count : 0, columns = table != null ? table.ColumnStyles.Count : 0;
            var values = new float[Fixed + rows + columns];
            scalable = new bool[values.Length];
            values[0] = control.Left; values[1] = control.Top; values[2] = control.Width; values[3] = control.Height;
            values[4] = control.Padding.Left; values[5] = control.Padding.Top; values[6] = control.Padding.Right; values[7] = control.Padding.Bottom;
            values[8] = control.Margin.Left; values[9] = control.Margin.Top; values[10] = control.Margin.Right; values[11] = control.Margin.Bottom;
            values[12] = control.MinimumSize.Width; values[13] = control.MinimumSize.Height;
            // The form's own bounds and minimum size are handled by ResizeForDpi.
            for (int i = 0; i < Fixed; i++) scalable[i] = control != this || (i >= 4 && i < 12);
            for (int i = 0; i < rows; i++)
            {
                values[Fixed + i] = table.RowStyles[i].Height;
                scalable[Fixed + i] = table.RowStyles[i].SizeType == SizeType.Absolute;
            }
            for (int i = 0; i < columns; i++)
            {
                values[Fixed + rows + i] = table.ColumnStyles[i].Width;
                scalable[Fixed + rows + i] = table.ColumnStyles[i].SizeType == SizeType.Absolute;
            }
            return values;
        }

        private const int Fixed = 14;

        private void WriteMetrics(Control control, float[] values, bool[] scalable)
        {
            if (control != this)
            {
                // Minimum first: a stale larger minimum would clamp the new size.
                control.MinimumSize = new Size((int)values[12], (int)values[13]);
                control.Location = new Point((int)values[0], (int)values[1]);
                control.Size = new Size(Math.Max(1, (int)values[2]), Math.Max(1, (int)values[3]));
            }
            control.Padding = new Padding((int)values[4], (int)values[5], (int)values[6], (int)values[7]);
            control.Margin = new Padding((int)values[8], (int)values[9], (int)values[10], (int)values[11]);
            var table = control as TableLayoutPanel;
            if (table == null) return;
            int rows = table.RowStyles.Count;
            for (int i = 0; i < rows; i++)
                if (scalable[Fixed + i]) table.RowStyles[i].Height = Math.Max(1, values[Fixed + i]);
            for (int i = 0; i < table.ColumnStyles.Count; i++)
                if (scalable[Fixed + rows + i]) table.ColumnStyles[i].Width = Math.Max(1, values[Fixed + rows + i]);
        }

        private static void CollectControls(Control control, List<Control> all)
        {
            all.Add(control);
            foreach (Control child in control.Controls) CollectControls(child, all);
        }

        private static void ReassignThemeFont(Control control, Font[] replaced)
        {
            if (replaced == null || replaced.Length == 0 || control.Font == null) return;
            if (ReferenceEquals(control.Font, replaced[0])) control.Font = Theme.Body;
            else if (ReferenceEquals(control.Font, replaced[1])) control.Font = Theme.Small;
            else if (ReferenceEquals(control.Font, replaced[2])) control.Font = Theme.Title;
            else if (ReferenceEquals(control.Font, replaced[3])) control.Font = Theme.Emphasis;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // WinForms can reapply the original frame metrics after handle creation.
            // Once shown, measure the actual non-client area on the opening monitor.
            if (WindowState == FormWindowState.Normal)
            {
                Rectangle area = Screen.FromHandle(Handle).WorkingArea;
                var desired = new Size(Math.Min(area.Width, Theme.Scaled(DesignWidth) + Width - ClientSize.Width),
                    Math.Min(area.Height, Theme.Scaled(DesignHeight) + Height - ClientSize.Height));
                if (Size != desired) Size = desired;
            }
            ApplyTheme();
            // Some native input children are created after the form handle; recolor once more.
            BeginInvoke((MethodInvoker)delegate { ApplyTheme(); });
        }

        private TableLayoutPanel BuildContent()
        {
            var content = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 16, 24, 14), ColumnCount = 1, RowCount = 7, Margin = Padding.Empty, BackColor = Theme.Page };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            float[] rows = { 60, 0, 42, 42, 88, 44, 56 };
            for (int i = 0; i < rows.Length; i++)
                content.RowStyles.Add(i == 1 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, rows[i]));
            content.Controls.Add(BuildHeader(), 0, 0);
            canvas.Dock = DockStyle.Fill;
            canvas.Margin = new Padding(0, 4, 0, 10);
            canvas.SelectionChanged += delegate(int index) { selected.SelectedIndex = index; };
            canvas.LayoutChanged += delegate
            {
                Calibration panel = config.Screens[displays[canvas.Selected].Id];
                loading = true;
                if (left.Value != (decimal)panel.LeftMm) left.Value = (decimal)panel.LeftMm;
                if (top.Value != (decimal)panel.TopMm) top.Value = (decimal)panel.TopMm;
                loading = false;
                Dirty();
            };
            content.Controls.Add(canvas, 0, 1);
            content.Controls.Add(BuildToolbar(), 0, 2);
            content.Controls.Add(BuildSelector(), 0, 3);
            content.Controls.Add(BuildMeasurements(), 0, 4);
            content.Controls.Add(BuildHint(), 0, 5);
            content.Controls.Add(BuildFooter(), 0, 6);
            return content;
        }

        private TableLayoutPanel BuildHeader()
        {
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Margin = Padding.Empty, BackColor = Theme.Page };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 56));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 44));
            var logo = new PictureBox { Size = new Size(40, 40), SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 4, 8, 0), BackColor = Color.Transparent };
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("SeamlessMice.Logo.png"))
                if (stream != null) using (Image image = Image.FromStream(stream)) logo.Image = new Bitmap(image);
            header.Controls.Add(logo, 0, 0);
            header.SetRowSpan(logo, 2);
            header.Controls.Add(new Label
            {
                Text = "Seamless Mice",
                Font = Theme.Title,
                ForeColor = Theme.Ink,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.BottomLeft,
                Margin = Padding.Empty
            }, 1, 0);
            header.Controls.Add(new Label
            {
                Text = "Match the screens to your desk",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.TopLeft,
                Margin = new Padding(1, 0, 0, 0),
                Tag = "muted"
            }, 1, 1);
            themeToggle.Anchor = AnchorStyles.Right;
            themeToggle.Click += delegate { ToggleTheme(); };
            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
            var import = Theme.CreateButton("Import", Theme.ButtonRole.Header);
            import.AccessibleName = "Import layout";
            import.Click += delegate { ImportLayout(); };
            import.Margin = new Padding(0, 0, 8, 0);
            settingsButton.Click += delegate { ShowPreferences(true); };
            actions.Controls.AddRange(new Control[] { import, settingsButton });
            header.Controls.Add(actions, 2, 0);
            header.SetRowSpan(actions, 2);
            return header;
        }

        private TableLayoutPanel BuildToolbar()
        {
            var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, BackColor = Theme.Page };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var align = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = Theme.Page };
            align.Controls.Add(new Label { Text = "Align all", Size = new Size(68, 34), Font = Theme.Body, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty });
            foreach (string name in Alignments)
            {
                string alignmentName = name;
                var button = Theme.CreateButton(name, Theme.ButtonRole.Alignment);
                button.Margin = new Padding(0, 0, 8, 0);
                button.Click += delegate { AlignScreens(alignmentName); };
                align.Controls.Add(button);
            }
            toolbar.Controls.Add(align, 0, 0);
            var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = Theme.Page };
            guide.Margin = new Padding(0, 0, 8, 0);
            guide.AccessibleDescription = "Match the selected screen to a second display using horizontal lines.";
            guide.Click += delegate { ChooseReference(); };
            var fit = Theme.CreateButton("Fit view");
            fit.Margin = Padding.Empty;
            fit.Click += delegate { canvas.Fit(); };
            tools.Controls.Add(fit);
            tools.Controls.Add(guide);
            toolbar.Controls.Add(tools, 1, 0);
            return toolbar;
        }

        private TableLayoutPanel BuildSelector()
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty, BackColor = Theme.Page };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.Controls.Add(new Label { Text = "Screen", Size = new Size(68, 34), Anchor = AnchorStyles.Left, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.Body, Margin = Padding.Empty }, 0, 0);
            selected.Font = Theme.Body;
            selected.BackColor = Theme.Surface;
            selected.ForeColor = Theme.Ink;
            selected.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            selected.Margin = new Padding(0, 0, 8, 0);
            selected.SelectedIndexChanged += delegate { LoadSelection(); };
            row.Controls.Add(selected, 1, 0);
            var refresh = Theme.CreateButton("Re-detect");
            refresh.Anchor = AnchorStyles.Right;
            refresh.Click += delegate { CaptureEdits(); LoadScreens(); };
            row.Controls.Add(refresh, 2, 0);
            return row;
        }

        private CardPanel BuildMeasurements()
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0) };
            var measurements = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 2, Margin = Padding.Empty, BackColor = Theme.Surface };
            measurements.RowStyles.Add(new RowStyle(SizeType.Absolute, 19));
            measurements.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            string[] labels = { "Diagonal (in)", "Width (mm)", "Height (mm)", "Left (mm)", "Top (mm)" };
            NumericField[] controls = { diagonal, width, height, left, top };
            for (int i = 0; i < controls.Length; i++)
            {
                measurements.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
                measurements.Controls.Add(new Label { Text = labels[i], AutoSize = true, Font = Theme.Small, ForeColor = Theme.Muted, Margin = new Padding(0, 0, 14, 0), Tag = "muted" }, i, 0);
                controls[i].Font = Theme.Body;
                controls[i].AccessibleName = labels[i];
                controls[i].BackColor = Theme.Surface;
                controls[i].ForeColor = Theme.Ink;
                controls[i].Anchor = AnchorStyles.Left | AnchorStyles.Right;
                controls[i].Margin = new Padding(0, 2, i == controls.Length - 1 ? 0 : 14, 0);
                measurements.Controls.Add(controls[i], i, 1);
            }
            width.ValueChanged += MeasurementChanged;
            height.ValueChanged += MeasurementChanged;
            left.ValueChanged += MeasurementChanged;
            top.ValueChanged += MeasurementChanged;
            diagonal.ValueChanged += DiagonalChanged;
            card.Controls.Add(measurements);
            return card;
        }

        private static Label BuildHint()
        {
            return new Label
            {
                Dock = DockStyle.Fill,
                AutoSize = false,
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                Padding = new Padding(2, 6, 0, 0),
                Tag = "muted",
                Text = "Drag to arrange or use the arrow keys for 1 mm steps. Hold Shift for 10 mm steps.\r\n" +
                    "Hold Alt to skip snapping. Press Esc to cancel a drag."
            };
        }

        private TableLayoutPanel BuildFooter()
        {
            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 4, 0, 0), BackColor = Theme.Page };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 144));
            message.Dock = DockStyle.Fill;
            message.Font = Theme.Small;
            message.ForeColor = Theme.Muted;
            message.TextAlign = ContentAlignment.MiddleLeft;
            message.Padding = new Padding(2, 0, 12, 0);
            message.AutoEllipsis = true;
            SetMessage("Choose Align by line to match the height of two screens.", MessageTone.Muted);
            footer.Controls.Add(message, 0, 0);
            apply.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            apply.Margin = Padding.Empty;
            apply.Click += delegate { ApplyLayout(); };
            footer.Controls.Add(apply, 1, 0);
            return footer;
        }

        private void SetMessage(string text, MessageTone value)
        {
            tone = value;
            message.Text = text;
            message.ForeColor = ToneColor();
        }

        private Color ToneColor()
        {
            return tone == MessageTone.Caution ? Theme.Caution :
                tone == MessageTone.Accent ? Theme.Accent :
                tone == MessageTone.Error ? Theme.Error : Theme.Muted;
        }

        private void ToggleTheme()
        {
            Theme.SetPreference(Theme.IsDark ? ThemePreference.Light : ThemePreference.Dark);
            UiSettings.SavePreference(Theme.Preference);
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            BackColor = Theme.Page;
            ForeColor = Theme.Ink;
            themeToggle.Text = Theme.IsDark ? "Light theme" : "Dark theme";
            ApplyTheme(this, Theme.Page);
            if (IsHandleCreated) Native.ApplyDarkTitleBar(Handle, Theme.IsDark);
            Invalidate(true);
        }

        private void ApplyTheme(Control control, Color background)
        {
            if (control is Form)
            {
                control.BackColor = Theme.Page;
                control.ForeColor = Theme.Ink;
                background = Theme.Page;
            }
            else if (control is CardPanel)
            {
                control.BackColor = Theme.Surface;
                background = Theme.Surface;
            }
            else if (control is LayoutCanvas)
            {
                control.BackColor = Theme.Surface;
                ((LayoutCanvas)control).ApplyPalette();
                background = Theme.Surface;
            }
            else if (control is Label)
            {
                control.BackColor = background;
                control.ForeColor = ReferenceEquals(control, message) ? ToneColor() :
                    (control.Tag as string) == "muted" ? Theme.Muted : Theme.Ink;
            }
            else if (control is Button)
            {
                Theme.StyleButton((Button)control);
            }
            else if (control is CheckBox || control is NumericField || control is ScreenPicker)
            {
                control.BackColor = Theme.Surface;
                control.ForeColor = Theme.Ink;
                foreach (Control child in control.Controls)
                {
                    child.BackColor = Theme.Surface;
                    child.ForeColor = Theme.Ink;
                }
            }
            else if (control is TableLayoutPanel || control is FlowLayoutPanel || control is PictureBox)
            {
                control.BackColor = background;
            }
            foreach (Control child in control.Controls) ApplyTheme(child, background);
        }

        private void LoadScreens()
        {
            try
            {
                string previousId = selected.SelectedIndex >= 0 && displays != null && selected.SelectedIndex < displays.Length ? displays[selected.SelectedIndex].Id : null;
                displays = Displays.Enumerate();
                guide.Enabled = displays.Length >= 2;
                if (config == null)
                {
                    try { config = Configuration.Read(Configuration.DefaultPath); }
                    catch (Exception error)
                    {
                        // Keep the editor usable when the engine has rejected a damaged file.
                        config = new Configuration(); configurationError = error.Message;
                    }
                    // Activation is an explicit Apply action. First-run calibration starts checked.
                    loading = true;
                    enabled.Checked = config.Enabled || !File.Exists(Configuration.DefaultPath);
                    fullscreen.Checked = config.PauseFullscreen;
                    loading = false;
                }
                double nextLeft = 0;
                foreach (Display d in displays)
                {
                    if (!config.Screens.ContainsKey(d.Id)) config.Screens[d.Id] = new Calibration { WidthMm = d.WidthMm, HeightMm = d.HeightMm, TopMm = 0 };
                    Calibration c = config.Screens[d.Id];
                    if (Double.IsNaN(c.LeftMm)) c.LeftMm = nextLeft;
                    nextLeft = c.LeftMm + c.WidthMm;
                }
                var options = new List<string>();
                for (int i = 0; i < displays.Length; i++)
                    options.Add((i + 1) + "  " + displays[i].Name + (displays[i].HasPhysicalSize ? "" : " (estimated)") + "  /  " + displays[i].Pixels.Width + " x " + displays[i].Pixels.Height);
                loading = true;
                selected.SetItems(options);
                loading = false;
                canvas.Displays = displays;
                canvas.Config = config;
                canvas.Fit();
                if (displays.Length > 0)
                {
                    int index = 0;
                    if (previousId != null)
                        for (int i = 0; i < displays.Length; i++) if (String.Equals(displays[i].Id, previousId, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
                    selected.SelectedIndex = index;
                }
                else { canvas.Selected = -1; canvas.Invalidate(); }
                SetMessage(configurationError != null ? "Settings need repair. Check the measurements and apply to replace the file." :
                    displays.Length < 2 ? "Connect a second screen to use correction." : "Choose Align by line to match the height of two screens.",
                    configurationError != null ? MessageTone.Caution : MessageTone.Muted);
            }
            catch (Exception error)
            {
                Diagnostics.Error("Could not load screens", error);
                loading = false;
                SetMessage(error.Message, MessageTone.Error);
            }
        }

        private void LoadSelection()
        {
            if (loading || selected.SelectedIndex < 0 || displays == null || config == null) return;
            Display d = displays[selected.SelectedIndex];
            Calibration c = config.Screens[d.Id];
            loading = true;
            width.Value = (decimal)c.WidthMm;
            height.Value = (decimal)c.HeightMm;
            left.Value = (decimal)c.LeftMm;
            top.Value = (decimal)c.TopMm;
            diagonal.Value = DiagonalValue(c);
            loading = false;
            canvas.Selected = selected.SelectedIndex;
            canvas.Invalidate();
        }

        private decimal DiagonalValue(Calibration c)
        {
            double inches = Math.Sqrt(c.WidthMm * c.WidthMm + c.HeightMm * c.HeightMm) / 25.4;
            return Math.Min(diagonal.Maximum, Math.Max(diagonal.Minimum, (decimal)inches));
        }

        private void CaptureEdits()
        {
            if (loading || config == null || displays == null || selected.SelectedIndex < 0) return;
            Calibration c = config.Screens[displays[selected.SelectedIndex].Id];
            c.WidthMm = (double)width.Value;
            c.HeightMm = (double)height.Value;
            c.LeftMm = (double)left.Value;
            c.TopMm = (double)top.Value;
        }

        private void MeasurementChanged(object sender, EventArgs e)
        {
            if (loading) return;
            CaptureEdits();
            loading = true;
            double inches = Math.Sqrt((double)(width.Value * width.Value + height.Value * height.Value)) / 25.4;
            diagonal.Value = Math.Min(diagonal.Maximum, Math.Max(diagonal.Minimum, (decimal)inches));
            loading = false;
            canvas.Invalidate();
            Dirty();
        }

        private void DiagonalChanged(object sender, EventArgs e)
        {
            if (loading || selected.SelectedIndex < 0 || displays == null) return;
            Display d = displays[selected.SelectedIndex];
            loading = true;
            width.Value = (decimal)Panel.WidthFromDiagonal((double)diagonal.Value, d.Pixels);
            height.Value = (decimal)Panel.HeightFromDiagonal((double)diagonal.Value, d.Pixels);
            loading = false;
            CaptureEdits();
            canvas.Fit();
            Dirty();
        }

        private void ChooseReference()
        {
            int index = selected.SelectedIndex;
            if (index < 0 || displays.Length < 2) return;
            if (displays.Length == 2) { AlignByLine(index, 1 - index); return; }
            var menu = new ContextMenuStrip { ShowImageMargin = false, Font = Theme.Body, BackColor = Theme.Surface, ForeColor = Theme.Ink, Renderer = new ScreenPicker.MenuRenderer() };
            for (int i = 0; i < displays.Length; i++)
            {
                if (i == index) continue;
                int anchor = i;
                menu.Items.Add("Match to " + (i + 1) + "   " + displays[i].Name, null,
                    delegate { BeginInvoke((MethodInvoker)delegate { AlignByLine(index, anchor); }); });
            }
            menu.Closed += delegate { BeginInvoke((MethodInvoker)menu.Dispose); };
            menu.Show(guide, new Point(0, guide.Height));
        }

        private void AlignByLine(int index, int anchor)
        {
            // Display bounds may have changed while the editor was open.
            Display[] current = Displays.Enumerate();
            if (!StillConnected(displays[index], current) || !StillConnected(displays[anchor], current))
            {
                SetMessage("The display layout changed. Choose Re-detect before aligning.", MessageTone.Caution);
                return;
            }
            double? result = AlignmentGuide.Measure(this, displays, config, index, anchor, out bool applyNow);
            if (!result.HasValue) return;
            if (Math.Abs(result.Value) > 10000)
            {
                SetMessage("This offset exceeds 10,000 mm. Move the reference screen closer to zero.", MessageTone.Error);
                return;
            }
            Calibration panel = config.Screens[displays[index].Id];
            if (panel.TopMm != result.Value)
            {
                panel.TopMm = result.Value;
                LoadSelection();
                canvas.Fit();
                Dirty();
            }
            if (applyNow) ApplyLayout();
        }

        private static bool StillConnected(Display expected, Display[] current)
        {
            foreach (Display display in current)
                if (String.Equals(display.Id, expected.Id, StringComparison.OrdinalIgnoreCase) &&
                    display.Pixels.Equals(expected.Pixels)) return true;
            return false;
        }

        private void AlignScreens(string alignment)
        {
            if (displays == null || displays.Length == 0 || config == null) return;
            CaptureEdits();
            double maxHeight = 0;
            foreach (Display d in displays) maxHeight = Math.Max(maxHeight, config.Screens[d.Id].HeightMm);
            foreach (Display d in displays)
            {
                Calibration c = config.Screens[d.Id];
                c.TopMm = alignment == "Top" ? 0 : (maxHeight - c.HeightMm) / (alignment == "Center" ? 2 : 1);
            }
            LoadSelection();
            canvas.Fit();
            Dirty();
        }

        private void Dirty()
        {
            SetMessage("Unapplied changes. Apply when the layout matches your desk.", MessageTone.Caution);
        }

        private void OptionChanged(object sender, EventArgs e)
        {
            if (!loading) Dirty();
        }

        private void ImportLayout()
        {
            using (var dialog = new OpenFileDialog { Title = "Import a Seamless Mice layout", Filter = "Layout files (*.ini)|*.ini|All files (*.*)|*.*" })
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    try
                    {
                        config = Configuration.Read(dialog.FileName);
                        configurationError = null;
                        loading = true;
                        enabled.Checked = config.Enabled;
                        fullscreen.Checked = config.PauseFullscreen;
                        loading = false;
                        LoadScreens();
                        Dirty();
                    }
                    catch (Exception error)
                    {
                        Diagnostics.Error("Layout import failed", error);
                        loading = false;
                        SetMessage(error.Message, MessageTone.Error);
                    }
        }

        private void ApplyLayout()
        {
            try
            {
                CaptureEdits();
                config.Enabled = enabled.Checked;
                config.PauseFullscreen = fullscreen.Checked;
                if (displays == null || displays.Length == 0) throw new InvalidOperationException("No screens are connected.");
                config.MakeLayout(displays);
                config.Save(Configuration.DefaultPath);
                if (startup.Checked != initialStartup)
                    using (RegistryKey run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                    {
                        if (startup.Checked) run.SetValue("SeamlessMice", "\"" + Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SeamlessMice.exe") + "\" --background");
                        else run.DeleteValue("SeamlessMice", false);
                        initialStartup = startup.Checked;
                    }
                configurationError = null;
                IntPtr engine = Native.FindWindowW(Native.WindowClass, null);
                if (engine == IntPtr.Zero)
                    Process.Start(new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SeamlessMice.exe"), "--background") { UseShellExecute = false });
                else Native.PostMessageW(engine, Native.WM_APP_RELOAD, IntPtr.Zero, IntPtr.Zero);
                SetMessage("Saved. " + (config.Enabled ? "The engine will apply the layout." : "Correction is disabled."), MessageTone.Accent);
            }
            catch (Exception error)
            {
                Diagnostics.Error("Could not apply the layout", error);
                SetMessage(error.Message, MessageTone.Error);
            }
        }

        private void OpenDiagnosticsLog()
        {
            try
            {
                Diagnostics.Info("Diagnostics log opened from settings.");
                Process.Start(new ProcessStartInfo(Diagnostics.LogPath) { UseShellExecute = true });
            }
            catch (Exception error)
            {
                Diagnostics.Error("Could not open the diagnostics log", error);
                SetMessage(error.Message, MessageTone.Error);
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            Native.EnableDpi();
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) { Diagnostics.Error("Unhandled exception", e.ExceptionObject as Exception); };
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { Diagnostics.Error("UI thread exception", e.Exception); };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 1 && args[0] == "--editor-checks") return EditorChecks.Run();
            if (args.Length == 2 && args[0] == "--dpi-checks" && Int32.TryParse(args[1], out int screenIndex))
                return CheckMonitorScale(screenIndex);
            if (args.Length >= 2 && args[0] == "--preview")
            {
                int previewDpi = 0;
                for (int i = 2; i < args.Length; i++)
                {
                    string arg = args[i];
                    string scaleText = arg.StartsWith("--scale=", StringComparison.Ordinal) ? arg.Substring(8) : arg;
                    int percent;
                    if (arg == "preferences") continue;
                    if (arg == "dark") Theme.SetPreference(ThemePreference.Dark);
                    else if (arg == "light") Theme.SetPreference(ThemePreference.Light);
                    else if (arg == "system") Theme.SetPreference(ThemePreference.System);
                    else if (Int32.TryParse(scaleText, out percent) && percent >= 50 && percent <= 400) previewDpi = (int)Math.Round(96.0 * percent / 100.0);
                    else return 2;
                }
                using (var form = new SettingsForm())
                {
                    // Render this application's own controls offscreen, without desktop capture.
                    form.ShowInTaskbar = false;
                    form.Opacity = 0;
                    form.Show();
                    if (previewDpi > 0) form.ApplyDpiChange(previewDpi);
                    if (Array.IndexOf(args, "preferences") >= 2) form.ShowPreferences(true);
                    form.PerformLayout();
                    Application.DoEvents();
                    using (var bitmap = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                        bitmap.Save(args[1]);
                    }
                }
                return 0;
            }
            bool owner;
            using (var mutex = new Mutex(true, @"Local\SeamlessMice.Settings.v1", out owner))
            {
                if (!owner)
                {
                    IntPtr existing = Native.FindWindowW(null, "Seamless Mice - Settings");
                    if (existing != IntPtr.Zero) Native.SetForegroundWindow(existing);
                    return 0;
                }
                Diagnostics.Info("Settings started.");
                using (var editor = new SettingsForm())
                {
                    editor.Shown += delegate { editor.MaybeCheckForUpdates(); };
                    Application.Run(editor);
                }
            }
            return 0;
        }
    }
}
