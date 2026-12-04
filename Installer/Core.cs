using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;

namespace Setup
{
    /// <summary>Install and uninstall logic (no UI).</summary>
    internal static class Core
    {
        public const string AppId = "PemPfxConverter";
        public const string ExeName = "PemPfxConverter.exe";
        public const string ProcessName = "PemPfxConverter";
        public const string UninstallerName = "uninstall.exe";
        public const string LogName = "install.log";
        private const string ShortcutName = "PEM-PFX Converter.lnk";
        private const string LegacyShortcutName = "PEM-PFX Konverter.lnk"; // name used by early versions
        private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + AppId;

        private static readonly Assembly Asm = typeof(Core).Assembly;

        // ------------------------------------------------------------------ Language

        /// <summary>German on German Windows, English otherwise; can be forced with /LANG=de or /LANG=en.</summary>
        public static bool German { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";

        public static string T(string german, string english) => German ? german : english;

        public static string AppName => T("PEM ⇄ PFX Konverter", "PEM ⇄ PFX Converter");

        // ------------------------------------------------------------------ Paths

        public static string Version => Asm.GetName().Version.ToString(3);

        public static string DefaultDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "PEM-PFX-Converter");

        private static string Programs => Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        private static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

        /// <summary>true = setup (contains the app), false = uninstall.exe.</summary>
        public static bool HasPayload => Asm.GetManifestResourceInfo("payload.zip") != null;

        public static Stream OpenResource(string name) => Asm.GetManifestResourceStream(name);

        /// <summary>Folder of an existing installation (from the registry) or null.</summary>
        public static string InstalledDir()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey))
                return k?.GetValue("InstallLocation") as string;
        }

        public static bool IsAppRunning()
        {
            var procs = Process.GetProcessesByName(ProcessName);
            foreach (var p in procs) p.Dispose();
            return procs.Length > 0;
        }

        public static bool IsInstallDir(string dir) => File.Exists(Path.Combine(dir, LogName));

        // ------------------------------------------------------------------ Install

        public static void Install(string dir, bool desktopShortcut, Action<int, string> progress)
        {
            progress = progress ?? ((p, s) => { });
            dir = Path.GetFullPath(dir).TrimEnd('\\');

            // Remove a previous version – in the same folder or (if the folder changed) at the old location.
            progress(0, T("Vorherige Version wird entfernt …", "Removing previous version …"));
            string oldDir = InstalledDir();
            if (!string.IsNullOrEmpty(oldDir) && !string.Equals(Path.GetFullPath(oldDir).TrimEnd('\\'), dir, StringComparison.OrdinalIgnoreCase)
                && IsInstallDir(oldDir))
            {
                RemoveInstalledFiles(oldDir);
                TryDelete(Path.Combine(oldDir, UninstallerName));
                TryDeleteDir(oldDir);
            }
            Directory.CreateDirectory(dir);
            RemoveInstalledFiles(dir);

            // Extract the files
            var installed = new List<string>();
            using (var s = OpenResource("payload.zip"))
            using (var zip = new ZipArchive(s, ZipArchiveMode.Read))
            {
                var entries = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    string target = Path.GetFullPath(Path.Combine(dir, e.FullName));
                    if (!target.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(T("Ungültiger Pfad im Archiv: ", "Invalid path in archive: ") + e.FullName);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    e.ExtractToFile(target, true);
                    installed.Add(e.FullName.Replace('/', '\\'));
                    progress(5 + i * 85 / entries.Count, T("Dateien werden kopiert … ", "Copying files … ") + e.Name);
                }
            }

            progress(91, T("Deinstallationsprogramm wird eingerichtet …", "Setting up the uninstaller …"));
            using (var s = OpenResource(UninstallerName))
            using (var f = File.Create(Path.Combine(dir, UninstallerName)))
                s.CopyTo(f);
            File.WriteAllLines(Path.Combine(dir, LogName), installed);

            progress(94, T("Verknüpfungen werden erstellt …", "Creating shortcuts …"));
            string exe = Path.Combine(dir, ExeName);
            TryDelete(Path.Combine(Programs, LegacyShortcutName));
            TryDelete(Path.Combine(Desktop, LegacyShortcutName));
            CreateShortcut(Path.Combine(Programs, ShortcutName), exe, dir);
            if (desktopShortcut) CreateShortcut(Path.Combine(Desktop, ShortcutName), exe, dir);
            else TryDelete(Path.Combine(Desktop, ShortcutName));

            progress(98, T("Programm wird in Windows registriert …", "Registering with Windows …"));
            long sizeKb = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) / 1024;
            string uninst = "\"" + Path.Combine(dir, UninstallerName) + "\"";
            using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", AppName);
                k.SetValue("DisplayVersion", Version);
                k.SetValue("DisplayIcon", exe + ",0");
                k.SetValue("InstallLocation", dir);
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("UninstallString", uninst + " /uninstall");
                k.SetValue("QuietUninstallString", uninst + " /uninstall /S");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("EstimatedSize", (int)sizeKb, RegistryValueKind.DWord);
            }

            progress(100, T("Installation abgeschlossen.", "Installation complete."));
        }

        // ------------------------------------------------------------------ Uninstall

        public static void Uninstall(string dir)
        {
            RemoveInstalledFiles(dir);
            foreach (var name in new[] { ShortcutName, LegacyShortcutName })
            {
                TryDelete(Path.Combine(Programs, name));
                TryDelete(Path.Combine(Desktop, name));
            }
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        }

        /// <summary>
        /// Deletes uninstall.exe and the (then empty) program folder after this process has exited.
        /// rmdir without /s only removes empty folders – foreign files are never touched.
        /// </summary>
        public static void ScheduleSelfDelete(string dir)
        {
            string self = Path.Combine(dir, UninstallerName);
            var psi = new ProcessStartInfo("cmd.exe",
                "/c ping 127.0.0.1 -n 3 >nul & del /f /q \"" + self + "\" & rmdir \"" + dir + "\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Path.GetTempPath(),
            };
            Process.Start(psi)?.Dispose();
        }

        /// <summary>Removes only the files that install.log lists as ours.</summary>
        private static void RemoveInstalledFiles(string dir)
        {
            dir = Path.GetFullPath(dir).TrimEnd('\\');
            string log = Path.Combine(dir, LogName);
            if (!File.Exists(log)) return;

            foreach (var rel in File.ReadAllLines(log))
            {
                if (string.IsNullOrWhiteSpace(rel)) continue;
                string p = Path.GetFullPath(Path.Combine(dir, rel));
                if (p.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase)) TryDelete(p);
            }
            TryDelete(log);

            foreach (var d in Directory.GetDirectories(dir, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
                TryDeleteDir(d);
        }

        private static void CreateShortcut(string linkPath, string target, string workDir)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(linkPath));
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { linkPath });
            var lt = link.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { target });
            lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { workDir });
            lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { target + ",0" });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, link,
                new object[] { T("Zertifikate zwischen PEM und PFX umwandeln", "Convert certificates between PEM and PFX") });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        /// <summary>Deletes a folder only if it is empty.</summary>
        private static void TryDeleteDir(string path)
        {
            try { if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path); }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
