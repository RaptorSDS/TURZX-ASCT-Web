using System.Text.RegularExpressions;

namespace TURZX.StarCitizen.Bridge;

/// <summary>
/// Turns the game's telemetry on, for both game versions at once:
/// SC 4.10 (LIVE) reads the user environment variable GRPC_CLIENT_SERVER_ENABLED=true,
/// SC 5.0 reads "server.game.telemetry.enabled = 1" from user.cfg in the game folder (LIVE, PTU, ...).
/// SC 5.0 can also let tools press buttons in the game ("Game Telemetry Actions"): only ASCT Web_IN turns that on
/// (<see cref="ActionsKey"/>), the display programs never do.
/// Shared by ASCT Mini, ASCT Web, ASCT Web_IN, the bridge and the runner (linked there).
/// </summary>
internal static partial class TelemetrySwitch
{
    public const string Variable = "GRPC_CLIENT_SERVER_ENABLED";
    public const string CfgKey = "server.game.telemetry.enabled";
    /// <summary>SC 5.0: lets tools trigger game actions (Web_IN only).</summary>
    public const string ActionsKey = "server.game.telemetry.trigger.actions.enabled";
    /// <summary>SC 5.0: debug statistics (FPS, CPU/GPU ms, VRAM, ping, server FPS) about once per second. Only ASCT Web
    /// shows them (performance page); named in the official StarDeck README.</summary>
    public const string DebugKey = "server.game.telemetry.debug.displayinfo";
    private static readonly string[] Channels = ["LIVE", "PTU", "EPTU", "TECH-PREVIEW", "HOTFIX"];

    private static Regex CfgLine(string key) => new(
        @"^[ \t]*" + Regex.Escape(key) + @"[ \t]*=[ \t]*(?<value>[^\r\n;]*?)[ \t]*(?=\r?$)", RegexOptions.Multiline | RegexOptions.IgnoreCase);

    /// <summary>Value of the user variable, or null when it is not set.</summary>
    public static string? VariableValue() => Environment.GetEnvironmentVariable(Variable, EnvironmentVariableTarget.User);

