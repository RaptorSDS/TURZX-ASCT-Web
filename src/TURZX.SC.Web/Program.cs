using System.Net;
using System.Text.Json;
using TURZX.StarCitizen.Bridge;

namespace TURZX.StarCitizen.Web;

// Star Citizen screen of the SC Mini as a web page for tablets in the same network (see README.md).
internal static class Program
{
    private static readonly Lock ConsoleGate = new();

    private static int Main(string[] args)
    {
        int port = 8650, maxClients = 3, slotCount = 4;
        bool stars = true;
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
                case "--no-stars": stars = false; break;
                case "--enable": return Setup.Enable(Next() ?? "");
                case "--render-samples": return Samples.Render(Next() ?? "samples");
                case "-h" or "--help" or "/?":
                    Console.WriteLine("""
                        TURZX SC Web: der Star-Citizen-Bildschirm der SC Mini als Webseite fürs Tablet (gleiches Netz).

                          TURZX.SC.Web.exe [--port 8650] [--clients 3] [--tokens 4] [--target http://127.0.0.1:2942]
                                           [--gamelog <Game.log>] [--no-stars]
                          TURZX.SC.Web.exe --enable <StarCitizen\LIVE>   Telemetrie im Spiel einschalten

                        Tasten im Fenster: N = neuer Token, 1-9 = Token löschen, L = Liste, Q = Beenden
                        """);
                    return 0;
                default:
                    Console.Error.WriteLine($"Unbekannt: {args[i]} (--help zeigt alles)");
                    return 2;
            }
        }
        slotCount = Math.Clamp(slotCount, 1, 9);
        maxClients = Math.Clamp(maxClients, 1, slotCount);

        using var mutex = new Mutex(true, $@"Local\TURZX.SC.Web.{port}", out bool first);
        if (!first)
        {
            Console.Error.WriteLine($"TURZX SC Web läuft schon auf Port {port}.");
            return 1;
        }

        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Console.Title = "TURZX SC Web";
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TURZX.SC.Web");
        var tokens = new TokenStore(Path.Combine(folder, "tokens.json"), slotCount, maxClients);
        var lan = new LanFilter();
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
        KeyLoop(tokens, lan, port, stop);
        stop.Cancel();
        try { serve.Wait(2000); } catch (AggregateException) { }
        return 0;
    }

    /// <summary>Game address from the SC Mini settings, when it has some.</summary>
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

    private static void KeyLoop(TokenStore tokens, LanFilter lan, int port, CancellationTokenSource stop)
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
                _ => "offline (Spiel nicht gefunden)"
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
            Console.WriteLine("TURZX SC Web – Star-Citizen-Bildschirm fürs Tablet");
            Console.WriteLine("Auf dem Tablet (gleiches WLAN/Netz) im Browser öffnen:");
            IPAddress[] own = lan.OwnIPv4().ToArray();
            foreach (IPAddress ip in own)
                Console.WriteLine($"   http://{ip}:{port}/");
            if (own.Length == 0)
                Console.WriteLine($"   (kein Netzwerk gefunden) – lokal: http://localhost:{port}/");
            Console.WriteLine("Erlaubt sind nur Geräte aus demselben Subnetz: " +
                string.Join(", ", lan.Networks.Where(n => n.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    .Select(n => $"{Network(n.Address, n.Prefix)}/{n.Prefix}")));
            Console.WriteLine("Tasten: N = neuer Token   1-" + tokens.SlotCount + " = Token löschen   L = Liste/Adresse   Q = Beenden");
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

    private static string Network(IPAddress address, int prefix)
    {
        byte[] b = address.GetAddressBytes();
        for (int i = 0; i < b.Length; i++)
        {
            int keep = Math.Clamp(prefix - i * 8, 0, 8);
            b[i] &= (byte)(0xFF << (8 - keep));
        }
        return new IPAddress(b).ToString();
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
