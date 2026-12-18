using System.Net;
using System.Text.Json;
using TURZX.StarCitizen.Bridge;

namespace TURZX.StarCitizen.Web;

// Star Citizen screen of the ASCT Mini as a web page for tablets in the same network (see README.md).
internal static class Program
{
    private static readonly Lock ConsoleGate = new();

    private static int Main(string[] args)
    {
        int port = 8650, maxClients = 3, slotCount = 4;
        bool stars = true;
        string? networkArg = null;
        (string target, string? gameLog) = MiniTarget();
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
                case "--network": networkArg = Next() ?? ""; break;
                case "--no-stars": stars = false; break;
                case "--enable":
                    string? folderArg = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : null;
                    string appFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TURZX.SC.Web") /* folder name kept from before the ASCT rename */;
                    return TelemetrySwitch.EnableFromCommandLine(folderArg, LoadSetting(Path.Combine(appFolder, "settings.json"), "GameFolder"), gameLog);
                case "--render-samples": return Samples.Render(Next() ?? "samples");
                case "-h" or "--help" or "/?":
                    Console.WriteLine("""
                        TURZX ASCT Web: der Star-Citizen-Bildschirm der ASCT Mini als Webseite fürs Tablet (gleiches Netz).

                          TURZX.ASCT.Web.exe [--port 8650] [--clients 3] [--tokens 4] [--target http://127.0.0.1:2942]
                                           [--gamelog <Game.log>] [--no-stars] [--network 192.168.1.0/24]
                          TURZX.ASCT.Web.exe --enable [<StarCitizen\LIVE>]   Telemetrie im Spiel einschalten (SC 4.10 + 5.0)

                        --network: erlaubte Netze (z. B. "192.168.1.0/24, 192.168.2.0/24" oder "auto" = Netze der
                        Netzwerkkarten). Nur private Netze; Internet-Adressen und localhost werden abgelehnt.
                        127.0.0.1 (dieser PC selbst) darf immer.

                        --enable setzt die Benutzer-Umgebungsvariable GRPC_CLIENT_SERVER_ENABLED=true (SC 4.10) und
                        trägt server.game.telemetry.enabled = 1 in user.cfg ein (SC 5.0). Ohne Ordner: alle gefundenen.

                        Tasten im Fenster: N = neuer Token, 1-9 = Token löschen, S = Netz einstellen,
                        T = Telemetrie einschalten, L = Liste, Q = Beenden
                        """);
                    return 0;
                default:
                    Console.Error.WriteLine($"Unbekannt: {args[i]} (--help zeigt alles)");
                    return 2;
            }
        }
        slotCount = Math.Clamp(slotCount, 1, 9);
        maxClients = Math.Clamp(maxClients, 1, slotCount);

        using var mutex = new Mutex(true, $@"Local\TURZX.SC.Web.{port}" /* name kept: old and new exe never share a port */, out bool first);
        if (!first)
        {
            Console.Error.WriteLine($"TURZX ASCT Web läuft schon auf Port {port}.");
            return 1;
        }

        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.Title = "TURZX ASCT Web";
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TURZX.SC.Web") /* folder name kept from before the ASCT rename */;
        var tokens = new TokenStore(Path.Combine(folder, "tokens.json"), slotCount, maxClients);
        var lan = new LanFilter();
        string settingsFile = Path.Combine(folder, "settings.json");
        string networkText = networkArg ?? LoadSetting(settingsFile, "Network") ?? "";
        if (!LanFilter.TryParse(networkText, out var networks, out string networkError))
        {
            Console.Error.WriteLine($"Netz: {networkError}");
            return 2;
        }
        lan.Manual = networks;
        if (networkArg is not null) SaveSetting(settingsFile, "Network", networkArg.Trim());
        var live = new LiveState();
        var renderer = new FrameRenderer(live, stars);
        var server = new WebServer(tokens, lan, renderer, Log);
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };

        _ = TelemetryReader.RunAsync(target, gameLog, live, stop.Token);
        _ = Task.Run(() => renderer.RunAsync(Path.Combine(AppContext.BaseDirectory, "ships"), stop.Token));
        Task serve = Task.Run(async () =>
        {
            try { await server.RunAsync(port, stop.Token); }
            catch (System.Net.Sockets.SocketException e)
            {
                Log($"Port {port} lässt sich nicht öffnen ({e.Message}). Anderen Port mit --port wählen.");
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

    /// <summary>Game address from the ASCT Mini settings, when it has some.</summary>
    private static (string Target, string? GameLog) MiniTarget()
    {
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TURZX.SC.Mini", "settings.json");
        try
        {
            if (File.Exists(file))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file));
                string target = doc.RootElement.TryGetProperty("Target", out JsonElement t) && t.GetString() is { Length: > 0 } s ? s : "http://127.0.0.1:2942";
                string? log = doc.RootElement.TryGetProperty("GameLog", out JsonElement l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
                return (target, log);
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return ("http://127.0.0.1:2942", null);
    }

    /// <summary>One text value from settings.json (Network, GameFolder), or null.</summary>
    private static string? LoadSetting(string file, string key)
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
    private static void SaveSetting(string file, string key, string value)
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

    /// <summary>
    /// Key T: shows whether the telemetry is on and turns it on: the user variable for SC 4.10 and user.cfg
    /// in the game folder(s) for SC 5.0.
    /// </summary>
    private static void TelemetryMenu(string settingsFile, string? gameLog)
    {
        List<string> folders = TelemetrySwitch.FindChannels(LoadSetting(settingsFile, "GameFolder"), gameLog);
        if (folders.Count > 9) folders = folders[..9];
        lock (ConsoleGate)
        {
            Console.WriteLine();
            Console.WriteLine("Telemetrie im Spiel einschalten (SC 4.10 und 5.0)");
            Console.WriteLine($"  Umgebungsvariable {TelemetrySwitch.Variable} (SC 4.10): " +
                (TelemetrySwitch.VariableOn() ? "an (true)" : TelemetrySwitch.VariableValue() is { } v ? $"aus ({v})" : "nicht gesetzt"));
            if (folders.Count == 0)
                Console.WriteLine("  Kein Spielordner gefunden – mit O den Ordner eingeben (z. B. D:\\StarCitizen\\LIVE).");
            for (int n = 0; n < folders.Count; n++)
                Console.WriteLine($"  [{n + 1}] {folders[n]}   {TelemetrySwitch.CfgState(folders[n])} (SC 5.0)");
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

        Log(TelemetrySwitch.SetVariable());
        if (!variableOnly)
        {
            foreach (string f in chosen!) Log(TelemetrySwitch.SetCfg(f));
            if (chosen.Count == 0) Log("Kein Spielordner: für SC 5.0 Taste T und dann O drücken.");
        }
        Log(TelemetrySwitch.RestartHint);
    }

    /// <summary>Reads a folder path key by key (printable characters, at most 260); Enter takes it, Esc cancels (null).</summary>
    private static string? ReadPathLine()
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

    /// <summary>Key S: type the allowed networks (empty = automatic). Only private networks are taken.</summary>
    private static void AskNetwork(LanFilter lan, string settingsFile)
    {
        lock (ConsoleGate)
        {
            Console.WriteLine();
            Console.WriteLine("Erlaubte Netze eingeben, Form xxx.xxx.xxx.xxx/nn, z. B. 192.168.1.0/24 (bis zu 4, mit Komma).");
            Console.WriteLine("Leer = Netze der Netzwerkkarten. Nur private Netze (10.x, 172.16-31.x, 192.168.x); Internet-");
            Console.WriteLine("Adressen werden abgelehnt; 127.0.0.1 (dieser PC) darf immer. Esc = abbrechen.");
            Console.Write("Netz: ");
        }
        string? text = ReadNetworkLine();
        if (text is null)
        {
            Log("Abgebrochen, Netz bleibt wie es war.");
            return;
        }
        if (!LanFilter.TryParse(text, out var networks, out string error))
        {
            Log($"Nicht übernommen: {error}");
            return;
        }
        lan.Manual = networks;
        SaveSetting(settingsFile, "Network", text.Trim());
        if (networks.Count == 0)
            Log("Netz: automatisch (Netze der Netzwerkkarten).");
        else
        {
            Log("Netz eingestellt: " + string.Join(", ", networks.Select(LanFilter.Format)));
            if (!lan.OwnIPv4().Any())
                Log("Achtung: dieser PC hat selbst keine Adresse in diesem Netz – Tablets erreichen ihn so evtl. nicht.");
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
                    Log($"Neuer Token {made.Number}: {Pretty(made.Token)}  (auf dem Tablet eingeben)");
                else
                    Log($"Alle {tokens.SlotCount} Plätze belegt. Erst einen Token löschen (Taste 1-{tokens.SlotCount}).");
            }
            else if (c is >= '1' and <= '9' && c - '0' <= tokens.SlotCount)
            {
                int number = c - '0';
                TokenStore.SlotView view = tokens.List()[number - 1];
                if (view.Token is null) { Log($"Platz {number} ist leer."); continue; }
                Write($"Token {number} ({Pretty(view.Token)}) löschen? Das Tablet wird sofort abgemeldet. [J/N] ");
                char answer = char.ToUpperInvariant(Console.ReadKey(intercept: true).KeyChar);
                Write(answer is 'J' or 'Y' ? "ja\n" : "nein\n");
                if (answer is 'J' or 'Y' && tokens.Delete(number))
                    Log($"Token {number} gelöscht.");
            }
            else if (c == 'S')
            {
                AskNetwork(lan, settingsFile);
                PrintHeader(lan, port, tokens);
            }
            else if (c == 'T')
                TelemetryMenu(settingsFile, gameLog);
            else if (c == 'L')
                PrintHeader(lan, port, tokens);
            else if (c is 'Q' || key.Key == ConsoleKey.Escape)
            {
                Log("Beendet.");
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
                "ship" => renderer.Ship is { Length: > 0 } s ? $"im Schiff ({Dashboard.ShipName(s)})" : "im Schiff",
                "foot" => "zu Fuß",
                "menu" => "verbunden, Menü / warte auf Spawn",
                _ => TelemetrySwitch.VariableOn() ? "offline (Spiel nicht gefunden)" : "offline (Spiel nicht gefunden – Telemetrie aus? Taste T)"
            };
            if (state != last) { Log($"Star Citizen: {state}"); last = state; }
            if (tokens.AnyWentIdle(ref active)) PrintTokens(tokens);
        }
    }

    private static void PrintHeader(LanFilter lan, int port, TokenStore tokens)
    {
        lock (ConsoleGate)
        {
            Console.WriteLine();
            Console.WriteLine("TURZX ASCT Web – Star-Citizen-Bildschirm fürs Tablet");
            Console.WriteLine("Auf dem Tablet (gleiches WLAN/Netz) im Browser öffnen:");
            IPAddress[] own = lan.OwnIPv4().ToArray();
            foreach (IPAddress ip in own)
                Console.WriteLine($"   http://{ip}:{port}/");
            if (own.Length == 0)
                Console.WriteLine("   (dieser PC hat keine Adresse in einem erlaubten privaten Netz – Taste S)");
            Console.WriteLine($"Am PC selbst: http://127.0.0.1:{port}/");
            var allowed = lan.Networks;
            Console.WriteLine((lan.Manual.Count > 0 ? "Erlaubte Netze (eingestellt): " : "Erlaubte Netze (automatisch): ") +
                (allowed.Count == 0 ? "keine" : string.Join(", ", allowed.Select(LanFilter.Format))));
            Console.WriteLine($"Telemetrie: Umgebungsvariable {TelemetrySwitch.Variable} (SC 4.10) " +
                (TelemetrySwitch.VariableOn() ? "an" : "aus") + ", SC 5.0 über user.cfg – Taste T prüft und schaltet ein");
            Console.WriteLine("Tasten: N = neuer Token   1-" + tokens.SlotCount + " = Token löschen   S = Netz einstellen   T = Telemetrie einschalten   L = Liste/Adresse   Q = Beenden");
        }
        PrintTokens(tokens);
    }

    private static void PrintTokens(TokenStore tokens)
    {
        lock (ConsoleGate)
        {
            IReadOnlyList<TokenStore.SlotView> list = tokens.List();
            Console.WriteLine($"Tokens ({list.Count(v => v.Active)} von max. {tokens.MaxClients} Tablets verbunden):");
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
        lock (ConsoleGate)
            Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {text}");
    }

    private static void Write(string text)
    {
        lock (ConsoleGate)
            Console.Write(text);
    }
}
