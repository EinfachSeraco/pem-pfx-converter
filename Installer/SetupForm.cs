using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using static Setup.Core;

namespace Setup
{
    /// <summary>Single-page installation wizard.</summary>
    internal sealed class SetupForm : Form
    {
        private const string FolderName = "PEM-PFX-Converter";

        private readonly TextBox dirBox = new TextBox();
        private readonly Button btnBrowse = new Button();
        private readonly CheckBox cbDesktop = new CheckBox();
        private readonly CheckBox cbLaunch = new CheckBox();
        private readonly ProgressBar bar = new ProgressBar();
        private readonly Label status = new Label();
        private readonly Button btnInstall = new Button();
        private readonly Button btnCancel = new Button();

        private bool busy, done;
        private string installedDir;

        public SetupForm(string dirArg)
        {
            string existing = InstalledDir();
            bool update = !string.IsNullOrEmpty(existing) && IsInstallDir(existing);

            SuspendLayout();
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            Font = new Font("Segoe UI", 9F);
            Text = AppName + " – Setup";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(560, 390);
            using (var s = OpenResource("app.ico")) Icon = new Icon(s);

            // Header
            var header = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = Color.White };
            header.Controls.Add(new PictureBox { Image = LoadLogo(), Location = new Point(20, 18), Size = new Size(48, 48), SizeMode = PictureBoxSizeMode.Zoom });
            header.Controls.Add(new Label
            {
                Text = AppName, Location = new Point(82, 16), AutoSize = true,
                Font = new Font("Segoe UI", 14F, FontStyle.Bold), ForeColor = Color.FromArgb(0x1E, 0x3A, 0x8A),
            });
            header.Controls.Add(new Label
            {
                Text = "Version " + Core.Version + "  –  " + (update
                    ? T("vorhandene Installation wird aktualisiert", "updating the existing installation")
                    : T("Zertifikate zwischen PEM und PFX umwandeln", "convert certificates between PEM and PFX")),
                Location = new Point(84, 50), AutoSize = true, ForeColor = Color.DimGray,
            });
            var sep = new Label { BorderStyle = BorderStyle.Fixed3D, Location = new Point(0, 84), Size = new Size(560, 2) };

            var intro = new Label
            {
                Text = T("Der Konverter wird für Ihren Windows-Benutzer installiert. Administratorrechte sind nicht erforderlich, " +
                         "eine separate .NET-Installation ebenfalls nicht.",
                         "The converter is installed for your Windows user only. No administrator rights are required, " +
                         "and no separate .NET installation either."),
                Location = new Point(20, 102), Size = new Size(520, 36),
            };

            var lblDir = new Label { Text = T("Installationsordner:", "Installation folder:"), Location = new Point(20, 148), AutoSize = true };
            dirBox.Location = new Point(20, 168);
            dirBox.Size = new Size(420, 23);
            dirBox.Text = !string.IsNullOrWhiteSpace(dirArg) ? dirArg : update ? existing : DefaultDir;
            btnBrowse.Text = T("Durchsuchen …", "Browse …");
            btnBrowse.Location = new Point(446, 167);
            btnBrowse.Size = new Size(94, 25);
            btnBrowse.Click += OnBrowse;

            cbDesktop.Text = T("Verknüpfung auf dem Desktop erstellen", "Create a desktop shortcut");
            cbDesktop.Location = new Point(20, 206);
            cbDesktop.AutoSize = true;
            cbDesktop.Checked = true;
            cbLaunch.Text = T("Konverter nach der Installation starten", "Launch the converter after installation");
            cbLaunch.Location = new Point(20, 230);
            cbLaunch.AutoSize = true;
            cbLaunch.Checked = true;

            var note = new Label
            {
                Text = T("Ein Eintrag im Startmenü wird immer angelegt. Deinstallieren lässt sich das Programm später über " +
                         "Einstellungen › Apps › Installierte Apps.",
                         "A Start menu entry is always created. The program can later be removed via " +
                         "Settings › Apps › Installed apps."),
                Location = new Point(20, 258), Size = new Size(520, 32), ForeColor = Color.DimGray,
            };

            bar.Location = new Point(20, 298);
            bar.Size = new Size(520, 16);
            status.Location = new Point(20, 318);
            status.Size = new Size(520, 18);
            status.ForeColor = Color.DimGray;
            status.AutoEllipsis = true;

            var sep2 = new Label { BorderStyle = BorderStyle.Fixed3D, Location = new Point(0, 342), Size = new Size(560, 2) };
            btnInstall.Text = update ? T("Aktualisieren", "Update") : T("Installieren", "Install");
            btnInstall.Location = new Point(350, 352);
            btnInstall.Size = new Size(94, 28);
            btnInstall.Click += OnInstall;
            btnCancel.Text = T("Abbrechen", "Cancel");
            btnCancel.Location = new Point(450, 352);
            btnCancel.Size = new Size(90, 28);
            btnCancel.Click += (s, e) => Close();
            AcceptButton = btnInstall;
            CancelButton = btnCancel;