    public static bool VariableOn() => string.Equals(VariableValue()?.Trim(), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>"1", "0" (or another value) as written in user.cfg, or null when the line or the file is missing.</summary>
    public static string? CfgValue(string channelFolder, string key = CfgKey)
    {
        string cfg = Path.Combine(channelFolder, "user.cfg");
        try
        {
            if (!File.Exists(cfg)) return null;
            Match m = CfgLine(key).Match(File.ReadAllText(cfg));
            return m.Success ? m.Groups["value"].Value.Trim() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Game folders (LIVE, PTU, ...) that exist: the remembered one, the one of the Game.log, then the usual
    /// install places on every local drive.
    /// </summary>
    public static List<string> FindChannels(string? remembered, string? gameLog)
    {
        var found = new List<string>();
        void Add(string? folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) return;
            try
            {
                string full = Path.GetFullPath(folder.Trim().Trim('"'));
                if (Directory.Exists(full) && !found.Contains(full, StringComparer.OrdinalIgnoreCase)) found.Add(full);
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException) { }
        }

        Add(remembered);
        if (!string.IsNullOrEmpty(gameLog)) Add(Path.GetDirectoryName(gameLog));
        string[] roots =
        [
            @"Program Files\Roberts Space Industries\StarCitizen",
            @"Roberts Space Industries\StarCitizen",
            @"StarCitizen",
            @"Games\Roberts Space Industries\StarCitizen",
            @"Games\StarCitizen",
        ];
        foreach (DriveInfo drive in SafeDrives())
            foreach (string root in roots)
                foreach (string channel in Channels)
                    Add(Path.Combine(drive.RootDirectory.FullName, root, channel));
        return found;
    }

    private static IEnumerable<DriveInfo> SafeDrives()
    {
        DriveInfo[] all;
        try { all = DriveInfo.GetDrives(); } catch (IOException) { yield break; }
        foreach (DriveInfo d in all)
        {
            bool ok;
            try { ok = d.DriveType == DriveType.Fixed && d.IsReady; } catch (IOException) { ok = false; }
            if (ok) yield return d;
        }
    }

    /// <summary>
    /// A folder typed by the user: the game folder itself (LIVE, PTU, ...) or the StarCitizen folder above it
    /// (then LIVE). Null when it does not exist.
    /// </summary>
    public static string? ResolveFolder(string text)
    {
        text = text.Trim().Trim('"');
        if (text.Length == 0) return null;
        try
        {
            string full = Path.GetFullPath(text);
            if (!Directory.Exists(full)) return null;
            string live = Path.Combine(full, "LIVE");
            bool isChannel = Channels.Any(c => string.Equals(Path.GetFileName(full.TrimEnd('\\', '/')), c, StringComparison.OrdinalIgnoreCase));
            return !isChannel && Directory.Exists(live) ? live : full;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException) { return null; }
    }

    /// <summary>Sets the user variable (SC 4.10). Returns a line for the log.</summary>
    public static string SetVariable()
    {
        if (VariableOn()) return $"Umgebungsvariable {Variable}=true war schon gesetzt (SC 4.10).";
        Environment.SetEnvironmentVariable(Variable, "true", EnvironmentVariableTarget.User);
        return $"Umgebungsvariable {Variable}=true gesetzt (Benutzer, SC 4.10).";
    }

    /// <summary>
    /// Writes "server.game.telemetry.enabled = 1" into user.cfg (SC 5.0): an existing line with another value
    /// is changed, a missing line is added. A backup user.cfg.bak-... is made before the file is changed.
    /// Returns a line for the log.
    /// </summary>
    public static string SetCfg(string channelFolder, string key = CfgKey)
    {
        string cfg = Path.Combine(channelFolder, "user.cfg");
        try
        {
            string current = File.Exists(cfg) ? File.ReadAllText(cfg) : "";
            Match m = CfgLine(key).Match(current);
            if (m.Success && m.Groups["value"].Value.Trim() == "1")
                return $"{cfg}: {key} = 1 stand schon drin (SC 5.0).";

            string updated;
            if (m.Success)
                updated = current[..m.Index] + $"{key} = 1" + current[(m.Index + m.Length)..];
            else
            {
                string prefix = current.Length > 0 && !current.EndsWith('\n') ? Environment.NewLine : "";
                updated = current + prefix + $"{key} = 1" + Environment.NewLine;
            }
            if (File.Exists(cfg))
            {
                string backup = $"{cfg}.bak-{DateTime.Now:yyyyMMdd-HHmmss}";
                for (int n = 2; File.Exists(backup); n++) backup = $"{cfg}.bak-{DateTime.Now:yyyyMMdd-HHmmss}-{n}";
                File.Copy(cfg, backup);
            }
            File.WriteAllText(cfg, updated);
            return m.Success
                ? $"{cfg}: {key} von {m.Groups["value"].Value.Trim()} auf 1 geändert (SC 5.0)."
                : $"{cfg}: {key} = 1 eingetragen (SC 5.0).";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{cfg} lässt sich nicht schreiben ({e.Message}). Evtl. das Fenster als Administrator starten.";
        }
    }

    public const string RestartHint =
        "RSI Launcher ganz beenden (auch das Tray-Symbol), neu starten und das Spiel starten. In SC 5.0 zusätzlich in den Spieloptionen die Telemetrie einschalten.";

    /// <summary>What to set in the game's options (SC 5.0: Options › Comms, FOIP, VR &amp; Head Tracking, at the bottom).</summary>
    public static string GameOptionsHint(bool actions, bool debugInfo) =>
        "Im Spiel unter Optionen › Comms, FOIP, VR & Head Tracking (ganz unten):\n" +
        "  • Game Telemetry: an\n" +
        (actions ? "  • Game Telemetry Actions: an (nur für die Tasten von ASCT Web_IN)\n" : "  • Game Telemetry Actions: für dieses Programm nicht nötig\n") +
        (debugInfo ? "  • Game Telemetry Debug Info: an, wenn die Performance-Seite FPS/CPU/GPU zeigen soll\n" : "") +
        "  • Game Telemetry Passphrase: wird automatisch aus dem Spielprofil gelesen; nur falls das nicht klappt:\n" +
        "    anklicken = in die Zwischenablage kopiert, dann hier einfügen\n" +
        "  • Local Services Access: „Local Only“ lassen (die TURZX-Programme laufen auf diesem PC)";

    /// <summary>Short state text for the debug-info line of one game folder.</summary>
    public static string DebugState(string channelFolder) => CfgValue(channelFolder, DebugKey) switch
    {
        "1" => "Debug-Info: an",
        null => "Debug-Info: Zeile fehlt",
        { } v => $"Debug-Info: aus (= {v})",
    };

    /// <summary>Short state text for the actions line of one game folder.</summary>
    public static string ActionsState(string channelFolder) => CfgValue(channelFolder, ActionsKey) switch
    {
        "1" => "Aktionen: an (= 1)",
        null => "Aktionen: Zeile fehlt",
        { } v => $"Aktionen: aus (= {v})",
    };

    /// <summary>
    /// Telemetry on in every given (or found) game folder; with <paramref name="actions"/> also the actions line.
    /// Returns the log lines. Used by the tray programs (Mini, runner) and by the consoles.
    /// </summary>
    public static List<string> EnableAll(IEnumerable<string> folders, bool actions, bool debugInfo = false)
    {
        var lines = new List<string> { SetVariable() };
        foreach (string f in folders)
        {
            lines.Add(SetCfg(f));
            if (actions) lines.Add(SetCfg(f, ActionsKey));
            if (debugInfo) lines.Add(SetCfg(f, DebugKey));
        }
        return lines;
    }

    /// <summary>Short state text for one game folder.</summary>
    public static string CfgState(string channelFolder) => CfgValue(channelFolder) switch
    {
        "1" => "user.cfg: an (= 1)",
        null => "user.cfg: Zeile fehlt",
        { } v => $"user.cfg: aus (= {v})",
    };

    /// <summary>--enable [folder]: same as key T, without questions.</summary>
    public static int EnableFromCommandLine(string? folderArg, string? remembered, string? gameLog, bool actions = false)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.WriteLine(SetVariable());
        List<string> folders;
        if (!string.IsNullOrWhiteSpace(folderArg))
        {
            if (ResolveFolder(folderArg) is not { } one)
            {
                Console.Error.WriteLine($"Ordner nicht gefunden: {folderArg} (z. B. C:\\Program Files\\Roberts Space Industries\\StarCitizen\\LIVE)");
                return 1;
            }
            folders = [one];
        }
        else
            folders = FindChannels(remembered, gameLog);
        if (folders.Count == 0)
            Console.WriteLine("Kein Star-Citizen-Ordner gefunden: für SC 5.0 --enable \"…\\StarCitizen\\LIVE\" angeben.");
        foreach (string f in folders)
        {
            Console.WriteLine(SetCfg(f));
            if (actions) Console.WriteLine(SetCfg(f, ActionsKey));
        }
        Console.WriteLine(RestartHint);
        Console.WriteLine(GameOptionsHint(actions, debugInfo: false));
        return 0;
    }
}
