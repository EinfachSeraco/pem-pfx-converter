using static PemPfxConverter.Lang;

namespace PemPfxConverter;

/// <summary>
/// Main window. The input controls are created once (so their contents survive a language switch);
/// labels, hints and layout are rebuilt by <see cref="BuildUi"/> whenever the language changes.
/// </summary>
internal sealed class MainForm : Form
{
    private static string PemFilter => T("Zertifikate", "Certificates") + " (*.pem;*.crt;*.cer;*.der;*.key)|*.pem;*.crt;*.cer;*.der;*.key|"
                                       + T("Alle Dateien", "All files") + " (*.*)|*.*";
    private static string PfxFilter => "PFX / PKCS#12 (*.pfx;*.p12)|*.pfx;*.p12|" + T("Alle Dateien", "All files") + " (*.*)|*.*";

    // PEM -> PFX inputs
    private readonly TextBox pemCert = new(), pemKey = new(), pemKeyPwd = Pwd(), pemChain = new();
    private readonly TextBox pemKeyText = new()
    {
        Multiline = true, ScrollBars = ScrollBars.Vertical, Height = 120, WordWrap = false,
        Font = new Font("Consolas", 8.5f), AcceptsReturn = true,
        PlaceholderText = "-----BEGIN PRIVATE KEY-----\r\nMIIEvQIBADANBgkqhkiG9w0BAQEFAASC...\r\n-----END PRIVATE KEY-----",
    };
    private readonly RadioButton rbKeyFile = new() { Checked = true, AutoSize = true };
    private readonly RadioButton rbKeyText = new() { AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
    private readonly TextBox pfxPwd = Pwd(), pfxPwd2 = Pwd(), pfxOut = new();
    private readonly ComboBox encCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList };

    // PFX -> PEM inputs
    private readonly TextBox pfxIn = new(), pfxInPwd = Pwd(), outDir = new(), baseName = new(), keyOutPwd = Pwd();
    private readonly RadioButton rbSeparate = new() { Checked = true, AutoSize = true };
    private readonly RadioButton rbCombined = new() { AutoSize = true };

