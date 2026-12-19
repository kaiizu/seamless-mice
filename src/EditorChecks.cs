using System;
using System.Drawing;
using System.Windows.Forms;

namespace SeamlessMice
{
    internal sealed partial class SettingsForm
    {
        // Opt-in test for an interactive desktop. No Apply, update checks or tray engine.
        internal static int CheckMonitorScale(int start)
        {
            Screen[] screens = Screen.AllScreens;
            if (start < 0 || start >= screens.Length) return 2;
            using (var editor = new SettingsForm { Opacity = 0, ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual, Location = screens[start].WorkingArea.Location })
            {
                editor.Show();
                Application.DoEvents();
                var sizes = new System.Collections.Generic.Dictionary<string, Size>();
                for (int i = 0; i < screens.Length * 3; i++)
                {
                    Screen screen = screens[(start + i) % screens.Length];
                    editor.Location = screen.WorkingArea.Location;
                    Application.DoEvents();
                    int dpi = Native.WindowDpi(editor.Handle);
                    if (Screen.FromHandle(editor.Handle).DeviceName != screen.DeviceName || dpi != Theme.Dpi ||
                        Math.Abs(editor.Font.Size - 10f * dpi / 72f) > 0.1f) return 3;
                    foreach (bool settings in new[] { true, false })
                    {
                        editor.ShowPreferences(settings);
                        Application.DoEvents();
                        Button button = settings ? editor.back : editor.apply;
                        var bounds = editor.RectangleToClient(button.Parent.RectangleToScreen(button.Bounds));
                        if (!button.Visible || !editor.ClientRectangle.Contains(bounds) ||
                            Math.Abs(button.Height - Theme.Scaled(34)) > 3) return 4;
                    }
                    Size previous;
                    if (sizes.TryGetValue(screen.DeviceName, out previous) &&
                        (Math.Abs(previous.Width - editor.ClientSize.Width) > 1 ||
                         Math.Abs(previous.Height - editor.ClientSize.Height) > 1)) return 5;
                    sizes[screen.DeviceName] = editor.ClientSize;
                }
            }
            return 0;
        }
    }

    internal static class EditorChecks
    {
        private static readonly string[] PickerItems = { "one", "two" };

        private static void CheckGuides(Calibration laptop, Calibration desktop)
        {
            var left = new Display { Pixels = new PixelRect(-2560, -100, 0, 1500) };
            var right = new Display { Pixels = new PixelRect(0, 0, 1920, 1080) };
            double level = AlignmentGuide.Level(laptop, desktop);
            if (level != 167.5) throw new Exception("Guide must start halfway through the shared height.");
            using (var a = new AlignmentGuide(left, 0, laptop, level, false))
            using (var b = new AlignmentGuide(right, 1, desktop, level, true))
            {
                if (a.AlignedTop(b, 60, 0) != 60) throw new Exception("Untouched guides must preserve precision.");
                a.MoveLine(800);
                b.MoveLine(540);
                if (a.AlignedTop(b, 60, 0) != 60.5) throw new Exception("Mixed density alignment failed.");
                a.MoveLine(1200);
                b.MoveLine(270);
                if (a.AlignedTop(b, 60, -10) != -87.2) throw new Exception("Negative guide offset failed.");
                a.MoveLine(-10);
                b.MoveLine(1200);
                if (a.AlignedTop(b, 60, 0) != 335.7) throw new Exception("Guide bounds failed.");
            }
            if (laptop.TopMm != 60 || desktop.TopMm != 0) throw new Exception("Preview modified the layout.");
        }

        private static void CheckUpdates()
        {
            const string digest = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
            string json = "{\"tag_name\":\"v1.2.3\",\"prerelease\":false,\"draft\":false,\"assets\":[" +
                "{\"name\":\"SeamlessMice-1.2.3-x64.msi\",\"digest\":\"sha256:" + digest + "\"}," +
                "{\"name\":\"SeamlessMice-1.2.3-windows-x64.zip\",\"digest\":\"sha256:" + digest + "\"}]}";
            byte[] data = System.Text.Encoding.UTF8.GetBytes(json);
            var old = new Version(1, 2, 2, 0);
            if (Updates.Parse(data, new Version(1, 2, 3, 0), true) != null ||
                Updates.Parse(data, new Version(1, 3, 0, 0), false) != null)
                throw new Exception("Same or older release offered.");
            if (Updates.Parse(data, old, true).Url != Updates.Releases + "/download/v1.2.3/SeamlessMice-1.2.3-x64.msi" ||
                Updates.Parse(data, old, false).Name != "SeamlessMice-1.2.3-windows-x64.zip")
                throw new Exception("Wrong update package.");
            foreach (string bad in new[] { json.Replace("false", "true"), json.Replace("v1.2.3", "../test"), json.Replace("sha256:", "md5:") })
            {
                try { Updates.Parse(System.Text.Encoding.UTF8.GetBytes(bad), old, true); throw new Exception("Invalid release accepted."); }
                catch (System.IO.InvalidDataException) { }
            }
            Updates.Verify(Array.Empty<byte>(), digest);
            try { Updates.Verify(new byte[] { 1 }, digest); throw new Exception("Corrupted update accepted."); }
            catch (System.IO.InvalidDataException) { }
            long day = TimeSpan.TicksPerDay;
            if (SettingsForm.CheckDue(day, day + 1) || !SettingsForm.CheckDue(day, day * 2) ||
                !SettingsForm.CheckDue(0, day) || !SettingsForm.CheckDue(day + 1, day))
                throw new Exception("Daily check interval failed.");
        }

