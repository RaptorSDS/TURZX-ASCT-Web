using TURZX.StarCitizen.Localization;

namespace TURZX.StarCitizen.Bridge;

/// <summary>
/// The SC 5.0 telemetry passphrase, kept once for all TURZX programs (ASCT Mini, ASCT Web, ASCT Web_IN, runner + bridge)
/// in %APPDATA%\TURZX.SC\passphrase.txt. Entered in any of them, the others use it at their next connect, so a
/// passphrase made new in the game ("New Game Telemetry Passphrase") only has to be typed in once.
/// The game makes it as 3 words joined by "-"; players can also set their own, up to 128 printable ASCII characters.
/// Normally nothing has to be typed: the game keeps its passphrase in the player profile (USER\Client\…\Profiles\
/// default\attributes.xml, like the official StarDeck plugin reads it), see <see cref="GameProfile"/>.
/// The passphrase is never written to a log or shown in full.
/// </summary>
internal static class SharedPassphrase
{
    public const int MaxLength = 128;

    /// <summary>SC 5.0: also read from this user variable when nothing is saved.</summary>
    public const string Variable = "SC_TELEMETRY_PASSPHRASE";

    public static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TURZX.SC");

    public static string File_ => Path.Combine(Folder, "passphrase.txt");

    /// <summary>True for what the game accepts: 1-128 printable ASCII characters (space to ~).</summary>
    public static bool IsValid(string? s) => s is { Length: > 0 and <= MaxLength } && s.All(c => c is >= ' ' and <= '~');

