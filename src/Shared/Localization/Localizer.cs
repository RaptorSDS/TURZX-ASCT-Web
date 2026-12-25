using System.Globalization;
using System.Reflection;
using System.Text;

namespace TURZX.StarCitizen.Localization;

/// <summary>
/// Small key=value localizer shared by the tray UI and the dashboards.
/// Catalogs live in locales\&lt;language&gt;.ini next to the executable. The same files are embedded in the assembly so a
/// missing, partial or unreadable external catalog still falls back gracefully. English is the final fallback.
/// </summary>
internal static class Localizer
{
    private const string ResourcePrefix = "locales/";
    private const string FallbackLanguage = "en";
    private const string Auto = "auto";
    private static readonly Lock Gate = new();
    private static Dictionary<string, Dictionary<string, string>> catalogs = new(StringComparer.OrdinalIgnoreCase);
    private static string[] languages = [FallbackLanguage];
    private static string active = FallbackLanguage;
    private static string preference = Auto;
    private static bool loaded;

    /// <summary>The language code used for lookups right now ("en", "de", "ru", or a newly added catalog).</summary>
    internal static string Language
    {
        get { lock (Gate) { EnsureLoaded(); return active; } }
    }

    /// <summary>The saved choice: "auto" or an explicit language code.</summary>
    internal static string Preference
    {
        get { lock (Gate) { EnsureLoaded(); return preference; } }
    }

    /// <summary>Language codes that have a catalog, English first, then alphabetical.</summary>
    internal static IReadOnlyList<string> AvailableLanguages
    {
        get { lock (Gate) { EnsureLoaded(); return languages; } }
    }

    /// <summary>Loads the catalogs and applies a saved preference. Safe to call more than once.</summary>
    internal static void Initialize(string? savedPreference)
    {
        lock (Gate)
        {
            EnsureLoaded();
            ApplyLocked(savedPreference);
        }
    }

    /// <summary>Applies a new choice immediately. Returns true when the effective language changed.</summary>
    internal static bool SetLanguage(string? newPreference)
    {
        lock (Gate)
        {
            EnsureLoaded();
            return ApplyLocked(newPreference);
        }
    }

    /// <summary>"auto", or a supported language code. Unknown values fall back to automatic selection.</summary>
    internal static string NormalizePreference(string? value)
    {
        lock (Gate)
        {
            EnsureLoaded();
            return NormalizeLocked(value);
        }
    }

    /// <summary>The effective language for a preference and UI culture.</summary>
    internal static string ResolveLanguage(string? savedPreference, CultureInfo culture)
    {
        lock (Gate)
        {
            EnsureLoaded();
            return ResolveLocked(savedPreference, culture);
        }
    }

    internal static string DisplayName(string code)
    {
        lock (Gate)
        {
            EnsureLoaded();
            if (catalogs.TryGetValue(code, out Dictionary<string, string>? catalog)
                && catalog.TryGetValue("locale.name", out string? name) && name.Length > 0)
                return name;
            return code.ToUpperInvariant();
        }
    }

    /// <summary>Looks up a key in the active language, then English; returns <paramref name="fallback"/> or the key when missing.</summary>
    internal static string T(string key, string? fallback = null)
    {
        lock (Gate)
        {
            EnsureLoaded();
            return LookupLocked(key, fallback);
        }
    }

    /// <summary>Formats a translated template. A missing or malformed translation never throws into the UI.</summary>
    internal static string F(string key, params object?[] args)
    {
        lock (Gate)
        {
            EnsureLoaded();
            foreach (string language in CandidatesLocked())
            {
                if (!catalogs.TryGetValue(language, out Dictionary<string, string>? catalog)
                    || !catalog.TryGetValue(key, out string? template))
                    continue;
                try { return string.Format(CultureInfo.CurrentCulture, template, args); }
                catch (FormatException) { }
            }
            return key;
        }
    }

