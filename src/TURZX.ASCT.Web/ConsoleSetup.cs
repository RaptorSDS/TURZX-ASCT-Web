using System.Text.Json;
using TURZX.StarCitizen.Bridge;
using TURZX.StarCitizen.Localization;

namespace TURZX.StarCitizen.Web;

/// <summary>
/// Setup in the console window, shared by ASCT Web and ASCT Web_IN (linked there): key T turns the game's telemetry
/// on (Web_IN also the actions), key P sets the SC 5.0 passphrase that all TURZX programs share, and the small
/// settings.json both keep (Network, GameFolder).
/// </summary>
internal static class ConsoleSetup
{
    /// <summary>The console lock of the program (so setup text does not mix with log lines).</summary>
    public static Lock Gate { get; set; } = new();

    // ---------------------------------------------------------------- settings.json

    // ---------------------------------------------------------------- language (key G, --language)

    /// <summary>
    /// Sets the language at start: --language, else "Language" in settings.json. Without one: a program that already
    /// ran here (files in its folder, made by the German-only versions) keeps German, so an update never changes
    /// anything; only a fresh install starts with <see cref="LanguageDefault.Code"/>. The choice is saved.
    /// </summary>
    public static void InitLanguage(string folder, string settingsFile, string? argument)
    {
        string? saved = argument ?? LoadSetting(settingsFile, "Language");
        if (saved is null)
        {
            bool ranBefore = Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any();
            saved = ranBefore ? "de" : LanguageDefault.Code;
        }
        Localizer.Initialize(saved);
        SaveSetting(settingsFile, "Language", Localizer.NormalizePreference(saved));
    }

