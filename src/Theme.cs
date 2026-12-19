using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SeamlessMice
{
    internal enum ThemePreference { System, Light, Dark }

    // Shared visual tokens for the settings editor. Native WinForms only; no UI framework.
    internal static class Theme
    {
        internal static bool IsDark { get; private set; }
        internal static ThemePreference Preference { get; private set; }

        internal static Color Page, Surface, SurfaceHover, Ink, Muted, Accent, AccentHover, AccentDown,
            AccentSoft, Border, BorderStrong, CanvasGrid, PanelEdge, PanelFill, Badge, Caution, Error,
            PrimaryFill, PrimaryFillHover, PrimaryFillDown, PrimaryText;

        // Fonts are rebuilt for the current DPI (see SetDpi): the editor designs at
        // 96 DPI logical units and SettingsForm scales the control tree itself,
        // because AutoScaleMode.Dpi on .NET Framework inverts the scale when a
        // PerMonitorV2 window moves to a higher-DPI monitor.
        private static Font body, small, title, emphasis;

        internal static Font Body { get { return body; } }
        internal static Font Small { get { return small; } }
        internal static Font Title { get { return title; } }
        internal static Font Emphasis { get { return emphasis; } }
        internal static int Dpi { get; private set; }
        internal static float Scale { get; private set; }

        static Theme()
        {
            Dpi = 96;
            Scale = 1f;
            SetDpi(96);
            SetPreference(UiSettings.ReadPreference());
        }

        // Rebuilds the shared fonts for a monitor DPI and returns the replaced set
        // (still referenced by controls until the caller reassigns and disposes them).
        internal static Font[] SetDpi(int dpi)
        {
            if (dpi <= 0) dpi = 96;
            if (body != null && dpi == Dpi) return Array.Empty<Font>();
            var replaced = new[] { body, small, title, emphasis };
            Dpi = dpi;
            Scale = dpi / 96f;
            body = CreateFont(10f);
            small = CreateFont(9.5f);
            title = CreateSemibold(19f);
            emphasis = CreateSemibold(10f);
            return replaced;
        }

        // Fonts are sized in pixels for the monitor DPI. A point size would be converted
        // again by GDI with the system (logon) DPI, double-scaling on a high-DPI primary.
        internal static float FontPixels(float points) { return points * 96f / 72f * Scale; }

        internal static Font CreateFont(float points, FontStyle style = FontStyle.Regular)
        {
            return new Font("Segoe UI", FontPixels(points), style, GraphicsUnit.Pixel);
        }

        internal static Font CreateSemibold(float points)
        {
            float size = FontPixels(points);
            var candidate = new Font("Segoe UI Variable Display", size, FontStyle.Bold, GraphicsUnit.Pixel);
            if (candidate.FontFamily.Name == "Segoe UI Variable Display") return candidate;
            candidate.Dispose();
            candidate = new Font("Segoe UI Semibold", size, FontStyle.Regular, GraphicsUnit.Pixel);
            if (candidate.FontFamily.Name == "Segoe UI Semibold") return candidate;
            candidate.Dispose();
            return new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        internal static void DisposeFonts(Font[] fonts)
        {
            if (fonts == null) return;
            foreach (Font font in fonts) if (font != null) font.Dispose();
        }

        internal static int Scaled(int logical) { return (int)Math.Round(logical * Scale); }
        internal static float Scaled(float logical) { return logical * Scale; }
        internal static Padding ScaledPadding(Padding padding) { return ScalePadding(padding, Scale); }
        internal static Padding ScalePadding(Padding padding, float factor)
        {
            return new Padding((int)Math.Round(padding.Left * factor), (int)Math.Round(padding.Top * factor),
                (int)Math.Round(padding.Right * factor), (int)Math.Round(padding.Bottom * factor));
        }

        internal static void SetPreference(ThemePreference preference)
        {
            Preference = preference;
            ApplyPalette(preference == ThemePreference.Dark ||
                (preference == ThemePreference.System && SystemPrefersDark()));
        }

        internal static bool SystemPrefersDark()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key == null) return false;
                    object apps = key.GetValue("AppsUseLightTheme");
                    if (apps is int) return (int)apps == 0;
                    object system = key.GetValue("SystemUsesLightTheme");
                    if (system is int) return (int)system == 0;
                }
            }
            catch (Exception error) { Diagnostics.Warn("Could not read the Windows theme preference", error); }
            return false;
        }

        private static void ApplyPalette(bool dark)
        {
            IsDark = dark;
            if (dark)
            {
                Page = Color.FromArgb(32, 32, 32);
                Surface = Color.FromArgb(43, 43, 43);
                SurfaceHover = Color.FromArgb(52, 52, 52);
                Ink = Color.FromArgb(242, 242, 242);
                Muted = Color.FromArgb(163, 163, 163);
                Accent = Color.FromArgb(78, 184, 175);
                AccentHover = Color.FromArgb(102, 203, 193);
                AccentDown = Color.FromArgb(62, 165, 156);
                AccentSoft = Color.FromArgb(36, 63, 62);
                Border = Color.FromArgb(62, 62, 62);
                BorderStrong = Color.FromArgb(92, 92, 92);
                CanvasGrid = Color.FromArgb(58, 58, 58);
                PanelEdge = Color.FromArgb(110, 110, 110);
                PanelFill = Color.FromArgb(50, 50, 50);
                Badge = Color.FromArgb(62, 62, 62);
                Caution = Color.FromArgb(245, 196, 99);
                Error = Color.FromArgb(255, 120, 110);
                PrimaryFill = Color.FromArgb(20, 122, 116);
                PrimaryFillHover = Color.FromArgb(24, 140, 133);
                PrimaryFillDown = Color.FromArgb(15, 103, 98);
                PrimaryText = Color.White;
            }
            else
            {
                Page = Color.FromArgb(243, 243, 243);
                Surface = Color.White;
                SurfaceHover = Color.FromArgb(245, 245, 245);
                Ink = Color.FromArgb(27, 27, 27);
                Muted = Color.FromArgb(95, 95, 95);
                Accent = Color.FromArgb(12, 105, 104);
                AccentHover = Color.FromArgb(10, 91, 90);
                AccentDown = Color.FromArgb(8, 78, 77);
                AccentSoft = Color.FromArgb(230, 244, 242);
                Border = Color.FromArgb(229, 229, 229);
                BorderStrong = Color.FromArgb(191, 191, 191);
                CanvasGrid = Color.FromArgb(226, 226, 226);
                PanelEdge = Color.FromArgb(160, 160, 160);
                PanelFill = Color.FromArgb(250, 250, 250);
                Badge = Color.FromArgb(235, 235, 235);
                Caution = Color.FromArgb(154, 97, 0);
                Error = Color.FromArgb(196, 43, 28);
                PrimaryFill = Accent;
                PrimaryFillHover = AccentHover;
                PrimaryFillDown = AccentDown;
                PrimaryText = Color.White;
            }
        }

        internal enum ButtonRole { Command, Header, Alignment, Primary }

        internal static Button CreateButton(string text, ButtonRole role = ButtonRole.Command)
        {
            var button = new Button
            {
                Text = text,
                Tag = role,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                Margin = Padding.Empty,
                Font = role == ButtonRole.Primary ? Emphasis : Body
            };
            StyleButton(button);
            return button;
        }

        internal static GraphicsPath RoundRect(RectangleF bounds, float radius)
        {
            float limit = Math.Min(bounds.Width, bounds.Height) / 2;
            if (radius > limit) radius = limit;
            var path = new GraphicsPath();
            if (radius <= 0.5f) { path.AddRectangle(bounds); return path; }
            float diameter = radius * 2;
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static void RoundRegion(Control control, float radius)
        {
            if (control.Width <= 1 || control.Height <= 1) return;
            using (var path = RoundRect(new RectangleF(0, 0, control.Width, control.Height), radius))
            {
                Region previous = control.Region;
                control.Region = new Region(path);
                if (previous != null) previous.Dispose();
            }
        }

        // WinForms handles focus, keyboard activation, disabled and pressed states.
        internal static void StyleButton(Button button)
        {
            var role = (ButtonRole)button.Tag;
            bool primary = role == ButtonRole.Primary;
            bool header = role == ButtonRole.Header;
            int width = primary ? 144 : header ? 104 : role == ButtonRole.Alignment ? 84 : 112;
            button.MinimumSize = new Size(Scaled(width), Scaled(34));
            button.Padding = new Padding(Scaled(6), 0, Scaled(6), 0);
            button.BackColor = primary ? PrimaryFill : header ? Page : Surface;
            button.ForeColor = primary ? PrimaryText : Ink;
            button.FlatAppearance.BorderSize = primary || header ? 0 : 1;
            button.FlatAppearance.BorderColor = BorderStrong;
            button.FlatAppearance.MouseOverBackColor = primary ? PrimaryFillHover : header ? Surface : SurfaceHover;
            button.FlatAppearance.MouseDownBackColor = primary ? PrimaryFillDown : Border;
        }
    }

    // Persists editor-only preferences beside the calibration file.
    internal static class UiSettings
    {
        private static string FilePath
        {
            get
            {
                string folder = Path.GetDirectoryName(Path.GetFullPath(Configuration.DefaultPath));
                return Path.Combine(folder, "editor.ini");
            }
        }

        internal static bool AutoCheck { get; set; }
        internal static long LastCheckUtcTicks { get; set; }

        internal static ThemePreference ReadPreference()
        {
            var preference = ThemePreference.System;
            try
            {
                if (!File.Exists(FilePath) || new FileInfo(FilePath).Length > 4096) return preference;
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    string line = raw.Trim();
                    if (line == "theme=dark") preference = ThemePreference.Dark;
                    if (line == "theme=light") preference = ThemePreference.Light;
                    if (line == "auto_check=1") AutoCheck = true;
                    long ticks;
                    if (line.StartsWith("last_check=", StringComparison.Ordinal) &&
                        Int64.TryParse(line.Substring(11), System.Globalization.NumberStyles.None,
                            System.Globalization.CultureInfo.InvariantCulture, out ticks)) LastCheckUtcTicks = ticks;
                }
            }
            catch (Exception error) { Diagnostics.Warn("Could not read editor preferences", error); }
            return preference;
        }

        internal static bool SavePreference(ThemePreference preference)
        {
            try
            {
                string path = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string text = "theme=" + (preference == ThemePreference.Dark ? "dark" : preference == ThemePreference.Light ? "light" : "system") +
                    "\r\nauto_check=" + (AutoCheck ? "1" : "0") + "\r\nlast_check=" +
                    LastCheckUtcTicks.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\r\n";
                File.WriteAllText(path + ".tmp", text);
                if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
                else File.Move(path + ".tmp", path);
                return true;
            }
            catch (Exception error) { Diagnostics.Warn("Could not save editor preferences", error); return false; }
        }
    }

    // A flat surface with a one-pixel border.
    internal sealed class CardPanel : System.Windows.Forms.Panel
    {
        internal CardPanel()
        {
            DoubleBuffered = true;
            BackColor = Theme.Surface;
            Padding = new Padding(18, 14, 18, 14);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width <= 1 || Height <= 1) return;
            using (var border = new Pen(Theme.Border))
                e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }
    }
}
