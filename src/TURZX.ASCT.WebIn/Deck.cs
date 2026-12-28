using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using TURZX.StarCitizen.Bridge.Telemetry;
using TURZX.StarCitizen.Localization;

namespace TURZX.StarCitizen.WebIn;

/// <summary>One button: what it shows, which game action it triggers and which telemetry value lights it.</summary>
internal sealed class DeckButton
{
    /// <summary>Text under the symbol (max. 14 characters).</summary>
    public string Label { get; set; } = "";
    /// <summary>Symbol name, see <see cref="Deck.Icons"/>.</summary>
    public string Icon { get; set; } = "dot";
    /// <summary>The game's action name (case-sensitive), e.g. v_power_toggle_shields.</summary>
    public string Action { get; set; } = "";
    /// <summary>Which state lights the button's lamp (see <see cref="Deck.LitKeys"/>); "mode" = operator mode,
    /// lit after the last successful press (the game does not send the operator mode).</summary>
    public string? Lit { get; set; }
    /// <summary>Hold time in ms for holdable actions (only v_invoke_ping in 5.0); null = a normal press.</summary>
    public int? HoldMs { get; set; }
    /// <summary>Needs a second tap within 2 s (eject, self destruct, …).</summary>
    public bool Confirm { get; set; }
    /// <summary>Colour group of the symbol: power, mode, flight, misc (default from the action).</summary>
    public string? Group { get; set; }
    /// <summary>Show the game's own symbol for the action (deck-icons\&lt;action&gt;.svg, from the official StarDeck
    /// plugin) when there is one; false = always the own symbol from <see cref="Icon"/>.</summary>
    public bool GameSymbol { get; set; } = true;
}

/// <summary>
/// The game's own UI symbols for actions: deck-icons\&lt;action&gt;.svg next to the exe, taken from the official StarDeck
/// plugin (cig-oss/sc-stardeck-plugin, tools/sc-icons, CIG asset licence in deck-icons\LICENSE.md: only as part of
/// this software, free, no endorsement). No maker or CIG logos (trademarks). Read once at start.
/// </summary>
internal static class DeckIcons
{
    private static readonly Dictionary<string, byte[]> icons = Load();

