using System.Globalization;

namespace PemPfxConverter;

public enum Language { German, English }

/// <summary>
/// Minimal two-language support. Every user-visible text is written as
/// <c>T("German", "English")</c> right where it is used, so both versions stay side by side.
/// </summary>
public static class Lang
{
    private static readonly string SettingsFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PemPfxConverter", "language.txt");

    /// <summary>Default: German on German Windows, English everywhere else.</summary>
    public static Language Current { get; set; } =
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? Language.German : Language.English;

    public static bool IsGerman => Current == Language.German;

    public static string T(string german, string english) => IsGerman ? german : english;

    /// <summary>Formats a date in the usual style of the current language.</summary>
    public static string Date(DateTime d) => IsGerman ? d.ToString("dd.MM.yyyy") : d.ToString("yyyy-MM-dd");

    public static void Load()
    {
        try
        {
            if (!File.Exists(SettingsFile)) return;
            Current = File.ReadAllText(SettingsFile).Trim() == "de" ? Language.German : Language.English;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
            File.WriteAllText(SettingsFile, IsGerman ? "de" : "en");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
