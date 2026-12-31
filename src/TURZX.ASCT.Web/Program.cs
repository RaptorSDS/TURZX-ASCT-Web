using System.Net;
using System.Text.Json;
using TURZX.StarCitizen.Bridge;
using TURZX.StarCitizen.Localization;
using static TURZX.StarCitizen.Web.ConsoleSetup;

namespace TURZX.StarCitizen.Web;

// Star Citizen screen of the ASCT Mini as a web page for tablets in the same network (see README.md).
internal static class Program
{
    private static readonly Lock ConsoleGate = new();
    /// <summary>SC 5.0 telemetry passphrase from --passphrase (this run only); null: the one shared by all TURZX
    /// programs (key P, SharedPassphrase), else the user variable SC_TELEMETRY_PASSPHRASE, else none (SC 4.10).</summary>
    private static volatile string? passphrase;
    /// <summary>Where older versions kept ASCT Web's own passphrase (moved to the shared file once).</summary>
    private static string OldPassphraseFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TURZX.SC.Web", "passphrase.txt");

    private static int Main(string[] args)
    {
        int port = 8650, maxClients = 3, slotCount = 4;
        bool stars = true;
        string? networkArg = null;
        (string target, string? gameLog, string? miniPassphrase) = MiniTarget();
        ConsoleSetup.Gate = ConsoleGate;
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TURZX.SC.Web");
        string settingsFile = Path.Combine(folder, "settings.json");
        InitLanguage(folder, settingsFile, LanguageArgument(args));
        SharedPassphrase.Migrate(ReadOld(OldPassphraseFile), miniPassphrase);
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
                case "--no-stars": stars = false; break;
                case "--language": Next(); break; // read before the loop (LanguageArgument)
                case "--enable":
                    string? folderArg = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : null;
                    return TelemetrySwitch.EnableFromCommandLine(folderArg, LoadSetting(settingsFile, "GameFolder"), gameLog);
                case "--render-samples": return Samples.Render(Next() ?? "samples");
                case "-h" or "--help" or "/?":
                    Console.WriteLine(Localizer.T("web.help"));
                    return 0;
                default:
                    Console.Error.WriteLine(Localizer.F("con.unknown_arg", args[i]));
                    return 2;
            }
        }
        slotCount = Math.Clamp(slotCount, 1, 9);
        maxClients = Math.Clamp(maxClients, 1, slotCount);

        using var mutex = new Mutex(true, $@"Local\TURZX.SC.Web.{port}", out bool first);
        if (!first)
        {
            Console.Error.WriteLine(Localizer.F("web.already_running", port));
            return 1;
        }

        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.Title = $"TURZX ASCT Web {typeof(Program).Assembly.GetName().Version?.ToString(3)}";
        var tokens = new TokenStore(Path.Combine(folder, "tokens.json"), slotCount, maxClients);
        var lan = new LanFilter();
        string networkText = networkArg ?? LoadSetting(settingsFile, "Network") ?? "";
        if (!LanFilter.TryParse(networkText, out var networks, out string networkError))
        {
            Console.Error.WriteLine(Localizer.F("con.net.error", networkError));
            return 2;
        }
        lan.Manual = networks;
        if (networkArg is not null) SaveSetting(settingsFile, "Network", networkArg.Trim());
        var live = new LiveState();
        var renderer = new FrameRenderer(live, stars);
        var server = new WebServer(tokens, lan, renderer, Log);
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };

        _ = TelemetryReader.RunAsync(target, gameLog, live, stop.Token, () => passphrase);
        _ = Task.Run(() => renderer.RunAsync(Path.Combine(AppContext.BaseDirectory, "ships"), stop.Token));
        Task serve = Task.Run(async () =>
        {
            try { await server.RunAsync(port, stop.Token); }
            catch (System.Net.Sockets.SocketException e)
            {
                Log(Localizer.F("con.port_failed", port, e.Message));
                stop.Cancel();
            }
        });

        PrintHeader(lan, port, tokens);
        tokens.Changed += () => PrintTokens(tokens);
        _ = Task.Run(() => WatchState(renderer, tokens, stop.Token));
        KeyLoop(tokens, lan, port, stop, settingsFile, gameLog);
        stop.Cancel();
        try { serve.Wait(2000); } catch (AggregateException) { }
        return 0;
    }

    /// <summary>Game address (and SC 5.0 passphrase) from the ASCT Mini settings, when it has some.</summary>
    private static (string Target, string? GameLog, string? Passphrase) MiniTarget()
    {
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TURZX.SC.Mini", "settings.json");
        try
        {
            if (File.Exists(file))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
                string target = doc.RootElement.TryGetProperty("Target", out JsonElement t) && t.GetString() is { Length: > 0 } s ? s : "http://127.0.0.1:2942";
                string? log = doc.RootElement.TryGetProperty("GameLog", out JsonElement l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
                string? key = doc.RootElement.TryGetProperty("Passphrase", out JsonElement k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;
                return (target, log, string.IsNullOrWhiteSpace(key) ? null : key);
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return ("http://127.0.0.1:2942", null, null);
    }

    /// <summary>Key S: type the allowed networks (empty = automatic). Only private networks are taken.</summary>
    private static void AskNetwork(LanFilter lan, string settingsFile)
    {
        lock (ConsoleGate)
        {
            Console.WriteLine();
            Console.WriteLine(Localizer.T("web.net.prompt"));
            Console.Write(Localizer.T("con.net.label") + " ");
        }
        string? text = ReadNetworkLine();
        if (text is null)
        {
            Log(Localizer.T("con.net.cancelled"));
            return;
        }
        if (!LanFilter.TryParse(text, out var networks, out string error))
        {
            Log(Localizer.F("con.net.rejected", error));
            return;
        }
        lan.Manual = networks;
        SaveSetting(settingsFile, "Network", text.Trim());
        if (networks.Count == 0)
            Log(Localizer.T("con.net.auto"));
        else
        {
            Log(Localizer.F("con.net.set", string.Join(", ", networks.Select(LanFilter.Format))));
            if (!lan.OwnIPv4().Any())
                Log(Localizer.T("web.net.no_own_address"));
        }
    }

    /// <summary>
    /// Reads the network line key by key: only digits, '.', '/', ',' and space are taken, at most
    /// <see cref="LanFilter.MaxInput"/> characters; Backspace deletes, Enter takes it, Esc cancels (null).
    /// </summary>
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

    private static void KeyLoop(TokenStore tokens, LanFilter lan, int port, CancellationTokenSource stop, string settingsFile, string? gameLog)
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
                    Log(Localizer.F("web.token.new", made.Number, Pretty(made.Token)));
                else
                    Log(Localizer.F("con.token.full", tokens.SlotCount));
            }
            else if (c is >= '1' and <= '9' && c - '0' <= tokens.SlotCount)
            {
                int number = c - '0';
                TokenStore.SlotView view = tokens.List()[number - 1];
                if (view.Token is null) { Log(Localizer.F("con.token.empty", number)); continue; }
                Write(Localizer.F("web.token.delete_ask", number, Pretty(view.Token)) + " ");
                char answer = char.ToUpperInvariant(Console.ReadKey(intercept: true).KeyChar);
                Write(Localizer.T(answer is 'J' or 'Y' ? "con.yes" : "con.no") + "\n");
                if (answer is 'J' or 'Y' && tokens.Delete(number))
                    Log(Localizer.F("con.token.deleted", number));
            }
            else if (c == 'S')
            {
                AskNetwork(lan, settingsFile);
                PrintHeader(lan, port, tokens);
            }
            else if (c == 'T')
                TelemetryMenu(settingsFile, gameLog, actions: false, debugInfo: true);
            else if (c == 'L')
                PrintHeader(lan, port, tokens);
            else if (c == 'P')
                EditPassphrase(gameLog);
            else if (c == 'G')
            {
                ChooseLanguage(settingsFile);
                PrintHeader(lan, port, tokens);
            }
            else if (c is 'Q' || key.Key == ConsoleKey.Escape)
            {
                Log(Localizer.T("con.quit"));
                stop.Cancel();
            }
        }
    }

    private static async Task WatchState(FrameRenderer renderer, TokenStore tokens, CancellationToken ct)
    {
        string last = "";
        int active = 0;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            string state = renderer.State switch
            {
                "ship" => renderer.Ship is { Length: > 0 } s ? Localizer.F("con.state.ship_named", Dashboard.ShipName(s)) : Localizer.T("con.state.ship"),
                "foot" => Localizer.T("con.state.foot"),
                "menu" => Localizer.T("con.state.menu"),
                "auth" => Localizer.T("con.state.auth"),
                "stale" => Localizer.T("con.state.stale"),
                "nopass" => Localizer.T("con.state.nopass"),
                _ => Localizer.T(TelemetrySwitch.VariableOn() ? "con.state.offline" : "con.state.offline_switch")
            };
            if (state != last) { Log(Localizer.F("con.state.line", state)); last = state; }
            if (tokens.AnyWentIdle(ref active)) PrintTokens(tokens);
        }
    }

    private static void PrintHeader(LanFilter lan, int port, TokenStore tokens)
    {
        lock (ConsoleGate)
        {
            Console.WriteLine();
            Console.WriteLine(Localizer.T("web.header.title"));
            Console.WriteLine(Localizer.T("con.header.notice"));
            Console.WriteLine(Localizer.T("web.header.open"));
            IPAddress[] own = lan.OwnIPv4().ToArray();
            foreach (IPAddress ip in own)
                Console.WriteLine($"   http://{ip}:{port}/");
            if (own.Length == 0)
                Console.WriteLine("   " + Localizer.T("con.header.no_address"));
            Console.WriteLine(Localizer.F("con.header.local", port));
            var allowed = lan.Networks;
            Console.WriteLine(Localizer.F(lan.Manual.Count > 0 ? "con.header.networks_set" : "con.header.networks_auto",
                allowed.Count == 0 ? Localizer.T("con.header.none") : string.Join(", ", allowed.Select(LanFilter.Format))));
            Console.WriteLine(Localizer.F("web.header.telemetry", TelemetrySwitch.Variable,
                Localizer.T(TelemetrySwitch.VariableOn() ? "con.on" : "con.off")));
            Console.WriteLine(Localizer.F("web.header.keys", tokens.SlotCount));
        }
        PrintTokens(tokens);
    }

    private static void PrintTokens(TokenStore tokens)
    {
        lock (ConsoleGate)
        {
            IReadOnlyList<TokenStore.SlotView> list = tokens.List();
            Console.WriteLine(Localizer.F("web.tokens.title", list.Count(v => v.Active), tokens.MaxClients));
            foreach (TokenStore.SlotView v in list)
            {
                string text = v.Token is null ? Localizer.T("con.tokens.free")
                    : $"{Pretty(v.Token)}   " + (v.Active ? Localizer.F("con.tokens.connected", v.LastIp)
                        : v.Used ? Localizer.F("con.tokens.idle", v.LastIp) : Localizer.T("con.tokens.unused"));
                Console.WriteLine($"  [{v.Number}] {text}");
            }
        }
    }

    /// <summary>--language before everything else, so even --help is in that language (not saved by itself).</summary>
    internal static string? LanguageArgument(string[] args)
    {
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i].Equals("--language", StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }

    private static string? ReadOld(string file)
    {
        try { return File.Exists(file) ? File.ReadAllText(file) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string Pretty(string token) => $"{token[..4]} {token[4..]}";

    private static void Log(string text)
    {
        lock (ConsoleGate)
            Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {text}");
    }

    private static void Write(string text)
    {
        lock (ConsoleGate)
            Console.Write(text);
    }
}