    /// <summary>Key G: pick the language of the console, the pages and the pictures (at once, no restart).</summary>
    public static void ChooseLanguage(string settingsFile)
    {
        IReadOnlyList<string> codes = Localizer.AvailableLanguages;
        int count = Math.Min(codes.Count, 9);
        lock (Gate)
        {
            Console.WriteLine();
            Console.WriteLine(Localizer.F("con.language.now", Localizer.DisplayName(Localizer.Language)));
            for (int n = 0; n < count; n++)
                Console.WriteLine($"  [{n + 1}] {Localizer.DisplayName(codes[n])} ({codes[n]})");
            Console.WriteLine(Localizer.T("con.language.keys"));
        }
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            char c = char.ToUpperInvariant(key.KeyChar);
            string? pick = c == 'A' ? "auto" : c is >= '1' and <= '9' && c - '0' <= count ? codes[c - '1'] : null;
            if (key.Key == ConsoleKey.Escape) { Log(Localizer.T("con.cancelled")); return; }
            if (pick is null) continue;
            Localizer.SetLanguage(pick);
            SaveSetting(settingsFile, "Language", pick);
            Log(Localizer.F("con.language.set", Localizer.DisplayName(Localizer.Language)));
            return;
        }
    }

    /// <summary>One text value from settings.json (Network, GameFolder, Language), or null.</summary>
    public static string? LoadSetting(string file, string key)
    {
        try
        {
            if (File.Exists(file))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
                if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                    doc.RootElement.TryGetProperty(key, out JsonElement n) && n.ValueKind == JsonValueKind.String)
                    return n.GetString();
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>Writes one text value into settings.json and keeps the others.</summary>
    public static void SaveSetting(string file, string key, string value)
    {
        try
        {
            var values = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string k in new[] { "Network", "GameFolder", "Language" })
                if (LoadSetting(file, k) is { } v) values[k] = v;
            values[key] = value;
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(values, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // ---------------------------------------------------------------- passphrase (key P)

    /// <summary>
    /// Key P: the passphrase from the game's options (SC 5.0), typed or pasted (right click / Ctrl+V), shown as *.
    /// Saved once for all TURZX programs. Empty input removes it. Returns true when something changed.
    /// </summary>
    public static bool EditPassphrase(string? gameLog = null)
    {
        Log(Localizer.F("con.pass.now", SharedPassphrase.Status(gameLog)));
        Write(Localizer.T("con.pass.prompt") + " ");
        var typed = new System.Text.StringBuilder();
        while (true)
        {
            ConsoleKeyInfo k = Console.ReadKey(intercept: true);
            if (k.Key == ConsoleKey.Enter) break;
            if (k.Key == ConsoleKey.Escape) { Write(Localizer.T("con.pass.cancelled") + "\n"); return false; }
            if (k.Key == ConsoleKey.Backspace) { if (typed.Length > 0) { typed.Length--; Write("\b \b"); } continue; }
            // The game takes printable ASCII only (space to ~).
            if (k.KeyChar is < ' ' or > '~' || typed.Length >= SharedPassphrase.MaxLength) continue;
            typed.Append(k.KeyChar);
            Write("*");
        }
        Write("\n");
        string? value = SharedPassphrase.Clean(typed.ToString());
        if (!SharedPassphrase.Save(value))
        {
            Log(Localizer.F("con.pass.save_failed", SharedPassphrase.File_));
            return false;
        }
        Log(value is null
            ? Localizer.T("con.pass.removed")
            : Localizer.F("con.pass.saved", value.Length));
        return true;
    }

    // ---------------------------------------------------------------- telemetry switch (key T)

    /// <summary>
    /// Key T: shows whether the telemetry is on and turns it on: the user variable for SC 4.10 and user.cfg in the
    /// game folder(s) for SC 5.0. With <paramref name="actions"/> (Web_IN) also the line that lets tools press
    /// buttons in the game.
    /// </summary>
    public static void TelemetryMenu(string settingsFile, string? gameLog, bool actions, bool debugInfo = false)
    {
        List<string> folders = TelemetrySwitch.FindChannels(LoadSetting(settingsFile, "GameFolder"), gameLog);
        if (folders.Count > 9) folders = folders[..9];
        lock (Gate)
        {
            Console.WriteLine();
            Console.WriteLine(Localizer.T(actions ? "con.tele.title_actions" : "con.tele.title"));
            Console.WriteLine("  " + Localizer.F("con.tele.variable", TelemetrySwitch.Variable,
                TelemetrySwitch.VariableOn() ? Localizer.T("con.tele.var_on")
                : TelemetrySwitch.VariableValue() is { } v ? Localizer.F("con.tele.var_off", v) : Localizer.T("con.tele.var_unset")));
            if (folders.Count == 0)
                Console.WriteLine("  " + Localizer.T("con.tele.no_folder"));
            for (int n = 0; n < folders.Count; n++)
                Console.WriteLine($"  [{n + 1}] {folders[n]}   {TelemetrySwitch.CfgState(folders[n])}" +
                    (actions ? $", {TelemetrySwitch.ActionsState(folders[n])}" : "") +
                    (debugInfo ? $", {TelemetrySwitch.DebugState(folders[n])}" : "") + " (SC 5.0)");
            Console.WriteLine("  " + Localizer.F("con.tele.passphrase", SharedPassphrase.Status(gameLog)));
            if (GameProfile.External(gameLog))
                Console.WriteLine(Localizer.T("con.tele.external"));
            Console.WriteLine(Localizer.T("con.tele.keys_all") + (folders.Count > 0 ? "   " + Localizer.F("con.tele.keys_folder", folders.Count) : "") +
                "   " + Localizer.T("con.tele.keys_rest"));
        }

        List<string>? chosen = null;
        bool variableOnly = false;
        while (chosen is null && !variableOnly)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            char c = char.ToUpperInvariant(key.KeyChar);
            if (key.Key == ConsoleKey.Escape || c == 'N') { Log(Localizer.T("con.tele.cancelled")); return; }
            if (c is 'J' or 'Y' or 'A') chosen = folders;
            else if (c == 'U') variableOnly = true;
            else if (c is >= '1' and <= '9' && c - '0' <= folders.Count) chosen = [folders[c - '1']];
            else if (c == 'O')
            {
                Write(Localizer.T("con.tele.folder_prompt") + " ");
                string? text = ReadPathLine();
                if (text is null) { Log(Localizer.T("con.tele.cancelled")); return; }
                if (TelemetrySwitch.ResolveFolder(text) is not { } folder) { Log(Localizer.F("con.tele.folder_not_found", text)); return; }
                SaveSetting(settingsFile, "GameFolder", folder);
                chosen = [folder];
            }
        }

        if (variableOnly) Log(TelemetrySwitch.SetVariable());
        else
        {
            foreach (string line in TelemetrySwitch.EnableAll(chosen!, actions, debugInfo)) Log(line);
            if (chosen!.Count == 0) Log(Localizer.T("con.tele.no_folder_hint"));
        }
        Log(TelemetrySwitch.RestartHint);
        lock (Gate) Console.WriteLine(TelemetrySwitch.GameOptionsHint(actions, debugInfo));
    }

    /// <summary>Reads a folder path key by key (printable characters, at most 260); Enter takes it, Esc cancels (null).</summary>
    public static string? ReadPathLine()
    {
        var text = new System.Text.StringBuilder(260);
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) { Write("\n"); return text.ToString(); }
            if (key.Key == ConsoleKey.Escape) { Write("\n"); return null; }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (text.Length > 0) { text.Length--; Write("\b \b"); }
                continue;
            }
            if (!char.IsControl(key.KeyChar) && text.Length < 260)
            {
                text.Append(key.KeyChar);
                Write(key.KeyChar.ToString());
            }
        }
    }

    private static void Log(string text)
    {
        lock (Gate)
            Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {text}");
    }

    private static void Write(string text)
    {
        lock (Gate)
            Console.Write(text);
    }
}
