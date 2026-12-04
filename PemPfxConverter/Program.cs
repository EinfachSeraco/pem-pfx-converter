namespace PemPfxConverter;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Lang.Load();
        Application.Run(new MainForm());
    }
}