            Controls.AddRange(new Control[] { header, sep, intro, lblDir, dirBox, btnBrowse, cbDesktop, cbLaunch, note, bar, status, sep2, btnInstall, btnCancel });
            ResumeLayout(false);
            PerformLayout();
        }

        /// <summary>
        /// Reads the largest PNG entry straight from the .ico file
        /// (Icon.ToBitmap() cannot convert PNG entries correctly on .NET Framework).
        /// </summary>
        private static Image LoadLogo()
        {
            byte[] ico;
            using (var s = OpenResource("app.ico"))
            using (var ms = new MemoryStream()) { s.CopyTo(ms); ico = ms.ToArray(); }

            int count = BitConverter.ToUInt16(ico, 4), bestSize = 0, bestOffset = 0, bestLength = 0;
            for (int i = 0; i < count; i++)
            {
                int e = 6 + 16 * i;
                int size = ico[e] == 0 ? 256 : ico[e];
                if (size > bestSize)
                {
                    bestSize = size;
                    bestLength = BitConverter.ToInt32(ico, e + 8);
                    bestOffset = BitConverter.ToInt32(ico, e + 12);
                }
            }
            return new Bitmap(new MemoryStream(ico, bestOffset, bestLength));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy) e.Cancel = true;
            base.OnFormClosing(e);
        }

        private void OnBrowse(object sender, EventArgs e)
        {
            using (var dlg = new FolderBrowserDialog { Description = T("Installationsordner wählen", "Choose installation folder"), ShowNewFolderButton = true })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string p = dlg.SelectedPath;
                // Like most installers: append our own subfolder unless it was chosen already.
                if (!string.Equals(Path.GetFileName(p.TrimEnd('\\')), FolderName, StringComparison.OrdinalIgnoreCase) && !IsInstallDir(p))
                    p = Path.Combine(p, FolderName);
                dirBox.Text = p;
            }
        }

        private async void OnInstall(object sender, EventArgs e)
        {
            if (done)
            {
                if (cbLaunch.Checked)
                {
                    try { Process.Start(new ProcessStartInfo(Path.Combine(installedDir, ExeName)) { UseShellExecute = true, WorkingDirectory = installedDir }); }
                    catch (Exception ex) { MessageBox.Show(this, T("Der Konverter konnte nicht gestartet werden:\n", "The converter could not be started:\n") + ex.Message, Text); }
                }
                Close();
                return;
            }

            string dir;
            try
            {
                dir = dirBox.Text.Trim();
                if (dir.Length == 0 || !Path.IsPathRooted(dir)) throw new ArgumentException();
                dir = Path.GetFullPath(dir).TrimEnd('\\');
            }
            catch (Exception)
            {
                MessageBox.Show(this, T("Bitte einen gültigen, vollständigen Ordnerpfad angeben (z. B. C:\\Programme\\PEM-PFX-Converter).",
                                        "Please enter a valid, complete folder path (e.g. C:\\Programs\\PEM-PFX-Converter)."), Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any() && !IsInstallDir(dir) &&
                MessageBox.Show(this, T("Der Ordner\n", "The folder\n") + dir + T("\nist nicht leer. Trotzdem dort installieren?\n\n" +
                                      "Vorhandene Dateien bleiben erhalten, gleichnamige werden überschrieben.",
                                      "\nis not empty. Install there anyway?\n\n" +
                                      "Existing files are kept; files with the same name are overwritten."),
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            while (IsAppRunning())
            {
                if (MessageBox.Show(this, T("Der Konverter ist noch geöffnet. Bitte schließen Sie ihn und klicken Sie auf „Wiederholen“.",
                                            "The converter is still running. Please close it and click “Retry”."),
                        Text, MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) == DialogResult.Cancel)
                    return;
            }

            busy = true;
            foreach (var c in new Control[] { dirBox, btnBrowse, cbDesktop, btnInstall, btnCancel }) c.Enabled = false;
            bool desktop = cbDesktop.Checked;

            try
            {
                await Task.Run(() => Install(dir, desktop, Report));
                installedDir = dir;
                done = true;
                bar.Value = 100;
                status.Text = T("Installation abgeschlossen. Der Konverter ist im Startmenü zu finden.",
                                "Installation complete. You can find the converter in the Start menu.");
                status.ForeColor = Color.FromArgb(0x15, 0x80, 0x3D);
                btnInstall.Text = T("Fertig", "Finish");
                btnInstall.Enabled = true;
                btnCancel.Visible = false;
                btnInstall.Focus();
            }
            catch (Exception ex)
            {
                status.Text = T("Installation fehlgeschlagen.", "Installation failed.");
                status.ForeColor = Color.Firebrick;
                MessageBox.Show(this, T("Die Installation ist fehlgeschlagen:\n\n", "The installation failed:\n\n") + ex.Message, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                foreach (var c in new Control[] { dirBox, btnBrowse, cbDesktop, btnInstall, btnCancel }) c.Enabled = true;
            }
            finally
            {
                busy = false;
            }
        }

        private void Report(int percent, string text)
        {
            BeginInvoke((Action)(() =>
            {
                bar.Value = Math.Max(0, Math.Min(100, percent));
                status.Text = text;
            }));
        }
    }
}
