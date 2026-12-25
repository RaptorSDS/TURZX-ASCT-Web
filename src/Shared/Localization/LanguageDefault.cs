namespace TURZX.StarCitizen.Localization;

/// <summary>
/// The language a fresh install (or a settings file without "Language") starts with. The only difference between
/// the two builds: branch main = English ("en"), branch deutsch = German ("de"). The tray menu can always switch,
/// including "auto" (Windows display language).
/// </summary>
internal static class LanguageDefault
{
    internal const string Code = "de";
}