    /// <summary>Spaces and line breaks around it removed, control characters dropped, at most 128 characters;
    /// null when nothing is left.</summary>
    public static string? Clean(string? text)
    {
        if (text is null) return null;
        string s = new string(text.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (s.Length > MaxLength) s = s[..MaxLength];
        return s.Length == 0 ? null : s;
    }

    /// <summary>True for the game's own form "word-word-word" (used to offer clipboard text).</summary>
    public static bool LooksLikeGames(string? text) =>
        Clean(text) is { } s && s.Length <= 64 && s.Split('-') is { Length: 3 } parts && parts.All(p => p.Length > 0 && p.All(char.IsLetter));

    /// <summary>The saved passphrase, else the user variable, else null (SC 4.10 needs none).</summary>
    public static string? Load()
    {
        try
        {
            if (File.Exists(File_) && Clean(File.ReadAllText(File_)) is { } saved) return saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return Clean(Environment.GetEnvironmentVariable(Variable));
    }

    /// <summary>True when a passphrase is saved in the shared file (not only the user variable).</summary>
    public static bool Saved()
    {
        try { return File.Exists(File_) && Clean(File.ReadAllText(File_)) is not null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Saves it for all programs; null or empty removes it. Returns false when the file cannot be written.</summary>
    public static bool Save(string? passphrase)
    {
        try
        {
            if (Clean(passphrase) is { } value)
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(File_, value);
                ResetRefused();
            }
            else if (File.Exists(File_))
                File.Delete(File_);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Older versions kept one passphrase per program: the first one found moves to the shared file
    /// (only when none is saved there yet).</summary>
    public static void Migrate(params string?[] older)
    {
        if (Saved()) return;
        foreach (string? old in older)
            if (Clean(old) is { } value) { Save(value); return; }
    }

    // ---- Which passphrase to send -------------------------------------------------------------------------------
    // Several places can hold one: the program's own override (--passphrase, sc-bridge.json), the game profile,
    // the shared file and the user variable. The first one the game has not refused is sent; a refused one is
    // skipped for a minute (the official client never retries a refused passphrase at once either).

    private static readonly Lock gate = new();
    private static readonly Dictionary<string, DateTime> refused = new(StringComparer.Ordinal);
    private static string? accepted;
    private static readonly TimeSpan RefusedFor = TimeSpan.FromMinutes(1);

    /// <summary>Where a passphrase came from, for status lines.</summary>
    public enum Source { Program, UserCfg, GameProfile, Saved, Variable }

    /// <summary>All passphrases that could be the right one, best first, each value once.</summary>
    public static List<(string Value, Source From)> Candidates(string? programValue, string? gameLog)
    {
        var list = new List<(string, Source)>();
        void Add(string? value, Source from)
        {
            if (Clean(value) is { } v && IsValid(v) && !list.Exists(x => x.Item1 == v)) list.Add((v, from));
        }
        Add(programValue, Source.Program);
        // A passphrase set in user.cfg is the one the game uses (official SDK docs); else the one it made itself.
        Add(GameProfile.CfgValue(gameLog, GameProfile.PassphraseKey), Source.UserCfg);
        Add(GameProfile.Passphrase(gameLog), Source.GameProfile);
        try { if (File.Exists(File_)) Add(File.ReadAllText(File_), Source.Saved); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Add(Environment.GetEnvironmentVariable(Variable), Source.Variable);
        return list;
    }

    /// <summary>
    /// The passphrase to send now: the one the game accepted last (while it is still a candidate), else the first
    /// candidate not refused lately. <paramref name="allRefused"/>: there are candidates but the game refused them
    /// all (then nothing is sent until one changes). Null without candidates: no header at all (SC 4.10).
    /// </summary>
    public static string? Pick(string? programValue, string? gameLog, out bool allRefused)
    {
        List<(string Value, Source From)> all = Candidates(programValue, gameLog);
        allRefused = false;
        if (all.Count == 0) return null;
        lock (gate)
        {
            DateTime now = DateTime.UtcNow;
            foreach (string old in refused.Where(r => now - r.Value > RefusedFor).Select(r => r.Key).ToList())
                refused.Remove(old);
            if (accepted is not null && all.Exists(c => c.Value == accepted) && !refused.ContainsKey(accepted))
                return accepted;
            foreach ((string value, _) in all)
                if (!refused.ContainsKey(value)) return value;
        }
        allRefused = true;
        return null;
    }

    /// <summary>The game answered a call made with this passphrase.</summary>
    public static void MarkAccepted(string? value)
    {
        if (value is null) return;
        lock (gate) { accepted = value; refused.Remove(value); }
    }

    /// <summary>The game refused this passphrase (UNAUTHENTICATED).</summary>
    public static void MarkRefused(string? value)
    {
        if (value is null) return;
        lock (gate) { refused[value] = DateTime.UtcNow; if (accepted == value) accepted = null; }
    }

    /// <summary>Forget refusals, e.g. after the player typed a new passphrase.</summary>
    public static void ResetRefused()
    {
        lock (gate) refused.Clear();
    }

    /// <summary>Which passphrase would be sent and where it comes from, masked, for status lines.</summary>
    public static string Status(string? gameLog, string? programValue = null)
    {
        List<(string Value, Source From)> all = Candidates(programValue, gameLog);
        if (all.Count == 0) return Localizer.T("passphrase.status.none");
        (string value, Source from) = all[0];
        string where = from switch
        {
            Source.Program => Localizer.T("passphrase.source.program"),
            Source.UserCfg => Localizer.T("passphrase.source.user_cfg"),
            Source.GameProfile => Localizer.T("passphrase.source.game_profile"),
            Source.Saved => Localizer.T("passphrase.source.saved"),
            _ => Localizer.F("passphrase.source.variable", Variable),
        };
        return $"{Masked(value)}, {where}" + (all.Count > 1 ? " " + Localizer.F("passphrase.status.alternatives", all.Count - 1) : "");
    }

    /// <summary>The first 3 characters and the length, for status lines.</summary>
    public static string Masked(string? passphrase) => Clean(passphrase) is not { } s ? Localizer.T("passphrase.masked.none")
        : Localizer.F("passphrase.masked.format", s[..Math.Min(3, s.Length)], s.Length);
}

/// <summary>
/// Reads the passphrase the game saved in the player profile: &lt;game folder&gt;\USER\Client\&lt;n&gt;\Profiles\default\
/// attributes.xml, row &lt;Attr name="GameTelemetryPassphrase" value="…"/&gt;. Same place the official StarDeck plugin
/// reads it from (cig-oss/sc-stardeck-plugin, game_install.rs). Game folders: the one of the running game, else the
/// one of the Game.log, else the usual install places. Read at most every 3 s.
/// </summary>
internal static class GameProfile
{
    public const string Attribute = "GameTelemetryPassphrase";
    private static readonly Lock gate = new();
    private static (string? Value, string? File) last;
    private static DateTime lastRead;
    private static List<string>? installs;
    private static DateTime installsRead;

    /// <summary>user.cfg: a passphrase chosen by the player (the game then makes none).</summary>
    public const string PassphraseKey = "server.game.telemetry.passphrase";
    /// <summary>user.cfg: TCP port of the service (default 2942, 1024-65535).</summary>
    public const string PortKey = "grpc.client.server.port";
    /// <summary>user.cfg: 1 = "External" (all network interfaces, unencrypted), 0 = Local Only.</summary>
    public const string ExternalKey = "grpc.client.server.external";

    /// <summary>A value from user.cfg of the running game (else the Game.log's, else the first install that has the
    /// line), or null. Read at most every 3 s per key.</summary>
    public static string? CfgValue(string? gameLog, string key)
    {
        lock (gate)
        {
            if (cfgCache.TryGetValue(key, out var hit) && DateTime.UtcNow - hit.Time < TimeSpan.FromSeconds(3)) return hit.Value;
            string? value = null;
            foreach (string root in Roots(gameLog))
                if (TelemetrySwitch.CfgValue(root, key) is { Length: > 0 } v) { value = v; break; }
            cfgCache[key] = (value, DateTime.UtcNow);
            return value;
        }
    }

    private static readonly Dictionary<string, (string? Value, DateTime Time)> cfgCache = new(StringComparer.Ordinal);

    /// <summary>The game's address when user.cfg moves the port (grpc.client.server.port), else null.</summary>
    public static string? CfgAddress(string? gameLog) =>
        int.TryParse(CfgValue(gameLog, PortKey), out int port) && port is >= 1024 and <= 65535 && port != 2942
            ? $"http://127.0.0.1:{port}" : null;

    /// <summary>True when user.cfg sets "Local Services Access" to External (grpc.client.server.external = 1).</summary>
    public static bool External(string? gameLog) => CfgValue(gameLog, ExternalKey)?.Trim() == "1";

    /// <summary>The newest valid passphrase from a profile, or null.</summary>
    public static string? Passphrase(string? gameLog) => Find(gameLog).Value;

    /// <summary>The passphrase and the profile file it came from (for status lines), or nulls.</summary>
    public static (string? Value, string? File) Find(string? gameLog)
    {
        if (!OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("TURZX_SC_PROFILE_ROOT") is null)
            return (null, null);
        lock (gate)
        {
            if (DateTime.UtcNow - lastRead < TimeSpan.FromSeconds(3)) return last;
            lastRead = DateTime.UtcNow;
            last = (null, null);
            foreach (string root in Roots(gameLog))
                foreach (string file in ProfileFiles(root))
                    if (Read(file) is { } value) return last = (value, file);
            return last;
        }
    }

    private static IEnumerable<string> Roots(string? gameLog)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Environment.GetEnvironmentVariable("TURZX_SC_PROFILE_ROOT") is { Length: > 0 } test) seen.Add(test);
        if (RunningRoot() is { } running) seen.Add(running);
        if (!string.IsNullOrEmpty(gameLog) && Path.GetDirectoryName(gameLog) is { Length: > 0 } logRoot) seen.Add(logRoot);
        if (installs is null || DateTime.UtcNow - installsRead > TimeSpan.FromMinutes(1))
        {
            installs = TelemetrySwitch.FindChannels(null, null);
            installsRead = DateTime.UtcNow;
        }
        foreach (string i in installs) seen.Add(i);
        return seen.Where(Directory.Exists).ToList();
    }

    /// <summary>The game folder (LIVE, PTU, …) of the running StarCitizen.exe: …\LIVE\Bin64\StarCitizen.exe.</summary>
    private static string? RunningRoot()
    {
        try
        {
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("StarCitizen"))
                using (p)
                {
                    try
                    {
                        if (p.MainModule?.FileName is { } exe && Path.GetDirectoryName(Path.GetDirectoryName(exe)) is { } root)
                            return root;
                    }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception
                                                  or NotSupportedException) { }
                }
        }
        catch (Exception e) when (e is InvalidOperationException or PlatformNotSupportedException) { }
        return null;
    }

    /// <summary>USER\Client\*\Profiles\default\attributes.xml under the game folder, newest first.</summary>
    public static List<string> ProfileFiles(string root)
    {
        try
        {
            string clients = Path.Combine(root, "USER", "Client");
            if (!Directory.Exists(clients)) return [];
            return Directory.GetDirectories(clients)
                .Select(c => Path.Combine(c, "Profiles", "default", "attributes.xml"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The passphrase row of one attributes.xml, or null (missing, empty, invalid or unreadable).</summary>
    public static string? Read(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null };
            using var xml = System.Xml.XmlReader.Create(stream, settings);
            while (xml.Read())
                if (xml.NodeType == System.Xml.XmlNodeType.Element && xml.Name == "Attr" && xml.GetAttribute("name") == Attribute)
                    return SharedPassphrase.Clean(xml.GetAttribute("value")) is { } v && SharedPassphrase.IsValid(v) ? v : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Xml.XmlException) { }
        return null;
    }
}
