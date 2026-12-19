using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using TURZX.StarCitizen.Bridge;
using TURZX.StarCitizen.Web;
using static TURZX.StarCitizen.Web.ConsoleSetup;

namespace TURZX.StarCitizen.WebIn;

// ASCT Web_IN (beta): Stream-Deck-like buttons on a tablet or phone that trigger Star Citizen actions (see README.md).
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
                case "--enable":
                    string? folderArg = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : null;
                    return TelemetrySwitch.EnableFromCommandLine(folderArg, LoadSetting(Path.Combine(Folder, "settings.json"), "GameFolder"),
                        gameLog, actions: true);
                case "-h" or "--help" or "/?":
                    Console.WriteLine("""
                        TURZX ASCT Web_IN (Beta): Tasten wie ein Stream Deck auf Tablet/Handy, die Aktionen in
                        Star Citizen auslösen (Energie, NAV/SCM, Waffen/Bergbau/Bergung …). Braucht SC 5.0 oder neuer.

                          TURZX.ASCT.WebIn.exe [--port 8651] [--clients 2] [--tokens 4] [--target http://127.0.0.1:2942]
                                             [--gamelog <Game.log>] [--passphrase <SC 5.0>] [--network 192.168.1.0/24]
                          TURZX.ASCT.WebIn.exe --enable [<StarCitizen\LIVE>]   Telemetrie + Aktionen im Spiel freischalten
                                             (ohne Ordner: alle gefundenen Spielordner)

                        Tasten im Fenster: N = neuer Token, 1-9 = Token löschen, S = Netz einstellen, L = Liste,
                                           T = Telemetrie + Aktionen einschalten, P = Passphrase (SC 5.0, gilt für
                                           alle TURZX-Programme), A = Aktionen vom Spiel abfragen,
                                           R = buttons.json neu laden, Q = Beenden
                        Tastenbelegung: %APPDATA%\TURZX.SC.WebIn\buttons.json
                        """);
                    return 0;
                default:
                    Console.Error.WriteLine($"Unbekannt: {args[i]} (--help zeigt alles)");
                    return 2;
            }
        }
        gameLogPath = gameLog;
        slotCount = Math.Clamp(slotCount, 1, 9);
        maxClients = Math.Clamp(maxClients, 1, slotCount);

        using var mutex = new Mutex(true, $@"Local\TURZX.SC.WebIn.{port}", out bool first);
        if (!first)
        {
            Console.Error.WriteLine($"TURZX ASCT Web_IN läuft schon auf Port {port}.");
            return 1;
        }

        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (OperatingSystem.IsWindows()) Console.Title = "TURZX ASCT Web_IN (Beta)";
        var tokens = new TokenStore(Path.Combine(Folder, "tokens.json"), slotCount, maxClients);
        var lan = new LanFilter();
        string settingsFile = Path.Combine(Folder, "settings.json");
        string networkText = networkArg ?? LoadNetwork(settingsFile);
        if (!LanFilter.TryParse(networkText, out var networks, out string networkError))
        {
            Console.Error.WriteLine($"Netz: {networkError}");
            return 2;
        }
        lan.Manual = networks;
        if (networkArg is not null) SaveNetwork(settingsFile, networkArg);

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
                Log($"Port {port} lässt sich nicht öffnen ({e.Message}). Anderen Port mit --port wählen.");
                stop.Cancel();
            }
        });

        PrintHeader(lan, port, tokens, buttonsFile);
        if (deckError is not null) Log($"buttons.json nicht benutzt ({deckError}), Standard-Tasten aktiv.");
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

    private static string LoadNetwork(string file)
    {
        try
        {
            if (File.Exists(file))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
                if (doc.RootElement.TryGetProperty("Network", out JsonElement n) && n.GetString() is { } s) return s;
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return "";
    }

    private static void SaveNetwork(string file, string network)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(new { Network = network.Trim() }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void AskNetwork(LanFilter lan, string settingsFile)
    {
        lock (ConsoleGate)
        {
            Console.WriteLine();
            Console.WriteLine("Erlaubte Netze eingeben, Form xxx.xxx.xxx.xxx/nn, z. B. 192.168.1.0/24 (bis zu 4, mit Komma).");
            Console.WriteLine("Leer = Netze der Netzwerkkarten. Nur private Netze (10.x, 172.16-31.x, 192.168.x); 127.0.0.1 darf immer.");
            Console.WriteLine("Tipp: nur das eine Handy erlauben, z. B. 192.168.1.50. Esc = abbrechen.");
            Console.Write("Netz: ");
        }
        string? text = ReadNetworkLine();
        if (text is null) { Log("Abgebrochen, Netz bleibt wie es war."); return; }
        if (!LanFilter.TryParse(text, out var networks, out string error)) { Log($"Nicht übernommen: {error}"); return; }
        lan.Manual = networks;
        SaveNetwork(settingsFile, text);
        Log(networks.Count == 0 ? "Netz: automatisch (Netze der Netzwerkkarten)."
            : "Netz eingestellt: " + string.Join(", ", networks.Select(LanFilter.Format)));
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
                    Log($"Neuer Token {made.Number}: {Pretty(made.Token)}  (auf dem Handy/Tablet eingeben)");
                else
                    Log($"Alle {tokens.SlotCount} Plätze belegt. Erst einen Token löschen (Taste 1-{tokens.SlotCount}).");
            }
            else if (c is >= '1' and <= '9' && c - '0' <= tokens.SlotCount)
            {
                int number = c - '0';
                TokenStore.SlotView view = tokens.List()[number - 1];
                if (view.Token is null) { Log($"Platz {number} ist leer."); continue; }
                Write($"Token {number} ({Pretty(view.Token)}) löschen? Das Gerät wird sofort abgemeldet. [J/N] ");
                char answer = char.ToUpperInvariant(Console.ReadKey(intercept: true).KeyChar);
                Write(answer is 'J' or 'Y' ? "ja\n" : "nein\n");
                if (answer is 'J' or 'Y' && tokens.Delete(number)) Log($"Token {number} gelöscht.");
            }
            else if (c == 'S') { AskNetwork(lan, settingsFile); PrintHeader(lan, port, tokens, buttonsFile); }
            else if (c == 'L') PrintHeader(lan, port, tokens, buttonsFile);
            else if (c == 'P') EditPassphrase(gameLogPath);
            else if (c == 'T') TelemetryMenu(settingsFile, gameLogPath, actions: true);
            else if (c == 'R')
            {
                Deck d = Deck.Load(buttonsFile, out string? error);
                if (error is not null) Log($"buttons.json nicht übernommen: {error}");
                else { server.SetDeck(d); Log($"buttons.json geladen: {d.Rows.Count} Reihen × {d.Columns} Tasten."); }
            }
            else if (c == 'A') ListActions(actions, buttonsFile);
            else if (c is 'Q' || key.Key == ConsoleKey.Escape)
            {
                Log("Beendet.");
                stop.Cancel();
            }
        }
    }

    /// <summary>Key A: the actions the game allows, and which buttons use a name the game does not know.</summary>
    private static void ListActions(GameActions actions, string buttonsFile)
    {
        var (list, result) = actions.ListAsync(CancellationToken.None).GetAwaiter().GetResult();
        if (list is null) { Log($"Aktionsliste: {result.Text}"); return; }
        lock (ConsoleGate)
        {
            Console.WriteLine($"Das Spiel erlaubt {list.Count} Aktionen:");
            foreach (var group in list.GroupBy(a => a.Category).OrderBy(g => g.Key))
                Console.WriteLine($"  {group.Key}: " + string.Join(", ", group.Select(a => a.ActionName + (a.Holdable ? " (halten)" : ""))));
            Deck deck = Deck.Load(buttonsFile, out _);
            var known = list.Select(a => a.ActionName).ToHashSet(StringComparer.Ordinal);
            var missing = deck.Rows.SelectMany(r => r).Where(b => !known.Contains(b.Action)).ToList();
            Console.WriteLine(missing.Count == 0 ? "Alle Tasten benutzen erlaubte Aktionen."
                : "Nicht erlaubt (Taste wirkt nicht): " + string.Join(", ", missing.Select(b => $"{b.Label} = {b.Action}")));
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
                "ship" => frame?.Vehicle?.State?.Name is { Length: > 0 } n ? $"im Schiff ({InputServer.ShipName(n)})" : "im Schiff",
                "foot" => "zu Fuß",
                "menu" => "verbunden, Menü / warte auf Spawn",
                "auth" => "Passphrase abgelehnt – Spiel neu speichern lassen oder Taste P (Optionen › Comms, FOIP …)",
                "stale" => "verbunden, aber seit 5 s keine neuen Daten (Spiel hängt?)",
                "nopass" => "Spiel hat noch keine Passphrase – im Spiel Game Telemetry einschalten (Optionen › Comms, FOIP …)",
                _ => "offline (Spiel nicht gefunden)"
            };
            if (state != last) { Log($"Star Citizen: {state}"); last = state; }
            if (tokens.AnyWentIdle(ref active)) PrintTokens(tokens);
        }
    }

    private static void PrintHeader(LanFilter lan, int port, TokenStore tokens, string buttonsFile)
    {
        lock (ConsoleGate)
        {
            Console.WriteLine();
            Console.WriteLine("TURZX ASCT Web_IN (Beta) – Tasten fürs Handy/Tablet, die Aktionen in Star Citizen auslösen");
            Console.WriteLine("ASCT = Advanced Ship & Character Telemetry. Inoffiziell, nicht von RSI/CIG. Nur im eigenen lokalen Netz benutzen: keine Portfreigabe im Router, kein öffentliches WLAN.");
            Console.WriteLine("Auf dem Gerät (gleiches WLAN/Netz) im Browser öffnen:");
            IPAddress[] own = lan.OwnIPv4().ToArray();
            foreach (IPAddress ip in own) Console.WriteLine($"   http://{ip}:{port}/");
            if (own.Length == 0) Console.WriteLine("   (dieser PC hat keine Adresse in einem erlaubten privaten Netz – Taste S)");
            Console.WriteLine($"Am PC selbst: http://127.0.0.1:{port}/");
            var allowed = lan.Networks;
            Console.WriteLine((lan.Manual.Count > 0 ? "Erlaubte Netze (eingestellt): " : "Erlaubte Netze (automatisch): ") +
                (allowed.Count == 0 ? "keine" : string.Join(", ", allowed.Select(LanFilter.Format))));
            Console.WriteLine($"Tastenbelegung: {buttonsFile}");
            Console.WriteLine("Tasten: N = neuer Token   1-" + tokens.SlotCount + " = Token löschen   S = Netz   L = Liste   T = Telemetrie + Aktionen   P = Passphrase   A = Aktionen vom Spiel   R = buttons.json laden   Q = Beenden");
        }
        PrintTokens(tokens);
    }

    private static void PrintTokens(TokenStore tokens)
    {
        lock (ConsoleGate)
        {
            IReadOnlyList<TokenStore.SlotView> list = tokens.List();
            Console.WriteLine($"Tokens ({list.Count(v => v.Active)} von max. {tokens.MaxClients} Geräten verbunden):");
            foreach (TokenStore.SlotView v in list)
            {
                string text = v.Token is null ? "– frei –"
                    : $"{Pretty(v.Token)}   " + (v.Active ? $"verbunden ({v.LastIp})"
                        : v.Used ? $"angemeldet, gerade nicht verbunden (zuletzt {v.LastIp})" : "noch nicht benutzt");
                Console.WriteLine($"  [{v.Number}] {text}");
            }
        }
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
