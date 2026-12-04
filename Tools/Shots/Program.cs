// Renders screenshots of the desktop app for the documentation.
// Usage: dotnet run --project Tools/Shots -- <output folder> <sample key file> <de|en>
using System.Reflection;
using PemPfxConverter;

// WinForms (drag & drop) needs an STA thread.
var thread = new Thread(() => Run(args));
thread.SetApartmentState(ApartmentState.STA);
thread.Start();
thread.Join();

static void Run(string[] args)
{
    Application.EnableVisualStyles();
    Application.SetHighDpiMode(HighDpiMode.SystemAware);

    string outDir = args[0];
    string lang = args.Length > 2 ? args[2] : "en";
    Lang.Current = lang == "de" ? Language.German : Language.English;
    string T(string de, string en) => Lang.T(de, en);
    string dir = T(@"C:\Zertifikate", @"C:\Certificates");
    Directory.CreateDirectory(outDir);
    const BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Instance;

    var formType = typeof(Converter).Assembly.GetType("PemPfxConverter.MainForm")!;
    var form = (Form)Activator.CreateInstance(formType, nonPublic: true)!;
    form.StartPosition = FormStartPosition.Manual;
    form.Location = new Point(-5000, -5000);
    form.ShowInTaskbar = false;
    form.Show();
    Application.DoEvents();

    T2 F<T2>(string name) => (T2)formType.GetField(name, NP)!.GetValue(form)!;
    void Log(string s) => formType.GetMethod("Log", NP)!.Invoke(form, [s]);
    void Snap(string file)
    {
        for (int i = 0; i < 5; i++) Application.DoEvents();
        form.Refresh();
        using var bmp = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
        bmp.Save(Path.Combine(outDir, $"{file}-{lang}.png"));
    }

    var tabs = form.Controls.OfType<TabControl>().First();

    // --- PEM -> PFX (key from file)
    F<TextBox>("pemCert").Text = $@"{dir}\www.example.test.crt";
    F<TextBox>("pemKey").Text = $@"{dir}\www.example.test.key";
    F<TextBox>("pemChain").Text = $@"{dir}\ca-bundle.crt";
    F<TextBox>("pfxPwd").Text = "secret123";
    F<TextBox>("pfxPwd2").Text = "secret123";
    F<TextBox>("pfxOut").Text = $@"{dir}\www.example.test.pfx";
    Log(T("PEM → PFX erfolgreich.", "PEM → PFX succeeded."));
    Log(T("  Zertifikat: www.example.test  |  gültig bis 22.11.2027  |  RSA", "  Certificate: www.example.test  |  valid until 2027-11-22  |  RSA"));
    Log(T("  Zwischenzertifikate: 2", "  Intermediate certificates: 2"));
    Log(T("  Gespeichert: ", "  Saved: ") + $@"{dir}\www.example.test.pfx");
    form.ClientSize = new Size(860, 890);
    Snap("app-pem2pfx");

    // --- PEM -> PFX (key as text)
    F<RadioButton>("rbKeyText").Checked = true;
    F<TextBox>("pemKey").Text = "";
    F<TextBox>("pemKeyText").Text = File.ReadAllText(args[1]).Replace("\r\n", "\n").Replace("\n", "\r\n");
    Snap("app-pem2pfx-text");

    // --- PFX -> PEM
    tabs.SelectedIndex = 1;
    F<TextBox>("pfxIn").Text = $@"{dir}\export-iis.pfx";
    F<TextBox>("pfxInPwd").Text = "secret123";
    F<TextBox>("outDir").Text = $@"{dir}\nginx";
    F<TextBox>("baseName").Text = "www.example.test";
    Log(T("PFX → PEM erfolgreich.", "PFX → PEM succeeded."));
    Log(T("  Gespeichert: ", "  Saved: ") + "www.example.test.crt, .key, .chain.crt, .fullchain.crt");
    form.ClientSize = new Size(860, 760);
    Snap("app-pfx2pem");

    form.Close();
}
