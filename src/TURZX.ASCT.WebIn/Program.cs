using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using TURZX.StarCitizen.Bridge;
using TURZX.StarCitizen.Localization;
using TURZX.StarCitizen.Web;
using static TURZX.StarCitizen.Web.ConsoleSetup;

namespace TURZX.StarCitizen.WebIn;

// ASCT Web_IN (RC): Stream-Deck-like buttons on a tablet or phone that trigger Star Citizen actions (see README.md).
internal static partial class Program
{
    private static readonly Lock ConsoleGate = new();
    /// <summary>--passphrase (this run only); null: the passphrase shared by all TURZX programs (key P).</summary>
    private static volatile string? passphrase;
    private static string? gameLogPath;
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TURZX.SC.WebIn");
    /// <summary>Where older versions kept Web_IN's own passphrase (moved to the shared file once).</summary>
    private static string OldPassphraseFile => Path.Combine(Folder, "passphrase.txt");

    private static int Main(string[] args)
    {
        int port = 8651, maxClients = 2, slotCount = 4;
        string? networkArg = null;
        (string target, string? gameLog, string? otherPassphrase) = OtherSettings();
        ConsoleSetup.Gate = ConsoleGate;
        string settingsFile = Path.Combine(Folder, "settings.json");
        InitLanguage(Folder, settingsFile, LanguageArgument(args));
        SharedPassphrase.Migrate(ReadPassphrase(OldPassphraseFile), otherPassphrase);
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i].ToLowerInvariant();
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (a)
            {
                case "--port" when int.TryParse(Next(), out int p) && p is > 0 and < 65536: port = p; break;
                case "--clients" when int.TryParse(Next(), out int c): maxClients = c; break;
                case "--tokens" when int.TryParse(Next(), out int t): slotCount = t; break;
                case "--target": target = Next() ?? target; break;
                case "--gamelog": gameLog = Next(); break;
                case "--passphrase": passphrase = Next(); break;
                case "--network": networkArg = Next() ?? ""; break;
                case "--language": Next(); break; // read before the loop (LanguageArgument)
                case "--enable":
                    string? folderArg = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : null;
                    return TelemetrySwitch.EnableFromCommandLine(folderArg, LoadSetting(settingsFile, "GameFolder"),
                        gameLog, actions: true);
                case "-h" or "--help" or "/?":
                    Console.WriteLine(Localizer.T("webin.help"));
                    return 0;
                default:
                    Console.Error.WriteLine(Localizer.F("con.unknown_arg", args[i]));
                    return 2;
            }
        }
        gameLogPath = gameLog;
        slotCount = Math.Clamp(slotCount, 1, 9);
        maxClients = Math.Clamp(maxClients, 1, slotCount);

        using var mutex = new Mutex(true, $@"Local\TURZX.SC.WebIn.{port}", out bool first);
        if (!first)
        {
            Console.Error.WriteLine(Localizer.F("webin.already_running", port));
            return 1;
        }

        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (OperatingSystem.IsWindows()) Console.Title = $"TURZX ASCT Web_IN {typeof(Program).Assembly.GetName().Version?.ToString(3)} (RC)";
        var tokens = new TokenStore(Path.Combine(Folder, "tokens.json"), slotCount, maxClients);
        var lan = new LanFilter();
        string networkText = networkArg ?? LoadSetting(settingsFile, "Network") ?? "";
        if (!LanFilter.TryParse(networkText, out var networks, out string networkError))
        {
            Console.Error.WriteLine(Localizer.F("con.net.error", networkError));
            return 2;
        }
        lan.Manual = networks;
        if (networkArg is not null) SaveSetting(settingsFile, "Network", networkArg.Trim());

        string buttonsFile = Path.Combine(Folder, "buttons.json");
        Deck deck = Deck.Load(buttonsFile, out string? deckError);
        var live = new LiveState();
        using var actions = new GameActions(target, gameLog, () => passphrase);
        async Task<GameActions.Result> Press(string id, int slot, DeckButton b)
        {
            GameActions.Result result = await actions.TriggerAsync(b.Action, b.HoldMs, CancellationToken.None);
            Log($"Token {slot}: {b.Label} ({b.Action}) → {result.Text}");
            return result;
        }
        var server = new InputServer(tokens, lan, live, deck, Press, Log);
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };

        _ = TelemetryReader.RunAsync(target, gameLog, live, stop.Token, () => passphrase);
        Task serve = Task.Run(async () =>
        {
            try { await server.RunAsync(port, stop.Token); }
            catch (System.Net.Sockets.SocketException e)
            {
                Log(Localizer.F("con.port_failed", port, e.Message));
                stop.Cancel();
            }
        });

        PrintHeader(lan, port, tokens, buttonsFile);
        if (deckError is not null) Log(Localizer.F("webin.deck.not_used", deckError));
        tokens.Changed += () => PrintTokens(tokens);
        _ = Task.Run(() => WatchState(live, tokens, stop.Token));
        KeyLoop(tokens, lan, port, stop, settingsFile, buttonsFile, server, actions);
        stop.Cancel();
        try { serve.Wait(2000); } catch (AggregateException) { }
        return 0;
    }

    /// <summary>Game address and passphrase from ASCT Web or the ASCT Mini, when they have some.</summary>
    private static (string Target, string? GameLog, string? Passphrase) OtherSettings()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string? webKey = ReadPassphrase(Path.Combine(appData, "TURZX.SC.Web", "passphrase.txt"));
        string file = Path.Combine(appData, "TURZX.SC.Mini", "settings.json");
        try
        {
            if (File.Exists(file))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
                string target = doc.RootElement.TryGetProperty("Target", out JsonElement t) && t.GetString() is { Length: > 0 } s ? s : "http://127.0.0.1:2942";
                string? log = doc.RootElement.TryGetProperty("GameLog", out JsonElement l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
                string? key = doc.RootElement.TryGetProperty("Passphrase", out JsonElement k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;
                return (target, log, webKey ?? (string.IsNullOrWhiteSpace(key) ? null : key));
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return ("http://127.0.0.1:2942", null, webKey);
    }

    private static string? ReadPassphrase(string file)
    {
        try { return File.Exists(file) && File.ReadAllText(file).Trim() is { Length: > 0 } k ? k : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static void AskNetwork(LanFilter lan, string settingsFile)
    {
        lock (ConsoleGate)
        {
            Console.WriteLine();
            Console.WriteLine(Localizer.T("webin.net.prompt"));
            Console.Write(Localizer.T("con.net.label") + " ");
        }
        string? text = ReadNetworkLine();
        if (text is null) { Log(Localizer.T("con.net.cancelled")); return; }
        if (!LanFilter.TryParse(text, out var networks, out string error)) { Log(Localizer.F("con.net.rejected", error)); return; }
        lan.Manual = networks;
        SaveSetting(settingsFile, "Network", text.Trim());
        Log(networks.Count == 0 ? Localizer.T("con.net.auto")
            : Localizer.F("con.net.set", string.Join(", ", networks.Select(LanFilter.Format))));
    }

    private static string? ReadNetworkLine()
    {
        var text = new System.Text.StringBuilder(LanFilter.MaxInput);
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
            if (LanFilter.AllowedChar(key.KeyChar) && text.Length < LanFilter.MaxInput)
            {
                text.Append(key.KeyChar);
                Write(key.KeyChar.ToString());
            }
        }
    }

    private static void KeyLoop(TokenStore tokens, LanFilter lan, int port, CancellationTokenSource stop, string settingsFile,
        string buttonsFile, InputServer server, GameActions actions)
    {
        if (Console.IsInputRedirected)
        {
            stop.Token.WaitHandle.WaitOne();
            return;
        }
        while (!stop.IsCancellationRequested)
        {
            if (!Console.KeyAvailable) { Thread.Sleep(100); continue; }
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            char c = char.ToUpperInvariant(key.KeyChar);
            if (c == 'N')
            {
                if (tokens.Create() is { } made)
                    Log(Localizer.F("webin.token.new", made.Number, Pretty(made.Token)));
                else
                    Log(Localizer.F("con.token.full", tokens.SlotCount));
            }
            else if (c is >= '1' and <= '9' && c - '0' <= tokens.SlotCount)
            {
                int number = c - '0';
                TokenStore.SlotView view = tokens.List()[number - 1];
                if (view.Token is null) { Log(Localizer.F("con.token.empty", number)); continue; }
                Write(Localizer.F("webin.token.delete_ask", number, Pretty(view.Token)) + " ");
                char answer = char.ToUpperInvariant(Console.ReadKey(intercept: true).KeyChar);
                Write(Localizer.T(answer is 'J' or 'Y' ? "con.yes" : "con.no") + "\n");
                if (answer is 'J' or 'Y' && tokens.Delete(number)) Log(Localizer.F("con.token.deleted", number));
            }
            else if (c == 'S') { AskNetwork(lan, settingsFile); PrintHeader(lan, port, tokens, buttonsFile); }
            else if (c == 'L') PrintHeader(lan, port, tokens, buttonsFile);
            else if (c == 'P') EditPassphrase(gameLogPath);
            else if (c == 'T') TelemetryMenu(settingsFile, gameLogPath, actions: true);
            else if (c == 'G') { ChooseLanguage(settingsFile); PrintHeader(lan, port, tokens, buttonsFile); }
            else if (c == 'R')
            {
                Deck d = Deck.Load(buttonsFile, out string? error);
                if (error is not null) Log(Localizer.F("webin.deck.rejected", error));
                else { server.SetDeck(d); Log(Localizer.F("webin.deck.loaded", d.Rows.Count, d.Columns)); }
            }
            else if (c == 'A') ListActions(actions, buttonsFile);
            else if (c is 'Q' || key.Key == ConsoleKey.Escape)
            {
                Log(Localizer.T("con.quit"));
                stop.Cancel();
            }
        }
    }

    /// <summary>Key A: the actions the game allows, and which buttons use a name the game does not know.</summary>
    private static void ListActions(GameActions actions, string buttonsFile)
    {
        var (list, result) = actions.ListAsync(CancellationToken.None).GetAwaiter().GetResult();
        if (list is null) { Log(Localizer.F("webin.actions.failed", result.Text)); return; }
        lock (ConsoleGate)
        {
            Console.WriteLine(Localizer.F("webin.actions.count", list.Count));
            foreach (var group in list.GroupBy(a => a.Category).OrderBy(g => g.Key))
                Console.WriteLine($"  {group.Key}: " + string.Join(", ", group.Select(a => a.ActionName + (a.Holdable ? " " + Localizer.T("webin.actions.hold") : ""))));
            Deck deck = Deck.Load(buttonsFile, out _);
            var known = list.Select(a => a.ActionName).ToHashSet(StringComparer.Ordinal);
            var missing = deck.Rows.SelectMany(r => r).Where(b => !known.Contains(b.Action)).ToList();
            Console.WriteLine(missing.Count == 0 ? Localizer.T("webin.actions.all_ok")
                : Localizer.T("webin.actions.missing") + " " + string.Join(", ", missing.Select(b => $"{b.Label} = {b.Action}")));
        }
    }

    private static async Task WatchState(LiveState live, TokenStore tokens, CancellationToken ct)
    {
        string last = "";
        int active = 0;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            var (frame, s, _) = live.Snapshot();
            string state = s switch
            {
                "ship" => frame?.Vehicle?.State?.Name is { Length: > 0 } n ? Localizer.F("con.state.ship_named", InputServer.ShipName(n)) : Localizer.T("con.state.ship"),
                "foot" => Localizer.T("con.state.foot"),
                "menu" => Localizer.T("con.state.menu"),
                "auth" => Localizer.T("con.state.auth"),
                "stale" => Localizer.T("con.state.stale"),
                "nopass" => Localizer.T("con.state.nopass"),
                _ => Localizer.T("con.state.offline")
            };
            if (state != last) { Log(Localizer.F("con.state.line", state)); last = state; }
            if (tokens.AnyWentIdle(ref active)) PrintTokens(tokens);
        }
    }

    private static void PrintHeader(LanFilter lan, int port, TokenStore tokens, string buttonsFile)
    {
        lock (ConsoleGate)
        {
            Console.WriteLine();
            Console.WriteLine(Localizer.T("webin.header.title"));
            Console.WriteLine(Localizer.T("con.header.notice"));
            Console.WriteLine(Localizer.T("webin.header.open"));
            IPAddress[] own = lan.OwnIPv4().ToArray();
            foreach (IPAddress ip in own) Console.WriteLine($"   http://{ip}:{port}/");
            if (own.Length == 0) Console.WriteLine("   " + Localizer.T("con.header.no_address"));
            Console.WriteLine(Localizer.F("con.header.local", port));
            var allowed = lan.Networks;
            Console.WriteLine(Localizer.F(lan.Manual.Count > 0 ? "con.header.networks_set" : "con.header.networks_auto",
                allowed.Count == 0 ? Localizer.T("con.header.none") : string.Join(", ", allowed.Select(LanFilter.Format))));
            Console.WriteLine(Localizer.F("webin.header.layout", buttonsFile));
            Console.WriteLine(Localizer.F("webin.header.keys", tokens.SlotCount));
        }
        PrintTokens(tokens);
    }

    private static void PrintTokens(TokenStore tokens)
    {
        lock (ConsoleGate)
        {
            IReadOnlyList<TokenStore.SlotView> list = tokens.List();
            Console.WriteLine(Localizer.F("webin.tokens.title", list.Count(v => v.Active), tokens.MaxClients));
            foreach (TokenStore.SlotView v in list)
            {
                string text = v.Token is null ? Localizer.T("con.tokens.free")
                    : $"{Pretty(v.Token)}   " + (v.Active ? Localizer.F("con.tokens.connected", v.LastIp)
                        : v.Used ? Localizer.F("con.tokens.idle", v.LastIp) : Localizer.T("con.tokens.unused"));
                Console.WriteLine($"  [{v.Number}] {text}");
            }
        }
    }

    /// <summary>--language before everything else, so even --help is in that language.</summary>
    private static string? LanguageArgument(string[] args)
    {
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i].Equals("--language", StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }

    private static string Pretty(string token) => $"{token[..4]} {token[4..]}";

    private static void Log(string text)
    {
        lock (ConsoleGate) Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {text}");
    }

    private static void Write(string text)
    {
        lock (ConsoleGate) Console.Write(text);
    }
}