        internal static int Run()
        {
            try
            {
                CheckUpdates();
                var config = new Configuration();
                config.Screens["a"] = new Calibration { WidthMm = 345, HeightMm = 215, LeftMm = 0, TopMm = 60 };
                config.Screens["b"] = new Calibration { WidthMm = 597, HeightMm = 336, LeftMm = 345, TopMm = 0 };
                CheckGuides(config.Screens["a"], config.Screens["b"]);
                LayoutCanvas.CheckSnapGuides();
                using (var canvas = new LayoutCanvas { Config = config, Displays = new[] { new Display { Id = "a" }, new Display { Id = "b" } }, Selected = 0 })
                {
                    canvas.Nudge(1, 0, false);
                    if (config.Screens["a"].LeftMm != 1) throw new Exception("Right arrow must move 1 mm.");
                    canvas.Nudge(0, -1, true);
                    if (config.Screens["a"].TopMm != 50) throw new Exception("Shift+up must move 10 mm.");
                    canvas.DragTo(-33.34, 12.25, false);
                    if (config.Screens["a"].LeftMm != -33.3 || config.Screens["a"].TopMm != 12.2) throw new Exception("Drag coordinate precision failed.");
                    canvas.DragTo(-0.1, 0.2, true);
                    if (config.Screens["a"].LeftMm != 0 || config.Screens["a"].TopMm != 0) throw new Exception("Edge snapping failed.");
                    canvas.Nudge(-1, 0, true);
                    if (config.Screens["a"].LeftMm != -10) throw new Exception("Shift+left failed.");
                }
                using (var field = new NumericField { Minimum = 0, Maximum = 100, DecimalPlaces = 1, Increment = 1 })
                {
                    field.Value = 10.5m;
                    if (field.Value != 10.5m) throw new Exception("Numeric field value failed.");
                    field.Value = 200m;
                    if (field.Value != 100m) throw new Exception("Numeric field maximum failed.");
                }
                using (var picker = new ScreenPicker())
                {
                    bool changed = false;
                    picker.SelectedIndexChanged += delegate { changed = true; };
                    picker.SetItems(PickerItems);
                    picker.SelectedIndex = 1;
                    if (picker.SelectedIndex != 1 || !changed) throw new Exception("Screen picker selection failed.");
                }
                // DPI scaling rebuilds the shared fonts at the monitor scale (150% here)
                // and the canvas recreates its own fonts/pens without throwing.
                Font[] replaced = Theme.SetDpi(144);
                try
                {
                    // 10 pt at 150% = 20 px; pixel units keep GDI from rescaling by the system DPI.
                    if (Theme.Body.Unit != GraphicsUnit.Pixel || Math.Abs(Theme.Body.Size - 20f) > 0.01f || Math.Abs(Theme.Scale - 1.5f) > 0.001f)
                        throw new Exception("Theme fonts did not scale to 150%.");
                    LayoutCanvas.CheckSnapGuides();
                }
                finally
                {
                    Font[] back = Theme.SetDpi(96);
                    Theme.DisposeFonts(back);
                    Theme.DisposeFonts(replaced);
                }
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }
    }

