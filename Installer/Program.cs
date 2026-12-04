using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using static Setup.Core;

namespace Setup
{
    /// <summary>
    /// Usage:
    ///   PEM-PFX-Converter-Setup.exe                  wizard
    ///   PEM-PFX-Converter-Setup.exe /S [/DIR=path]   silent install
    ///   uninstall.exe [/uninstall] [/S]              uninstall
    ///   /LANG=de or /LANG=en                         force the language
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = args.Any(a => a.Equals("/S", StringComparison.OrdinalIgnoreCase) || a.Equals("/silent", StringComparison.OrdinalIgnoreCase));
            bool uninstall = !HasPayload || args.Any(a => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase));
            string dirArg = Arg(args, "/DIR=");
            string langArg = Arg(args, "/LANG=");
            if (langArg != null) German = langArg.StartsWith("de", StringComparison.OrdinalIgnoreCase);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                if (uninstall) return RunUninstall(silent);

                if (silent)
                {
                    if (IsAppRunning()) return 2;
                    string dir = !string.IsNullOrWhiteSpace(dirArg) ? dirArg : InstalledDir() ?? DefaultDir;
                    Install(dir, false, null);
                    return 0;
                }

                Application.Run(new SetupForm(dirArg));
                return 0;
            }
            catch (Exception ex)
            {
                if (!silent) MessageBox.Show(ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static string Arg(string[] args, string prefix) =>
            args.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?.Substring(prefix.Length).Trim('"');

        private static int RunUninstall(bool silent)
        {
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
            bool runningFromInstallDir = IsInstallDir(exeDir);
            string dir = runningFromInstallDir ? exeDir : InstalledDir();
            string title = AppName + T(" – Deinstallation", " – Uninstall");

            if (string.IsNullOrEmpty(dir) || !IsInstallDir(dir))
            {
                if (!silent) MessageBox.Show(T("Es wurde keine Installation des ", "No installation of the ") + AppName
                                             + T(" gefunden.", " was found."), title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 1;
            }

            if (!silent && MessageBox.Show(T("Möchten Sie den ", "Do you want to completely remove the ") + AppName
                                           + T(" vollständig entfernen?", "?"), title,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return 0;

            while (IsAppRunning())
            {
                if (silent) return 2;
                if (MessageBox.Show(T("Der Konverter ist noch geöffnet. Bitte schließen Sie ihn und klicken Sie auf „Wiederholen“.",
                                      "The converter is still running. Please close it and click “Retry”."),
                        title, MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) == DialogResult.Cancel)
                    return 0;
            }

            Uninstall(dir);
            if (runningFromInstallDir) ScheduleSelfDelete(dir);

            if (!silent) MessageBox.Show(AppName + T(" wurde entfernt.", " has been removed."), title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
    }
}