    private static Dictionary<string, byte[]> Load()
    {
        var map = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        string folder = Path.Combine(AppContext.BaseDirectory, "deck-icons");
        var boxes = LoadBoxes(folder);
        try
        {
            if (!Directory.Exists(folder)) return map;
            foreach (string file in Directory.GetFiles(folder, "*.svg"))
            {
                string action = Path.GetFileNameWithoutExtension(file);
                if (action.Length is > 0 and <= 80 && action.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_'))
                    map[action] = System.Text.Encoding.UTF8.GetBytes(Normalize(ForDarkKeys(File.ReadAllText(file)), boxes.GetValueOrDefault(action)));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return map;
    }

    /// <summary>The symbols are made for light-on-dark keys, but some parts are black (or have no colour, which
    /// draws black): on the dark keys of Web_IN they would vanish. Unset colour becomes white, black a light grey.</summary>
    private static string ForDarkKeys(string svg)
    {
        svg = svg.Replace("#010202", "#A9BDCC", StringComparison.OrdinalIgnoreCase)
                 .Replace("#231F20", "#A9BDCC", StringComparison.OrdinalIgnoreCase);
        int at = svg.IndexOf("<svg", StringComparison.Ordinal);
        return at < 0 ? svg : svg[..at] + "<svg fill=\"#FFFFFF\"" + svg[(at + 4)..];
    }

    /// <summary>The symbols come with very different margins (some edge to edge, some with lots of space), so
    /// they looked very different in size; the ship power ones (shields, thrusters, weapons) about twice as big
    /// (Tobias, Dec 19). deck-icons/boxes.json holds, per symbol, a square viewBox round its drawn shape (measured
    /// once in a browser, 4 % margin, the solid power shapes at 90 %), so all symbols draw at the same size.</summary>
    private static Dictionary<string, double[]> LoadBoxes(string folder)
    {
        try
        {
            string file = Path.Combine(folder, "boxes.json");
            return File.Exists(file)
                ? JsonSerializer.Deserialize<Dictionary<string, double[]>>(File.ReadAllText(file)) ?? []
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    private static string Normalize(string svg, double[]? box)
    {
        if (box is not { Length: 4 } || box[2] <= 0 || box[3] <= 0) return svg;
        int at = svg.IndexOf("<svg", StringComparison.Ordinal);
        int close = at < 0 ? -1 : svg.IndexOf('>', at);
        if (close < 0) return svg;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string root = svg[at..close];
        // The root's own viewBox, fixed width/height and overflow="visible" (some phone browsers then draw the
        // symbol far outside its key) give way to the measured square.
        root = System.Text.RegularExpressions.Regex.Replace(root, "\\s(viewBox|width|height|overflow)=\"[^\"]*\"", "");
        root += string.Create(inv, $" viewBox=\"{box[0]:0.###} {box[1]:0.###} {box[2]:0.###} {box[3]:0.###}\"");
        return svg[..at] + root + svg[close..];
    }

    /// <summary>Short hash of all served symbols: part of the symbol URLs, so a phone that cached the old
    /// symbols (max-age one day) loads the new ones after an update.</summary>
    public static string Tag { get; } = MakeTag();

    private static string MakeTag()
    {
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach (var pair in icons.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(pair.Key));
            hash.AppendData(pair.Value);
        }
        return Convert.ToHexString(hash.GetHashAndReset())[..10].ToLowerInvariant();
    }

    public static int Count => icons.Count;
    public static bool Has(string action) => icons.ContainsKey(action);
    public static byte[]? Get(string action) => icons.GetValueOrDefault(action);
}

/// <summary>The button layout from buttons.json: 1 to 3 rows of 1 to 6 buttons (default 2 x 6).</summary>
internal sealed partial class Deck
{
    public const int MaxRows = 3, MaxColumns = 6;

    public List<List<DeckButton>> Rows { get; set; } = [];

    [JsonIgnore] public int Columns => Rows.Count == 0 ? 0 : Rows.Max(r => r.Count);

    /// <summary>Symbols the page can draw (wwwroot/deck.js).</summary>
    public static readonly string[] Icons =
    [
        "power", "ready", "engines", "shields", "weapons", "gear", "nav", "scm", "guns", "mining", "salvage",
        "quantum", "scan", "refuel", "flight", "lights", "doors", "lock", "nightvision", "ping", "decouple",
        "gsafe", "esp", "vtol", "transform", "eject", "exit", "atc", "dock", "hail", "hud", "helmet", "dot"
    ];

    /// <summary>States from the telemetry that can light a button.</summary>
    public static readonly string[] LitKeys =
    [
        "power", "engines", "weapons", "shields", "gear", "lights", "nav", "scm", "doors", "locked", "decoupled",
        "gsafe", "esp", "proximity", "nightvision", "vtol", "transform", "qt", "mode",
        // SC 5.0 PTU (Dec 2026)
        "limiter", "gcomp", "cruise", "gimbals", "staggered", "quantum"
    ];

    /// <summary>SC 5.0 PTU (Dec 2026) sends the operator mode: which mode button belongs to which mode.</summary>
    public static ActorOperatorMode? ModeOf(string action) => action switch
    {
        "v_set_flight_mode" => ActorOperatorMode.Flight,
        "v_set_guns_mode" => ActorOperatorMode.Combat,
        "v_set_mining_mode" => ActorOperatorMode.Mining,
        "v_set_salvage_mode" => ActorOperatorMode.Salvage,
        "v_set_scan_mode" => ActorOperatorMode.Scanning,
        "v_set_quantum_mode" => ActorOperatorMode.QuantumNavigation,
        "v_set_refuel_mode" => ActorOperatorMode.Refuel,
        _ => null,
    };

    /// <summary>Default: top row power, middle row modes (NAV/SCM/Waffen/Bergbau/Bergung/Landung), bottom row
    /// light, night vision, cruise, limiter, gimbals, helmet (6 x 3 since Dec 28).
    /// Labels in the language at the time buttons.json is first written; the file then keeps them.</summary>
    public static Deck Default() => new()
    {
        Rows =
        [
            [
                new() { Label = Localizer.T("webin.button.power"), Icon = "power", Action = "v_power_toggle", Lit = "power" },
                new() { Label = Localizer.T("webin.button.ready"), Icon = "ready", Action = "v_flightready", Lit = "engines" },
                new() { Label = Localizer.T("webin.button.engines"), Icon = "engines", Action = "v_power_toggle_thrusters", Lit = "engines" },
                new() { Label = Localizer.T("webin.button.shields"), Icon = "shields", Action = "v_power_toggle_shields", Lit = "shields" },
                new() { Label = Localizer.T("webin.button.doors"), Icon = "doors", Action = "v_toggle_all_doors", Lit = "doors" },
                new() { Label = Localizer.T("webin.button.gear"), Icon = "gear", Action = "v_toggle_landing_system", Lit = "gear" },
            ],
            [
                new() { Label = "NAV", Icon = "nav", Action = "v_master_mode_set_nav", Lit = "nav" },
                new() { Label = "SCM", Icon = "scm", Action = "v_master_mode_set_scm", Lit = "scm" },
                new() { Label = Localizer.T("webin.button.guns"), Icon = "guns", Action = "v_set_guns_mode", Lit = "mode" },
                new() { Label = Localizer.T("webin.button.mining"), Icon = "mining", Action = "v_set_mining_mode", Lit = "mode" },
                new() { Label = Localizer.T("webin.button.salvage"), Icon = "salvage", Action = "v_set_salvage_mode", Lit = "mode" },
                new() { Label = Localizer.T("webin.button.atc"), Icon = "atc", Action = "v_atc_request" },
            ],
            [
                // Third row (Tobias, Dec 28): light, night vision, cruise (sticky throttle), limiter, gimbals, helmet.
                new() { Label = Localizer.T("webin.button.light"), Icon = "lights", Action = "toggle_flashlight" },
                new() { Label = Localizer.T("webin.button.nightvision"), Icon = "nightvision", Action = "v_light_amplification_toggle", Lit = "nightvision" },
                new() { Label = Localizer.T("webin.button.cruise"), Icon = "flight", Action = "v_ifcs_throttle_swap_mode", Lit = "cruise" },
                new() { Label = Localizer.T("webin.button.limiter"), Icon = "decouple", Action = "v_ifcs_speed_limiter_toggle", Lit = "limiter" },
                new() { Label = Localizer.T("webin.button.gimbals"), Icon = "scm", Action = "v_weapon_gimbals_state_toggle", Lit = "gimbals" },
                new() { Label = Localizer.T("webin.button.helmet"), Icon = "helmet", Action = "toggleEquipHelmet" },
            ],
        ]
    };

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]{1,63}$")]
    private static partial Regex ActionName();

    private static readonly string[] Dangerous = ["v_self_destruct", "v_eject", "v_emergency_exit"];

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    /// <summary>Loads buttons.json; writes the default there when it does not exist yet.</summary>
    public static Deck Load(string file, out string? error)
    {
        error = null;
        try
        {
            if (!File.Exists(file))
            {
                Deck d = Default();
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, JsonSerializer.Serialize(d, Json));
                d.Validate(out _);
                return d;
            }
            Deck? loaded = JsonSerializer.Deserialize<Deck>(File.ReadAllText(file), Json);
            if (loaded is null) { error = Localizer.T("webin.deck.empty"); return Fallback(); }
            if (!loaded.Validate(out error)) return Fallback();
            return loaded;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            error = e.Message;
            return Fallback();
        }
    }

    private static Deck Fallback()
    {
        Deck d = Default();
        d.Validate(out _);
        return d;
    }

    /// <summary>Checks and cleans the layout; false (with a reason) when it cannot be used.</summary>
    public bool Validate(out string? error)
    {
        error = null;
        Rows = Rows.Where(r => r is { Count: > 0 }).ToList();
        if (Rows.Count is 0 or > MaxRows) { error = Localizer.F("webin.deck.rows", MaxRows); return false; }
        if (Rows.Any(r => r.Count > MaxColumns)) { error = Localizer.F("webin.deck.columns", MaxColumns); return false; }
        foreach (DeckButton b in Rows.SelectMany(r => r))
        {
            if (b is null) { error = Localizer.T("webin.deck.empty_button"); return false; }
            if (!ActionName().IsMatch(b.Action ?? "")) { error = Localizer.F("webin.deck.bad_action", b.Action); return false; }
            b.Label = (b.Label ?? "").Trim();
            if (b.Label.Length > 14) b.Label = b.Label[..14];
            if (!Icons.Contains(b.Icon)) b.Icon = "dot";
            if (b.Lit is not null && !LitKeys.Contains(b.Lit)) b.Lit = null;
            if (b.HoldMs is { } h) b.HoldMs = Math.Clamp(h, 50, 5000);
            if (Dangerous.Contains(b.Action)) b.Confirm = true;
            b.Group = b.Group is "power" or "mode" or "flight" or "misc" ? b.Group : GroupOf(b.Action!);
        }
        return true;
    }

    private static string GroupOf(string action) =>
        action.StartsWith("v_power", StringComparison.Ordinal) || action == "v_flightready" ? "power"
        : action.StartsWith("v_set_", StringComparison.Ordinal) || action.StartsWith("v_master_mode", StringComparison.Ordinal) ? "mode"
        : action.StartsWith("v_ifcs", StringComparison.Ordinal) || action.Contains("landing") || action.Contains("vtol")
          || action.Contains("transform") || action.Contains("qdrive") ? "flight"
        : "misc";

    /// <summary>Button id on the page: "r{row}c{column}".</summary>
    public static string Id(int row, int column) => $"r{row}c{column}";

    public DeckButton? Find(string? id)
    {
        if (id is not { Length: >= 4 } || id[0] != 'r') return null;
        int c = id.IndexOf('c');
        if (c < 2 || !int.TryParse(id[1..c], out int row) || !int.TryParse(id[(c + 1)..], out int col)) return null;
        return row >= 0 && row < Rows.Count && col >= 0 && col < Rows[row].Count ? Rows[row][col] : null;
    }

    /// <summary>All lamp states from one telemetry frame (null frame: all off).</summary>
    public static Dictionary<string, bool> LitStates(TelemetryStreamResponse? frame)
    {
        var lit = new Dictionary<string, bool>(StringComparer.Ordinal);
        VehicleState? v = frame?.Vehicle?.State;
        if (v is null) return lit;
        VehiclePowerState? p = v.Power;
        if (p is not null)
        {
            lit["power"] = p.Powerplants;
            lit["engines"] = p.Engines;
            lit["weapons"] = p.Weapons;
            lit["shields"] = p.ShieldGenerators || p.ShieldEmitters;
        }
        lit["lights"] = v.LightsEnabled;
        if (v.MasterMode is { } m)
        {
            lit["nav"] = m.Mode == VehicleMasterMode.Navigation;
            lit["scm"] = m.Mode == VehicleMasterMode.Scm;
        }
        if (v.Doors is { } d)
        {
            lit["doors"] = d.OpenState == VehicleDoorState.Types.DoorOpenState.Opened;
            lit["locked"] = d.LockState == VehicleDoorState.Types.DoorLockState.Locked;
        }
        if (v.Flight is { } f)
        {
            static bool Out(VehicleComponentDeploymentState s) =>
                s is VehicleComponentDeploymentState.Deployed or VehicleComponentDeploymentState.Deploying;
            if (f.State is { } st)
            {
                if (st.HasGear) lit["gear"] = Out(st.Gear);
                if (st.HasVtol) lit["vtol"] = Out(st.Vtol);
                if (st.HasTransformation) lit["transform"] = Out(st.Transformation);
            }
            if (f.Settings is { } s)
            {
                lit["decoupled"] = s.IfcsCoupled is { Enabled: false };
                lit["gsafe"] = s.IfcsGSafe is { Enabled: true };
                lit["esp"] = s.IfcsEsp is { Enabled: true };
                lit["proximity"] = s.IfcsProximityAssist is { Enabled: true };
                lit["nightvision"] = s.FlightLightAmplification;
                lit["limiter"] = s.IfcsSpeedLimiter is { Active: true };
                lit["gcomp"] = s.IfcsGravityCompensation is { Active: true };
                lit["cruise"] = s.IfcsCruiseMode is { Active: true };
            }
        }
        if (v.Annunciators is { } a)
            lit["qt"] = a.Qdrv is not (VehicleAnnunciator.Types.AnnunciatorState.Off or VehicleAnnunciator.Types.AnnunciatorState.Unspecified);
        if (v.QuantumTravel is { } q)
            lit["quantum"] = q.State is QuantumTravelState.Aligning or QuantumTravelState.Traveling;
        if (frame?.Weapons?.Settings is { } w)
        {
            lit["gimbals"] = w.GimbalsLocked;
            lit["staggered"] = w.StaggeredFire;
        }
        return lit;
    }
}
