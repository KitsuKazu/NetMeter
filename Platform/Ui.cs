using System.Globalization;

namespace Meter;

public static class Ui
{
    static readonly string SystemLanguage = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
    public static bool English { get; private set; }
    public static string Language => English ? "en-US" : "ru-RU";
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Language);
    public static string T(string ru, string en) => English ? en : ru;

    public static void Select(string? language)
    {
        English = (language ?? SystemLanguage) != "ru";
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = Culture;
    }
}