    private readonly TextBox log = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
        Font = new Font("Consolas", 9f), BackColor = SystemColors.Window,
    };

    private readonly ComboBox langCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };

    // Rebuilt together with the layout
    private readonly List<Control> keyFileControls = [], keyTextControls = [];
    private readonly List<Label> hints = [];
    private TabControl? tabs;

    public MainForm()
    {
        using (var ico = typeof(MainForm).Assembly.GetManifestResourceStream("app.ico"))
            if (ico != null) Icon = new Icon(ico);
        Font = new Font("Segoe UI", 9f);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(860, 830);
        MinimumSize = new Size(680, 560);

        encCombo.Items.AddRange(["", ""]);
        encCombo.SelectedIndex = 0;
        langCombo.Items.AddRange(["Deutsch", "English"]);
        langCombo.SelectedIndex = IsGerman ? 0 : 1;
        langCombo.SelectedIndexChanged += (_, _) =>
        {
            Current = langCombo.SelectedIndex == 0 ? Language.German : Language.English;
            Save();
            BuildUi();
        };

        // Event handlers are attached once, here – BuildUi only rearranges the controls.
        rbKeyFile.CheckedChanged += (_, _) => UpdateKeyMode();
        EnableDrop(pemCert, OnPemCertSelected);
        EnableDrop(pemKey);
        EnableDrop(pemChain);
        EnableDrop(pfxOut);
        EnableTextDrop(pemKeyText);
        EnableDrop(pfxIn, OnPfxSelected);
        EnableDrop(outDir);

        BuildUi();
        Shown += (_, _) => WrapHints();

        Log(T("Bereit. Dateien können auch per Drag & Drop in die Felder gezogen werden.",
              "Ready. Files can also be dragged and dropped onto the fields."));
    }

    // ------------------------------------------------------------------ Layout

    private void BuildUi()
    {
        SuspendLayout();
        int selectedTab = tabs?.SelectedIndex ?? 0;
        var old = Controls.Cast<Control>().ToList();
        keyFileControls.Clear();
        keyTextControls.Clear();
        hints.Clear();

        // Texts of the persistent controls
        Text = T("PEM ⇄ PFX Konverter", "PEM ⇄ PFX Converter");
        rbKeyFile.Text = T("Aus Datei", "From file");
        rbKeyText.Text = T("Als Text einfügen", "Paste as text");
        rbSeparate.Text = T("Getrennte Dateien  (.crt, .key, .chain.crt, .fullchain.crt)",
                            "Separate files  (.crt, .key, .chain.crt, .fullchain.crt)");
        rbCombined.Text = T("Eine kombinierte Datei  (.pem mit Schlüssel + Zertifikat + Kette)",
                            "One combined file  (.pem with key + certificate + chain)");
        encCombo.Items[0] = T("AES-256 (modern, empfohlen)", "AES-256 (modern, recommended)");
        encCombo.Items[1] = T("TripleDES / SHA-1 (für ältere Systeme)", "TripleDES / SHA-1 (for older systems)");

        // Language switcher at the top
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8, 4, 8, 0) };
        top.Controls.Add(langCombo);
        top.Controls.Add(new Label { Text = T("Sprache:", "Language:"), AutoSize = true, Margin = new Padding(3, 7, 3, 3) });

        tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildPemToPfxTab());
        tabs.TabPages.Add(BuildPfxToPemTab());
        tabs.SelectedIndex = selectedTab;

        var logBox = new GroupBox { Text = T("Protokoll", "Log"), Dock = DockStyle.Bottom, Height = 130, Padding = new Padding(8) };
        logBox.Controls.Add(log);

        Controls.Clear();
        Controls.Add(tabs);
        Controls.Add(logBox);
        Controls.Add(top);
        foreach (var c in old) c.Dispose();

        UpdateKeyMode();
        ResumeLayout(true);
        WrapHints();
    }

    private TabPage BuildPemToPfxTab()
    {
        var page = new TabPage("PEM  →  PFX");
        var g = NewGrid();

        Row(g, T("Zertifikat:", "Certificate:"), pemCert, BrowseOpen(pemCert, () => PemFilter, OnPemCertSelected));
        Hint(g, T("Format: PEM-Text mit -----BEGIN CERTIFICATE-----  (Endung meist .crt, .pem oder .cer). " +
                  "Binäre DER-Dateien (.cer/.der) werden ebenfalls erkannt. Die Datei darf zusätzlich Zwischenzertifikate und den Schlüssel enthalten.",
                  "Format: PEM text with -----BEGIN CERTIFICATE-----  (usually .crt, .pem or .cer). " +
                  "Binary DER files (.cer/.der) are detected as well. The file may also contain intermediate certificates and the key."));

        var keyMode = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        keyMode.Controls.Add(rbKeyFile);
        keyMode.Controls.Add(rbKeyText);
        Row(g, T("Privater Schlüssel:", "Private key:"), keyMode);

        keyFileControls.AddRange(Row(g, T("Schlüsseldatei:", "Key file:"), pemKey, BrowseOpen(pemKey, () => PemFilter)));
        keyFileControls.Add(Hint(g, T(
            "Format: PEM-Text, Endung meist .key oder .pem. Unterstützt werden -----BEGIN PRIVATE KEY----- (PKCS#8), " +
            "-----BEGIN RSA PRIVATE KEY----- (PKCS#1), -----BEGIN EC PRIVATE KEY----- und -----BEGIN ENCRYPTED PRIVATE KEY-----. " +
            "Leer lassen, wenn der Schlüssel bereits in der Zertifikatsdatei steckt.",
            "Format: PEM text, usually .key or .pem. Supported: -----BEGIN PRIVATE KEY----- (PKCS#8), " +
            "-----BEGIN RSA PRIVATE KEY----- (PKCS#1), -----BEGIN EC PRIVATE KEY----- and -----BEGIN ENCRYPTED PRIVATE KEY-----. " +
            "Leave empty if the key is already contained in the certificate file.")));

        var pasteBtn = new Button { Text = T("Einfügen", "Paste"), AutoSize = true, Anchor = AnchorStyles.Top, Margin = new Padding(3, 4, 3, 3) };
        pasteBtn.Click += (_, _) =>
        {
            if (Clipboard.ContainsText()) pemKeyText.Text = Clipboard.GetText().Replace("\r\n", "\n").Replace("\n", "\r\n");
            else Warn(T("Die Zwischenablage enthält keinen Text.", "The clipboard contains no text."));
        };
        keyTextControls.AddRange(Row(g, T("Schlüssel (Text):", "Key (text):"), pemKeyText, pasteBtn));
        keyTextControls.Add(Hint(g, T(
            "Den kompletten Schlüssel einfügen – inklusive der Zeilen -----BEGIN … PRIVATE KEY----- und -----END … PRIVATE KEY-----. " +
            "Erlaubt sind dieselben Formate wie bei der Datei (PKCS#8, PKCS#1/RSA, EC, verschlüsselt).",
            "Paste the complete key – including the lines -----BEGIN … PRIVATE KEY----- and -----END … PRIVATE KEY-----. " +
            "The same formats as for the file are accepted (PKCS#8, PKCS#1/RSA, EC, encrypted).")));

        Row(g, T("Schlüssel-Passwort:", "Key password:"), pemKeyPwd);
        Hint(g, T("Nur nötig, wenn der Schlüssel verschlüsselt ist (-----BEGIN ENCRYPTED PRIVATE KEY-----). Sonst leer lassen.",
                  "Only needed if the key is encrypted (-----BEGIN ENCRYPTED PRIVATE KEY-----). Otherwise leave empty."));

        Row(g, T("Zwischenzertifikate:", "Intermediate certs:"), pemChain, BrowseOpen(pemChain, () => PemFilter));
        Hint(g, T("Optional. Format: PEM-Text mit einem oder mehreren -----BEGIN CERTIFICATE----- Blöcken hintereinander " +
                  "(z. B. chain.crt, ca-bundle.crt vom Zertifikatsanbieter). Die Reihenfolge ist egal, sie wird automatisch sortiert.",
                  "Optional. Format: PEM text with one or more -----BEGIN CERTIFICATE----- blocks in a row " +
                  "(e.g. chain.crt, ca-bundle.crt from your certificate provider). The order does not matter, it is sorted automatically."));

        Spacer(g);
        Row(g, T("PFX-Passwort:", "PFX password:"), pfxPwd);
        Row(g, T("Passwort bestätigen:", "Confirm password:"), pfxPwd2);
        Hint(g, T("Schützt die PFX-Datei und den darin enthaltenen Schlüssel. Wird beim Import (z. B. in Windows, IIS, Azure) abgefragt.",
                  "Protects the PFX file and the key inside it. Asked for when importing (e.g. in Windows, IIS, Azure)."));

        Row(g, T("Verschlüsselung:", "Encryption:"), encCombo);
        Hint(g, T("AES-256: Windows 10 / Server 2019 und neuer, OpenSSL 3, aktuelle Java-Versionen.  " +
                  "TripleDES: für Windows Server 2016 und älter oder Java 8.",
                  "AES-256: Windows 10 / Server 2019 and newer, OpenSSL 3, current Java versions.  " +
                  "TripleDES: for Windows Server 2016 and older, or Java 8."));

        Row(g, T("Ausgabedatei:", "Output file:"), pfxOut, BrowseSave(pfxOut, () => PfxFilter, ".pfx"));
        Hint(g, T("Endung .pfx oder .p12 – beides ist dasselbe Format (PKCS#12, binär).",
                  "Extension .pfx or .p12 – both are the same format (PKCS#12, binary)."));

        AddActionButton(g, T("In PFX umwandeln", "Convert to PFX"), DoPemToPfx);

        page.Controls.Add(g);
        return page;
    }

    private TabPage BuildPfxToPemTab()
    {
        var page = new TabPage("PFX  →  PEM");
        var g = NewGrid();

        Row(g, T("PFX-Datei:", "PFX file:"), pfxIn, BrowseOpen(pfxIn, () => PfxFilter, OnPfxSelected));
        Hint(g, T("Format: PKCS#12 (Binärdatei), Endung .pfx oder .p12. Enthält in der Regel das Zertifikat, " +
                  "den privaten Schlüssel und die Zwischenzertifikate – z. B. aus einem Windows-Export oder von IIS.",
                  "Format: PKCS#12 (binary file), extension .pfx or .p12. Usually contains the certificate, " +
                  "the private key and the intermediate certificates – e.g. from a Windows export or from IIS."));
        Row(g, T("PFX-Passwort:", "PFX password:"), pfxInPwd);
        Hint(g, T("Das Passwort, das beim Erstellen/Exportieren der PFX vergeben wurde. Leer lassen, wenn keins gesetzt ist.",
                  "The password that was set when the PFX was created/exported. Leave empty if there is none."));

        Spacer(g);
        Row(g, T("Ausgabeordner:", "Output folder:"), outDir, BrowseFolder(outDir));
        Row(g, T("Dateiname (ohne Endung):", "File name (no extension):"), baseName);
        Hint(g, T("Daraus entstehen z. B. name.crt, name.key, name.chain.crt und name.fullchain.crt.",
                  "This produces e.g. name.crt, name.key, name.chain.crt and name.fullchain.crt."));

        var radios = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        radios.Controls.Add(rbSeparate);
        radios.Controls.Add(rbCombined);
        Row(g, T("Ausgabeformat:", "Output format:"), radios);
        Hint(g, T("Alle Ausgabedateien sind PEM-Text (-----BEGIN …-----).  .crt = Zertifikat, .key = privater Schlüssel (PKCS#8), " +
                  ".chain.crt = nur Zwischenzertifikate, .fullchain.crt = Zertifikat + Kette (für nginx, HAProxy u. Ä.).",
                  "All output files are PEM text (-----BEGIN …-----).  .crt = certificate, .key = private key (PKCS#8), " +
                  ".chain.crt = intermediates only, .fullchain.crt = certificate + chain (for nginx, HAProxy etc.)."));

        Row(g, T("Schlüssel verschlüsseln:", "Encrypt key:"), keyOutPwd);
        Hint(g, T("Optional: Mit Passwort wird der Schlüssel als -----BEGIN ENCRYPTED PRIVATE KEY----- gespeichert. " +
                  "Leer = unverschlüsselt (-----BEGIN PRIVATE KEY-----), wie es z. B. nginx und Apache erwarten.",
                  "Optional: with a password the key is saved as -----BEGIN ENCRYPTED PRIVATE KEY-----. " +
                  "Empty = unencrypted (-----BEGIN PRIVATE KEY-----), as expected by e.g. nginx and Apache."));

        AddActionButton(g, T("In PEM umwandeln", "Convert to PEM"), DoPfxToPem);

        page.Controls.Add(g);
        return page;
    }

    private static TextBox Pwd() => new() { UseSystemPasswordChar = true };

    private TableLayoutPanel NewGrid()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(12), AutoScroll = true };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.SizeChanged += (_, _) => WrapHints();
        return t;
    }

    /// <summary>Adds a row and returns its controls (so they can be shown/hidden together).</summary>
    private static Control[] Row(TableLayoutPanel t, string label, Control control, Control? extra = null)
    {
        int r = t.RowCount++;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var lbl = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(3, 7, 10, 3) };
        t.Controls.Add(lbl, 0, r);
        if (control is not FlowLayoutPanel) control.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        control.Margin = new Padding(3, 4, 3, 3);
        t.Controls.Add(control, 1, r);
        if (extra != null) t.Controls.Add(extra, 2, r);
        return extra != null ? [lbl, control, extra] : [lbl, control];
    }

    private Label Hint(TableLayoutPanel t, string text)
    {
        int r = t.RowCount++;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var lbl = new Label { Text = text, AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 3, 8) };
        t.Controls.Add(lbl, 1, r);
        hints.Add(lbl);
        return lbl;
    }

    /// <summary>Wraps the hint texts to the width of the middle column.</summary>
    private void WrapHints()
    {
        foreach (var h in hints)
        {
            if (h.Parent is not TableLayoutPanel t) continue;
            int[] w = t.GetColumnWidths();
            if (w.Length < 2) continue;
            int max = Math.Max(200, w[1] - h.Margin.Horizontal);
            if (h.MaximumSize.Width != max) h.MaximumSize = new Size(max, 0);
        }
    }

    private static void Spacer(TableLayoutPanel t)
    {
        t.RowCount++;
        t.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
    }

    private static void AddActionButton(TableLayoutPanel t, string text, Action onClick)
    {
        int r = t.RowCount++;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var btn = new Button { Text = text, AutoSize = true, Padding = new Padding(12, 4, 12, 4), Anchor = AnchorStyles.Right, Margin = new Padding(3, 10, 3, 3) };
        btn.Click += (_, _) => onClick();
        t.Controls.Add(btn, 1, r);
        t.SetColumnSpan(btn, 2);
        t.RowCount++;
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // keeps the rows at the top
    }

    private void UpdateKeyMode()
    {
        bool file = rbKeyFile.Checked;
        foreach (var c in keyFileControls) c.Visible = file;
        foreach (var c in keyTextControls) c.Visible = !file;
    }

    private static Button SmallButton(string text = "…") =>
        new() { Text = text, Width = 34, Height = 25, Margin = new Padding(3, 3, 3, 3), Anchor = AnchorStyles.Top };

    private Button BrowseOpen(TextBox target, Func<string> filter, Action<string>? after = null)
    {
        var b = SmallButton();
        b.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog { Filter = filter() };
            if (File.Exists(target.Text)) dlg.InitialDirectory = Path.GetDirectoryName(target.Text);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                target.Text = dlg.FileName;
                after?.Invoke(dlg.FileName);
            }
        };
        return b;
    }

    private Button BrowseSave(TextBox target, Func<string> filter, string ext)
    {
        var b = SmallButton();
        b.Click += (_, _) =>
        {
            using var dlg = new SaveFileDialog { Filter = filter(), DefaultExt = ext, OverwritePrompt = false };
            if (!string.IsNullOrWhiteSpace(target.Text))
            {
                dlg.InitialDirectory = Path.GetDirectoryName(target.Text);
                dlg.FileName = Path.GetFileName(target.Text);
            }
            if (dlg.ShowDialog(this) == DialogResult.OK) target.Text = dlg.FileName;
        };
        return b;
    }

    private Button BrowseFolder(TextBox target)
    {
        var b = SmallButton();
        b.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog
            {
                SelectedPath = target.Text, UseDescriptionForTitle = true,
                Description = T("Ausgabeordner wählen", "Choose output folder"),
            };
            if (dlg.ShowDialog(this) == DialogResult.OK) target.Text = dlg.SelectedPath;
        };
        return b;
    }

    private static void EnableDrop(TextBox tb, Action<string>? after = null)
    {
        tb.AllowDrop = true;
        tb.DragEnter += (_, e) =>
            e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        tb.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
            {
                tb.Text = files[0];
                after?.Invoke(files[0]);
            }
        };
    }

    /// <summary>Dropping a file onto the text box loads the file's content.</summary>
    private void EnableTextDrop(TextBox tb)
    {
        tb.AllowDrop = true;
        tb.DragEnter += (_, e) =>
            e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        tb.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return;
            var fi = new FileInfo(files[0]);
            if (fi.Length > 1_000_000) { Warn(T("Die Datei ist zu groß für einen Schlüssel.", "The file is too large to be a key.")); return; }
            tb.Text = File.ReadAllText(fi.FullName).Replace("\r\n", "\n").Replace("\n", "\r\n");
        };
    }

    private void OnPemCertSelected(string path)
    {
        if (string.IsNullOrWhiteSpace(pfxOut.Text))
            pfxOut.Text = Path.ChangeExtension(path, ".pfx");
    }

    private void OnPfxSelected(string path)
    {
        outDir.Text = Path.GetDirectoryName(path) ?? "";
        baseName.Text = Path.GetFileNameWithoutExtension(path);
    }

    // ------------------------------------------------------------------ Actions

    private void DoPemToPfx()
    {
        if (string.IsNullOrWhiteSpace(pemCert.Text)) { Warn(T("Bitte eine Zertifikatsdatei auswählen.", "Please select a certificate file.")); return; }
        if (rbKeyText.Checked && string.IsNullOrWhiteSpace(pemKeyText.Text))
        {
            Warn(T("Bitte den privaten Schlüssel in das Textfeld einfügen – oder auf „Aus Datei“ umstellen.",
                   "Please paste the private key into the text box – or switch to “From file”."));
            return;
        }
        if (string.IsNullOrWhiteSpace(pfxOut.Text)) { Warn(T("Bitte eine Ausgabedatei für die PFX angeben.", "Please specify an output file for the PFX.")); return; }
        if (pfxPwd.Text != pfxPwd2.Text) { Warn(T("Die beiden PFX-Passwörter stimmen nicht überein.", "The two PFX passwords do not match.")); return; }
        if (pfxPwd.Text.Length == 0 &&
            MessageBox.Show(this,
                T("Die PFX-Datei wird ohne Passwort erstellt. Der private Schlüssel ist damit ungeschützt.\n\nTrotzdem fortfahren?",
                  "The PFX file will be created without a password, leaving the private key unprotected.\n\nContinue anyway?"),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        if (File.Exists(pfxOut.Text) && !ConfirmOverwrite([pfxOut.Text])) return;

        Run(() =>
        {
            var r = Converter.PemToPfx(
                pemCert.Text.Trim(),
                rbKeyFile.Checked ? pemKey.Text.Trim() : null,
                rbKeyText.Checked ? pemKeyText.Text : null,
                pemKeyPwd.Text, pemChain.Text.Trim(),
                pfxOut.Text.Trim(), pfxPwd.Text,
                encCombo.SelectedIndex == 0 ? PfxEncryption.Aes256 : PfxEncryption.TripleDes);

            Log(T("PEM → PFX erfolgreich.", "PEM → PFX succeeded.") + (rbKeyText.Checked ? T(" (Schlüssel aus Textfeld)", " (key from text box)") : ""));
            Log(T("  Zertifikat: ", "  Certificate: ") + Converter.Describe(r.Leaf));
            Log(T("  Zwischenzertifikate: ", "  Intermediate certificates: ") + r.ChainCount);
            Log(T("  Gespeichert: ", "  Saved: ") + r.Files[0]);
            MessageBox.Show(this, T("PFX-Datei wurde erstellt:\n", "PFX file created:\n") + r.Files[0], Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
    }

    private void DoPfxToPem()
    {
        if (string.IsNullOrWhiteSpace(pfxIn.Text)) { Warn(T("Bitte eine PFX-Datei auswählen.", "Please select a PFX file.")); return; }
        if (string.IsNullOrWhiteSpace(outDir.Text)) { Warn(T("Bitte einen Ausgabeordner angeben.", "Please specify an output folder.")); return; }
        if (string.IsNullOrWhiteSpace(baseName.Text) || baseName.Text.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            Warn(T("Bitte einen gültigen Dateinamen angeben.", "Please enter a valid file name."));
            return;
        }

        Run(() =>
        {
            var r = Converter.PfxToPem(
                pfxIn.Text.Trim(), pfxInPwd.Text, outDir.Text.Trim(), baseName.Text.Trim(),
                rbCombined.Checked, keyOutPwd.Text, ConfirmOverwrite);

            Log(T("PFX → PEM erfolgreich.", "PFX → PEM succeeded."));
            Log(T("  Zertifikat: ", "  Certificate: ") + Converter.Describe(r.Leaf));
            Log(T("  Zwischenzertifikate: ", "  Intermediate certificates: ") + r.ChainCount);
            if (!r.HasPrivateKey) Log(T("  Hinweis: Die PFX enthält keinen privaten Schlüssel.", "  Note: the PFX contains no private key."));
            foreach (var f in r.Files) Log(T("  Gespeichert: ", "  Saved: ") + f);

            var msg = T("Folgende Dateien wurden erstellt:\n\n", "The following files were created:\n\n") + string.Join("\n", r.Files.Select(Path.GetFileName));
            if (r.HasPrivateKey && string.IsNullOrEmpty(keyOutPwd.Text))
                msg += T("\n\nHinweis: Der private Schlüssel liegt unverschlüsselt vor – bitte sicher aufbewahren.",
                         "\n\nNote: the private key is stored unencrypted – please keep it safe.");
            MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
    }

    private void Run(Action action)
    {
        UseWaitCursor = true;
        try { action(); }
        catch (OperationCanceledException) { Log(T("Abgebrochen.", "Cancelled.")); }
        catch (UserException ex) { Log(T("FEHLER: ", "ERROR: ") + ex.Message); Error(ex.Message); }
        catch (Exception ex) { Log(T("FEHLER: ", "ERROR: ") + ex); Error(T("Unerwarteter Fehler:\n", "Unexpected error:\n") + ex.Message); }
        finally { UseWaitCursor = false; }
    }

    private bool ConfirmOverwrite(IReadOnlyList<string> files) =>
        MessageBox.Show(this,
            T("Folgende Dateien existieren bereits und werden überschrieben:\n\n", "The following files already exist and will be overwritten:\n\n")
            + string.Join("\n", files.Select(Path.GetFileName)) + T("\n\nFortfahren?", "\n\nContinue?"),
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

    private void Warn(string msg) => MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    private void Error(string msg) => MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);

    private void Log(string line) => log.AppendText($"[{DateTime.Now:HH:mm:ss}] {line}{Environment.NewLine}");
}