    internal sealed partial class LayoutCanvas
    {
        internal static void CheckSnapGuides()
        {
            var config = new Configuration();
            config.Screens["a"] = new Calibration { WidthMm = 300, HeightMm = 200, LeftMm = -400, TopMm = 50 };
            config.Screens["b"] = new Calibration { WidthMm = 600, HeightMm = 340, LeftMm = 0, TopMm = 0 };
            Calibration a = config.Screens["a"];
            using (var canvas = new LayoutCanvas { Config = config, Displays = new[] { new Display { Id = "a", Name = "A" }, new Display { Id = "b", Name = "B" } }, Selected = 0 })
            {
                int events = 0;
                canvas.LayoutChanged += delegate { events++; };

                canvas.DragTo(-400, 2.4, true);
                Expect(a.TopMm == 0 && canvas.GuidesAre(true, false, false), "Top-to-top snap must show only the top guide.");
                Expect(canvas.guides[GuideTop].Y == 0 && canvas.guides[GuideTop].MinX == -400 && canvas.guides[GuideTop].MaxX == 600, "Guide must span both aligned screens.");
                canvas.DragTo(-400, 137, true);
                Expect(a.TopMm == 140 && canvas.GuidesAre(false, false, true), "Bottom-to-bottom snap must show only the bottom guide.");
                canvas.DragTo(-400, 72.5, true);
                Expect(a.TopMm == 70 && canvas.GuidesAre(false, true, false), "Centre snap must show only the centre guide.");
                canvas.DragTo(-400, -203, true);
                Expect(a.TopMm == -200 && canvas.GuidesAre(false, false, true), "Bottom-to-top adjacency must show the bottom guide.");
                canvas.DragTo(-400, 336.6, true);
                Expect(a.TopMm == 340 && canvas.GuidesAre(true, false, false), "Top-to-bottom adjacency must show the top guide.");
                canvas.DragTo(-400, 2.4, false);
                Expect(a.TopMm == 2.4 && canvas.GuidesAre(false, false, false), "Alt (no snap) must show no guides.");
                canvas.DragTo(-400, 0, false);
                Expect(canvas.GuidesAre(false, false, false), "Alt must hide guides even when edges happen to line up.");
                Expect(events == 7, "Every DragTo outside a drag must raise LayoutChanged.");

                // A drag (starting at top 25) reports an unchanged layout once, then only real changes.
                canvas.DragTo(-400, 25, false);
                canvas.originalLeft = a.LeftMm;
                canvas.originalTop = a.TopMm;
                canvas.dragging = true;
                canvas.dragEmitted = false;
                events = 0;
                canvas.DragTo(-400, 1, true);
                canvas.DragTo(-400, 1.5, true);
                Expect(events == 1 && a.TopMm == 0, "Repeated identical drag positions must raise LayoutChanged once.");
                canvas.DragTo(-400, 30, true);
                Expect(events == 2 && a.TopMm == 30, "A real move must raise LayoutChanged.");
                canvas.DragTo(-400, 0.5, true);
                canvas.OnKeyDown(new KeyEventArgs(Keys.Menu | Keys.Alt));
                Expect(canvas.GuidesAre(false, false, false), "Pressing Alt mid-drag must hide guides.");
                canvas.OnKeyUp(new KeyEventArgs(Keys.Menu));
                Expect(canvas.GuidesAre(true, false, false) && a.TopMm == 0, "Releasing Alt must restore guides without moving.");

                // Escape restores the original position and drops the guides.
                canvas.OnKeyDown(new KeyEventArgs(Keys.Escape));
                Expect(!canvas.dragging && a.TopMm == 25 && canvas.GuidesAre(false, false, false), "Escape must cancel the drag and clear guides.");

                // Losing capture ends the drag and drops the guides.
                canvas.dragging = true;
                canvas.DragTo(-400, 1, true);
                canvas.OnMouseCaptureChanged(EventArgs.Empty);
                Expect(!canvas.dragging && canvas.GuidesAre(false, false, false), "Capture loss must clear guides.");

                // Rendering: the guide is drawn only while dragging, in the accent colour.
                canvas.Size = new Size(520, 300);
                using (var bitmap = new Bitmap(520, 300))
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    canvas.OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, 520, 300)));
                    canvas.dragging = true;
                    canvas.DragTo(-400, 1, true);
                    float x1, x2, y;
                    canvas.GuideLine(GuideTop, out x1, out x2, out y);
                    Expect(!AccentInOverhang(bitmap, x1, y), "Guide pixels must not exist before the drag repaint.");
                    canvas.OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, 520, 300)));
                    Expect(AccentInOverhang(bitmap, x1, y), "Dragging must paint the dashed guide.");
                    canvas.dragging = false;
                    canvas.ClearGuides();
                }
            }
        }

        private bool GuidesAre(bool top, bool center, bool bottom)
        {
            return guides[GuideTop].On == top && guides[GuideCenter].On == center && guides[GuideBottom].On == bottom;
        }

        // The overhang left of the leftmost aligned screen holds only grid dots and the guide.
        private static bool AccentInOverhang(Bitmap bitmap, float x1, float y)
        {
            int accent = Theme.Accent.ToArgb(), row = (int)y;
            int end = (int)(x1 + Theme.Scaled(14f)) - 3;
            for (int x = Math.Max(0, (int)Math.Ceiling(x1)); x < end && x < bitmap.Width; x++)
                if (row >= 0 && row < bitmap.Height && bitmap.GetPixel(x, row).ToArgb() == accent) return true;
            return false;
        }

        private static void Expect(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
