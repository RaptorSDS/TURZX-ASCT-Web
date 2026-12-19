using System.Text.Json;
using TURZX.StarCitizen.Bridge;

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

    /// <summary>One text value from settings.json (Network, GameFolder), or null.</summary>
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
            foreach (string k in new[] { "Network", "GameFolder" })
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
        Log($"Passphrase jetzt: {SharedPassphrase.Status(gameLog)}");
        Write("Normalerweise nicht nötig: die Passphrase wird selbst aus dem Spielprofil gelesen.\n" +
              "Sonst im Spiel: Optionen › Comms, FOIP, VR & Head Tracking › Game Telemetry Passphrase anklicken\n" +
              "(kopiert sie), hier einfügen und Enter. Leer + Enter = eingetragene entfernen, Esc = nichts ändern: ");
        var typed = new System.Text.StringBuilder();
        while (true)
        {
            ConsoleKeyInfo k = Console.ReadKey(intercept: true);
            if (k.Key == ConsoleKey.Enter) break;
            if (k.Key == ConsoleKey.Escape) { Write("abgebrochen\n"); return false; }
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
            Log($"Nicht gespeichert: {SharedPassphrase.File_} lässt sich nicht schreiben.");
            return false;
        }
        Log(value is null
            ? "Passphrase entfernt (für alle TURZX-Programme)."
            : $"Passphrase gespeichert ({value.Length} Zeichen), gilt für alle TURZX-Programme ab der nächsten Verbindung (max. 3 s).");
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
            Console.WriteLine(actions ? "Telemetrie und Aktionen im Spiel einschalten (SC 4.10 / 5.0)" : "Telemetrie im Spiel einschalten (SC 4.10 und 5.0)");
            Console.WriteLine($"  Umgebungsvariable {TelemetrySwitch.Variable} (SC 4.10): " +
                (TelemetrySwitch.VariableOn() ? "an (true)" : TelemetrySwitch.VariableValue() is { } v ? $"aus ({v})" : "nicht gesetzt"));
            if (folders.Count == 0)
                Console.WriteLine("  Kein Spielordner gefunden – mit O den Ordner eingeben (z. B. D:\\StarCitizen\\LIVE).");
            for (int n = 0; n < folders.Count; n++)
                Console.WriteLine($"  [{n + 1}] {folders[n]}   {TelemetrySwitch.CfgState(folders[n])}" +
                    (actions ? $", {TelemetrySwitch.ActionsState(folders[n])}" : "") +
                    (debugInfo ? $", {TelemetrySwitch.DebugState(folders[n])}" : "") + " (SC 5.0)");
            Console.WriteLine($"  Passphrase (SC 5.0): {SharedPassphrase.Status(gameLog)} – Taste P");
            if (GameProfile.External(gameLog))
                Console.WriteLine("  ACHTUNG: user.cfg setzt grpc.client.server.external = 1 („External“): das Spiel ist unverschlüsselt im\n" +
                                  "  ganzen Netz erreichbar. Für ASCT nicht nötig – im Spiel „Local Services Access“ auf „Local Only“ stellen.");
            Console.WriteLine("Tasten: J = alles einschalten" + (folders.Count > 0 ? $"   1-{folders.Count} = Variable + nur dieser Ordner" : "") +
                "   U = nur Umgebungsvariable   O = anderen Ordner eingeben   Esc = abbrechen");
        }

        List<string>? chosen = null;
        bool variableOnly = false;
        while (chosen is null && !variableOnly)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            char c = char.ToUpperInvariant(key.KeyChar);
            if (key.Key == ConsoleKey.Escape || c == 'N') { Log("Abgebrochen, nichts geändert."); return; }
            if (c is 'J' or 'Y' or 'A') chosen = folders;
            else if (c == 'U') variableOnly = true;
            else if (c is >= '1' and <= '9' && c - '0' <= folders.Count) chosen = [folders[c - '1']];
            else if (c == 'O')
            {
                Write("Ordner (LIVE, PTU … oder der StarCitizen-Ordner darüber): ");
                string? text = ReadPathLine();
                if (text is null) { Log("Abgebrochen, nichts geändert."); return; }
                if (TelemetrySwitch.ResolveFolder(text) is not { } folder) { Log($"Ordner nicht gefunden: {text}"); return; }
                SaveSetting(settingsFile, "GameFolder", folder);
                chosen = [folder];
            }
        }

        if (variableOnly) Log(TelemetrySwitch.SetVariable());
        else
        {
            foreach (string line in TelemetrySwitch.EnableAll(chosen!, actions, debugInfo)) Log(line);
            if (chosen!.Count == 0) Log("Kein Spielordner: für SC 5.0 Taste T und dann O drücken.");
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