    /// <summary>Parses UTF-8 INI text: full-line #/; comments, key=value (split at the first =), \n/\r/\t/\\ escapes.</summary>
    internal static Dictionary<string, string> Parse(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        using var reader = new StringReader(text.TrimStart('\uFEFF'));
        while (reader.ReadLine() is { } line)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed[0] is '#' or ';') continue;
            int equals = trimmed.IndexOf('=');
            if (equals <= 0) continue;   // not a key=value line: ignore it instead of breaking the UI
            string key = trimmed[..equals].Trim();
            if (key.Length == 0) continue;
            result[key] = Unescape(trimmed[(equals + 1)..].Trim());
        }
        return result;
    }

    private static string Unescape(string value)
    {
        if (!value.Contains('\\')) return value;
        var builder = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c != '\\' || i + 1 >= value.Length)
            {
                builder.Append(c);
                continue;
            }
            char next = value[++i];
            builder.Append(next switch
            {
                'n' => '\n',
                'r' => '\r',
                't' => '\t',
                '\\' => '\\',
                _ => '\\',   // unknown escapes stay literal (e.g. C:\Program Files)
            });
            if (next is not ('n' or 'r' or 't' or '\\')) builder.Append(next);
        }
        return builder.ToString();
    }

    private static IEnumerable<string> CandidatesLocked()
    {
        yield return active;
        if (active != FallbackLanguage) yield return FallbackLanguage;
    }

    private static string LookupLocked(string key, string? fallback)
    {
        if (string.IsNullOrEmpty(key)) return fallback ?? "";
        foreach (string language in CandidatesLocked())
            if (catalogs.TryGetValue(language, out Dictionary<string, string>? catalog)
                && catalog.TryGetValue(key, out string? value))
                return value;
        return fallback ?? key;
    }

    private static bool ApplyLocked(string? savedPreference)
    {
        string before = active;
        preference = NormalizeLocked(savedPreference);
        active = ResolveLocked(preference, CultureInfo.CurrentUICulture);
        return active != before;
    }

    private static string NormalizeLocked(string? value)
    {
        string code = (value ?? "").Trim().ToLowerInvariant();
        if (code.Length == 0 || code == Auto || code == "system") return Auto;
        return catalogs.ContainsKey(code) ? code : Auto;
    }

    private static string ResolveLocked(string? savedPreference, CultureInfo culture)
    {
        string wanted = NormalizeLocked(savedPreference);
        if (wanted != Auto) return wanted;
        string system = culture.TwoLetterISOLanguageName.ToLowerInvariant();
        return catalogs.ContainsKey(system) ? system : FallbackLanguage;
    }

    private static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        var embedded = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var external = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        Assembly assembly = typeof(Localizer).Assembly;
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(ResourcePrefix, StringComparison.OrdinalIgnoreCase)) continue;
            string name = resource[ResourcePrefix.Length..];
            if (!name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) continue;
            string code = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
            if (code.Length == 0) continue;
            using Stream? stream = assembly.GetManifestResourceStream(resource);
            if (stream is null) continue;
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            Merge(embedded, code, Parse(reader.ReadToEnd()));
        }

        string folder = Path.Combine(AppContext.BaseDirectory, "locales");
        try
        {
            if (Directory.Exists(folder))
                foreach (string file in Directory.EnumerateFiles(folder, "*.ini"))
                {
                    string code = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                    if (code.Length == 0) continue;
                    try { Merge(external, code, Parse(File.ReadAllText(file, Encoding.UTF8))); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

        var merged = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (string code in embedded.Keys.Concat(external.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var catalog = new Dictionary<string, string>(StringComparer.Ordinal);
            if (embedded.TryGetValue(code, out Dictionary<string, string>? builtIn))
                foreach (KeyValuePair<string, string> pair in builtIn) catalog[pair.Key] = pair.Value;
            if (external.TryGetValue(code, out Dictionary<string, string>? edited))
                foreach (KeyValuePair<string, string> pair in edited) catalog[pair.Key] = pair.Value;
            merged[code] = catalog;
        }
        catalogs = merged;
        languages = merged.Keys.OrderBy(c => c.Equals(FallbackLanguage, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(c => c, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static void Merge(Dictionary<string, Dictionary<string, string>> target, string code, Dictionary<string, string> lines)
    {
        if (!target.TryGetValue(code, out Dictionary<string, string>? catalog))
            target[code] = catalog = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in lines) catalog[pair.Key] = pair.Value;
    }
}
