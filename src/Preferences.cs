using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SeamlessMice
{
    internal sealed partial class SettingsForm
    {
        private readonly Control layoutPage, preferences;
        private readonly Button settingsButton = Theme.CreateButton("Settings", Theme.ButtonRole.Header);
        private readonly Button back = Theme.CreateButton("Back to layout", Theme.ButtonRole.Primary);
        private readonly Button check = Theme.CreateButton("Check now");
        private readonly Button download = Theme.CreateButton("Download");
        private readonly Label updateStatus = new Label();
        private readonly CancellationTokenSource closing = new CancellationTokenSource();
        private Updates.Package available;

        private TableLayoutPanel BuildPreferences()
        {
            var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 3, Visible = false };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 540));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 510));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 18, 24, 18) };
            var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 12 };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 48, 32, 32, 32, 34, 48, 42, 32, 26, 40, 48, 46 })
                rows.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            rows.Controls.Add(new Label { Text = "Settings", Font = Theme.Title, Dock = DockStyle.Fill }, 0, 0);
            enabled.Text = "Match cursor height";
            fullscreen.Text = "Pause correction in full-screen apps";
            startup.Text = "Start with Windows";
            using (RegistryKey run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                initialStartup = run != null && run.GetValue("SeamlessMice") != null;
            startup.Checked = initialStartup;
            int row = 1;
            foreach (CheckBox option in new[] { enabled, fullscreen, startup })
            {
                option.Dock = DockStyle.Fill;
                option.CheckedChanged += OptionChanged;
                rows.Controls.Add(option, 0, row++);
            }
            rows.Controls.Add(Note("Use Apply layout to save these three options."), 0, 4);
            var diagnostics = Theme.CreateButton("Diagnostics");
            diagnostics.Click += delegate { OpenDiagnosticsLog(); };
            rows.Controls.Add(Actions(themeToggle, diagnostics), 0, 5);
            rows.Controls.Add(new Label { Text = "Updates    /    Version " + Updates.Current.ToString(3),
                Font = Theme.Emphasis, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 6);
            var automatic = new CheckBox { Text = "Automatically check for updates", Dock = DockStyle.Fill, Checked = UiSettings.AutoCheck };
            automatic.CheckedChanged += delegate
            {
                UiSettings.AutoCheck = automatic.Checked;
                if (!UiSettings.SavePreference(Theme.Preference))
                {
                    updateStatus.Text = "Could not save this preference. Check folder permissions.";
                    return;
                }
                if (automatic.Checked) MaybeCheckForUpdates();
            };
            rows.Controls.Add(automatic, 0, 7);
            rows.Controls.Add(Note("Checks GitHub when the editor opens, at most once a day."), 0, 8);
            updateStatus.Text = "Only stable releases are offered.";
            updateStatus.Dock = DockStyle.Fill;
            updateStatus.TextAlign = ContentAlignment.MiddleLeft;
            rows.Controls.Add(updateStatus, 0, 9);
            check.Click += async delegate { await CheckForUpdates(); };
            download.Visible = false;
            download.Click += async delegate { await DownloadUpdate(); };
            var releases = Theme.CreateButton("GitHub releases");
            releases.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo(Updates.Releases) { UseShellExecute = true }); }
                catch (Exception error) { Diagnostics.Warn("Opening GitHub failed", error); updateStatus.Text = "Could not open GitHub."; }
            };
            rows.Controls.Add(Actions(check, releases, download), 0, 10);
            back.Anchor = AnchorStyles.Right;
            back.Click += delegate { ShowPreferences(false); };
            rows.Controls.Add(back, 0, 11);
            card.Controls.Add(rows);
            page.Controls.Add(card, 1, 1);
            return page;
        }

        private static Label Note(string text)
        {
            return new Label { Text = text, Font = Theme.Small, Tag = "muted", Dock = DockStyle.Fill };
        }

        private static FlowLayoutPanel Actions(params Button[] buttons)
        {
            var group = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            foreach (Button button in buttons)
            {
                button.Margin = new Padding(0, 0, 8, 0);
                group.Controls.Add(button);
            }
            return group;
        }

        private void ShowPreferences(bool show)
        {
            layoutPage.Visible = !show;
            preferences.Visible = show;
            AcceptButton = show ? back : apply;
            if (show) enabled.Focus();
            else { canvas.Fit(); settingsButton.Focus(); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && preferences.Visible) { ShowPreferences(false); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closing.Cancel();
            closing.Dispose();
            base.OnFormClosed(e);
        }

        internal static bool CheckDue(long last, long now)
        {
            return last <= 0 || last > now || now - last >= TimeSpan.TicksPerDay;
        }

        private async void MaybeCheckForUpdates()
        {
            if (UiSettings.AutoCheck && CheckDue(UiSettings.LastCheckUtcTicks, DateTime.UtcNow.Ticks))
                await CheckForUpdates();
        }

        private async Task CheckForUpdates()
        {
            if (!check.Enabled) return;
            check.Enabled = false;
            updateStatus.Text = "Checking GitHub releases…";
            var token = closing.Token;
            try
            {
                UiSettings.LastCheckUtcTicks = DateTime.UtcNow.Ticks;
                if (UiSettings.AutoCheck) UiSettings.SavePreference(Theme.Preference);
                var result = await Task.Run(() => Updates.Check(token), token);
                if (token.IsCancellationRequested) return;
                available = result;
                settingsButton.Text = result == null ? "Settings" : "Settings · Update";
                updateStatus.Text = result == null ? "No newer stable release is available." : "Version " + result.VersionText + " is available.";
                download.Visible = result != null;
            }
            catch (Exception error)
            {
                if (token.IsCancellationRequested) return;
                Diagnostics.Warn("Release check failed", error);
                updateStatus.Text = "Check failed. Try again or open GitHub releases.";
            }
            finally { if (!token.IsCancellationRequested) check.Enabled = true; }
        }

        private async Task DownloadUpdate()
        {
            if (!check.Enabled || available == null) return;
            var token = closing.Token;
            check.Enabled = download.Enabled = false;
            updateStatus.Text = "Downloading and verifying " + available.Name + "…";
            try
            {
                string file = await Task.Run(() => Updates.Download(available, token), token);
                if (token.IsCancellationRequested) return;
                updateStatus.Text = "Verified " + available.Name + ".";
                if (Path.GetExtension(file) == ".msi" &&
                    MessageBox.Show(this, "Close Seamless Mice and start setup for " + available.VersionText +
                        "? Unapplied changes will be lost. Start the app again after setup.", "Install update",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                {
                    using (var installer = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
                        "/i \"" + file + "\"") { UseShellExecute = false }))
                    {
                        if (installer == null) throw new InvalidOperationException("Could not start Windows Installer.");
                    }
                    IntPtr engine = Native.FindWindowW(Native.WindowClass, null);
                    if (engine != IntPtr.Zero) Native.PostMessageW(engine, Native.WM_APP_EXIT, IntPtr.Zero, IntPtr.Zero);
                    Close();
                    return;
                }
                Process.Start(new ProcessStartInfo(Path.GetDirectoryName(file)) { UseShellExecute = true });
                updateStatus.Text = "Verified " + available.Name + ". Open the file to continue.";
            }
            catch (Exception error)
            {
                if (token.IsCancellationRequested) return;
                Diagnostics.Warn("Update failed", error);
                updateStatus.Text = "Could not download, verify or open the update. Try GitHub releases.";
            }
            finally { if (!token.IsCancellationRequested) check.Enabled = download.Enabled = true; }
        }
    }
}
