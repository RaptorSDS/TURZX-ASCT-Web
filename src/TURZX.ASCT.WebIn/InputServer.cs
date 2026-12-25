using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using TURZX.StarCitizen.Bridge;
using TURZX.StarCitizen.Web;
using TURZX.StarCitizen.Localization;

namespace TURZX.StarCitizen.WebIn;

/// <summary>
/// The button page for tablets and phones (same small HTTP server and rules as ASCT Web: own subnet only, token
/// login, session cookie). GET /deck.json = the layout, GET /state = lamps and game state, POST /press = trigger.
/// </summary>
internal sealed class InputServer
{
    private const string Cookie = "scwebin";
    private const int MaxHeader = 8192, MaxBody = 256;

    private readonly TokenStore tokens;
    private readonly LanFilter lan;
    private readonly LiveState live;
    private readonly Func<string, int, DeckButton, Task<GameActions.Result>> trigger;
    private readonly Action<string> log;
    private readonly Dictionary<string, (byte[] Body, string Type)> files = [];
    private readonly SemaphoreSlim connections = new(32);
    private readonly Lock gate = new();
    private readonly Dictionary<int, Queue<DateTime>> presses = [];
    private Deck deck;
    private int deckVersion = 1;
    private string? modeId, modeShip;

    /// <param name="trigger">Sends one press to the game (button, slot) and returns the game's answer.</param>
    internal InputServer(TokenStore tokens, LanFilter lan, LiveState live, Deck deck,
        Func<string, int, DeckButton, Task<GameActions.Result>> trigger, Action<string> log)
    {
        this.tokens = tokens;
        this.lan = lan;
        this.live = live;
        this.deck = deck;
        this.trigger = trigger;
        this.log = log;
        Assembly assembly = typeof(InputServer).Assembly;
        foreach (string name in assembly.GetManifestResourceNames().Where(n => n.StartsWith("web/", StringComparison.Ordinal)))
        {
            using Stream stream = assembly.GetManifestResourceStream(name)!;
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            string type = Path.GetExtension(name) switch
            {
                ".html" => "text/html; charset=utf-8",
                ".js" => "text/javascript; charset=utf-8",
                ".css" => "text/css; charset=utf-8",
                ".svg" => "image/svg+xml",
                _ => "application/octet-stream"
            };
            files[name[4..]] = (memory.ToArray(), type);
        }
    }

    /// <summary>New buttons.json (key R): pages reload the layout with their next state poll.</summary>
    internal void SetDeck(Deck d)
    {
        lock (gate) { deck = d; deckVersion++; modeId = null; }
    }

    internal async Task RunAsync(int port, CancellationToken ct)
    {
        TcpListener listener;
        try
        {
            listener = new TcpListener(IPAddress.IPv6Any, port);
            listener.Server.DualMode = true;
            listener.Start();
        }
        catch (SocketException)
        {
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
        }
        using CancellationTokenRegistration stopOnCancel = ct.Register(listener.Stop);
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct); }
            catch (Exception) when (ct.IsCancellationRequested) { break; }
            catch (SocketException) { continue; }
            _ = Task.Run(() => HandleClientAsync(client, ct), CancellationToken.None);
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            if (client.Client.RemoteEndPoint is not IPEndPoint remote) return;
            IPAddress ip = remote.Address.IsIPv4MappedToIPv6 ? remote.Address.MapToIPv4() : remote.Address;
            if (!lan.Allows(ip))
            {
                log(Localizer.F("con.log.other_network", ip));
                return;
            }
            if (!await connections.WaitAsync(0, ct)) return;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                client.NoDelay = true;
                NetworkStream stream = client.GetStream();
                for (int request = 0; request < 5000 && !timeout.IsCancellationRequested; request++)
                {
                    Request? r = await ReadRequestAsync(stream, timeout.Token);
                    if (r is null) return;
                    Response response = await HandleAsync(r, ip, timeout.Token);
                    bool keep = r.KeepAlive && response.Status < 400;
                    await WriteAsync(stream, response, keep, r.Method == "HEAD", timeout.Token);
                    if (!keep) return;
                    timeout.CancelAfter(TimeSpan.FromSeconds(15));
                }
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
            finally { connections.Release(); }
        }
    }

    // ---------------------------------------------------------------- routing

    internal sealed record Request(string Method, string Path, Dictionary<string, string> Query, Dictionary<string, string> Headers, string Body)
    {
        public bool KeepAlive => !Headers.TryGetValue("connection", out string? c) || !c.Contains("close", StringComparison.OrdinalIgnoreCase);
        public string? Header(string name) => Headers.TryGetValue(name, out string? v) ? v : null;
    }

    internal sealed record Response(int Status, string Type, byte[] Body, Dictionary<string, string>? Extra = null);

    internal async Task<Response> HandleAsync(Request r, IPAddress ip, CancellationToken ct)
    {
        if (!HostOk(r.Header("host")))
            return Text(421, Localizer.T("web.http.wrong_host"));

        string? session = CookieValue(r.Header("cookie"));
        switch (r.Method, r.Path)
        {
            case ("GET" or "HEAD", "/"):
            {
                (TokenStore.Access access, _) = tokens.Check(session, ip);
                return access switch
                {
                    TokenStore.Access.Ok => File("deck.html"),
                    TokenStore.Access.Full => LoginPage(503, Localizer.F("webin.http.full_login", tokens.MaxClients)),
                    _ => LoginPage(200, null)
                };
            }
            case ("POST", "/login"):
            {
                if (!SameOrigin(r)) return Text(403, Localizer.T("web.http.forbidden"));
                string typed = Form(r.Body).GetValueOrDefault("token", "");
                (TokenStore.LoginResult result, string? newSession, int slot) = tokens.Login(typed, ip);
                switch (result)
                {
                    case TokenStore.LoginResult.Ok:
                        log(Localizer.F("webin.log.signed_in", slot, ip));
                        return Redirect("/", $"{Cookie}={newSession}; Path=/; Max-Age=31536000; HttpOnly; SameSite=Strict");
                    case TokenStore.LoginResult.Full:
                        return LoginPage(503, Localizer.F("webin.http.full_login", tokens.MaxClients));
                    case TokenStore.LoginResult.Locked:
                        log(Localizer.F("con.log.locked", ip));
                        return LoginPage(429, Localizer.T("web.http.too_many"));
                    default:
                        log(Localizer.F("con.log.wrong_token", ip));
                        return LoginPage(401, Localizer.T("web.http.wrong_token"));
                }
            }
            case ("POST", "/logout"):
                if (!SameOrigin(r)) return Text(403, Localizer.T("web.http.forbidden"));
                tokens.Logout(session);
                return Redirect("/", $"{Cookie}=; Path=/; Max-Age=0; HttpOnly; SameSite=Strict");
            case ("GET" or "HEAD", "/deck.json"):
            {
                if (Denied(session, ip, out _) is { } no) return no;
                return JsonResponse(DeckJson());
            }
            case ("GET" or "HEAD", "/state"):
            {
                if (Denied(session, ip, out _) is { } no) return no;
                return JsonResponse(StateJson());
            }
            case ("POST", "/press"):
            {
                // Cross-site pages cannot set this header without a CORS preflight, which this server never allows.
                if (!SameOrigin(r) || r.Header("x-scin") != "1") return Text(403, Localizer.T("web.http.forbidden"));
                if (Denied(session, ip, out int slot) is { } no) return no;
                string id = Form(r.Body).GetValueOrDefault("id", "");
                DeckButton? button;
                lock (gate) button = deck.Find(id);
                if (button is null) return JsonResponse(new { ok = false, status = "unknown", text = Localizer.T("webin.http.unknown_button") }, 404);
                if (!Allow(slot)) return JsonResponse(new { ok = false, status = "rate", text = Localizer.T("webin.http.too_fast") }, 429);
                GameActions.Result result = await trigger(id, slot, button);
                if (result.Ok && button.Lit == "mode")
                    lock (gate) { modeId = id; modeShip = CurrentShip(); }
                return JsonResponse(new { ok = result.Ok, status = result.Status, text = result.Text });
            }
            case ("GET" or "HEAD", _) when r.Path.StartsWith("/icons/", StringComparison.Ordinal) && r.Path.EndsWith(".svg", StringComparison.Ordinal):
            {
                // The game's own symbols (CIG asset licence): only for signed-in devices, never as a download for anyone.
                if (Denied(session, ip, out _) is { } no) return no;
                string action = r.Path["/icons/".Length..^".svg".Length];
                return DeckIcons.Get(action) is { } svg
                    ? new Response(200, "image/svg+xml", svg, new Dictionary<string, string>
                        { ["Cache-Control"] = "private, max-age=86400" })
                    : Text(404, Localizer.T("web.http.not_found"));
            }
            case ("GET" or "HEAD", _):
            {
                string name = r.Path.TrimStart('/');
                if (name is "deck.html" or "login.html" || !files.ContainsKey(name)) return Text(404, Localizer.T("web.http.not_found"));
                return File(name);
            }
            default:
                return Text(405, Localizer.T("web.http.not_allowed"));
        }
    }

    private Response? Denied(string? session, IPAddress ip, out int slot)
    {
        (TokenStore.Access access, slot) = tokens.Check(session, ip);
        if (access == TokenStore.Access.Unknown) return Text(401, Localizer.T("web.http.sign_in"));
        if (access == TokenStore.Access.Full) return Text(503, Localizer.T("webin.http.full"));
        return null;
    }

    /// <summary>At most 6 presses a second per device (the game also has its own debounce).</summary>
    private bool Allow(int slot)
    {
        lock (gate)
        {
            if (!presses.TryGetValue(slot, out Queue<DateTime>? q)) presses[slot] = q = new Queue<DateTime>();
            DateTime now = DateTime.UtcNow;
            while (q.Count > 0 && now - q.Peek() > TimeSpan.FromSeconds(1)) q.Dequeue();
            if (q.Count >= 6) return false;
            q.Enqueue(now);
            return true;
        }
    }

    private string? CurrentShip() => live.Snapshot().Frame?.Vehicle?.State?.Name;

    internal object DeckJson()
    {
        lock (gate)
        {
            return new
            {
                version = deckVersion,
                icons = DeckIcons.Tag,
                columns = deck.Columns,
                rows = deck.Rows.Select((row, ri) => row.Select((b, ci) => new
                {
                    id = Deck.Id(ri, ci),
                    label = b.Label,
                    icon = b.Icon,
                    glyph = b.GameSymbol && DeckIcons.Has(b.Action) ? b.Action : null,
                    group = b.Group,
                    lamp = b.Lit is not null,
                    confirm = b.Confirm,
                }).ToArray()).ToArray(),
            };
        }
    }

    internal object StateJson()
    {
        (Bridge.Telemetry.TelemetryStreamResponse? frame, string state, _) = live.Snapshot();
        Dictionary<string, bool> states = Deck.LitStates(frame);
        string? ship = frame?.Vehicle?.State?.Name;
        lock (gate)
        {
            // SC 5.0 PTU (Dec 2026) sends the operator mode: mode buttons follow it. Older builds: the last pressed
            // mode button stays lit while the ship stays.
            Bridge.Telemetry.ActorState? actor = frame?.Actor?.State;
            Bridge.Telemetry.ActorOperatorMode? gameMode = actor is { HasOperatorMode: true } ? actor.OperatorMode : null;
            if (modeId is not null && (state != "ship" || ship != modeShip)) modeId = null;
            var lit = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int ri = 0; ri < deck.Rows.Count; ri++)
                for (int ci = 0; ci < deck.Rows[ri].Count; ci++)
                {
                    DeckButton b = deck.Rows[ri][ci];
                    string id = Deck.Id(ri, ci);
                    if (b.Lit == "mode")
                        lit[id] = gameMode is { } gm && Deck.ModeOf(b.Action) is { } bm ? gm == bm : id == modeId;
                    else if (b.Lit is not null) lit[id] = states.GetValueOrDefault(b.Lit);
                }
            return new
            {
                version = deckVersion,
                game = state,
                ship = ship is { Length: > 0 } ? ShipName(ship) : null,
                lit,
            };
        }
    }

    /// <summary>"AEGS_Gladius_12345" -> "Gladius" (as on the ASCT Mini screen).</summary>
    internal static string ShipName(string raw)
    {
        var parts = raw.Split('_', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (parts.Count > 1 && parts[^1].All(char.IsDigit)) parts.RemoveAt(parts.Count - 1);
        if (parts.Count > 1 && parts[0].Length <= 4 && parts[0].All(char.IsUpper)) parts.RemoveAt(0);
        return parts.Count == 0 ? raw : string.Join(' ', parts);
    }

    private static bool HostOk(string? host)
    {
        if (string.IsNullOrEmpty(host)) return false;
        string name = host;
        if (name.StartsWith('['))
            name = name[1..Math.Max(1, name.IndexOf(']'))];
        else if (name.Count(c => c == ':') == 1)
            name = name[..name.IndexOf(':')];
        return IPAddress.TryParse(name, out _)
            || name.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)
            || name.Equals(Environment.MachineName + ".local", StringComparison.OrdinalIgnoreCase)
            || name.Equals(Environment.MachineName + ".fritz.box", StringComparison.OrdinalIgnoreCase);
    }

    private static bool SameOrigin(Request r)
    {
        string? origin = r.Header("origin");
        if (string.IsNullOrEmpty(origin) || origin == "null") return origin is null;
        return Uri.TryCreate(origin, UriKind.Absolute, out Uri? o) && string.Equals(o.Authority, r.Header("host"), StringComparison.OrdinalIgnoreCase);
    }

    private static string? CookieValue(string? header)
    {
        if (header is null) return null;
        foreach (string part in header.Split(';'))
        {
            string p = part.Trim();
            if (p.StartsWith(Cookie + "=", StringComparison.Ordinal)) return p[(Cookie.Length + 1)..];
        }
        return null;
    }

    private static Dictionary<string, string> Form(string body)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = pair.IndexOf('=');
            string key = Uri.UnescapeDataString((eq < 0 ? pair : pair[..eq]).Replace('+', ' '));
            string value = eq < 0 ? "" : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
            result[key] = value;
        }
        return result;
    }

    private Response File(string name) => files.TryGetValue(name, out var f)
        ? new Response(200, f.Type, PageText.Translate(name, f.Body))
        : Text(404, Localizer.T("web.http.not_found"));

    private Response LoginPage(int status, string? message)
    {
        string html = Encoding.UTF8.GetString(PageText.Translate("login.html", files["login.html"].Body))
            .Replace("{{message}}", message is null ? "" : WebUtility.HtmlEncode(message))
            .Replace("{{hidden}}", message is null ? "hidden" : "");
        return new Response(status, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html));
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static Response JsonResponse(object value, int status = 200) =>
        new(status, "application/json; charset=utf-8", JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions));

    private static Response Text(int status, string text) => new(status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text));

    private static Response Redirect(string to, string cookie) =>
        new(303, "text/plain; charset=utf-8", [], new() { ["Location"] = to, ["Set-Cookie"] = cookie });

    // ---------------------------------------------------------------- HTTP (as in ASCT Web)

    private static async Task<Request?> ReadRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        var head = new List<byte>(1024);
        var one = new byte[1];
        while (true)
        {
            if (await stream.ReadAsync(one, ct) == 0) return null;
            head.Add(one[0]);
            int n = head.Count;
            if (n >= 4 && head[n - 4] == '\r' && head[n - 3] == '\n' && head[n - 2] == '\r' && head[n - 1] == '\n') break;
            if (n > MaxHeader) return null;
        }
        string[] lines = Encoding.ASCII.GetString(head.ToArray()).Split("\r\n");
        string[] first = lines[0].Split(' ');
        if (first.Length < 3 || !first[2].StartsWith("HTTP/1.", StringComparison.Ordinal)) return null;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon > 0) headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }
        if (first[2] == "HTTP/1.0" && !headers.ContainsKey("connection")) headers["connection"] = "close";
        string target = first[1];
        int q = target.IndexOf('?');
        string path = q < 0 ? target : target[..q];
        var query = new Dictionary<string, string>(StringComparer.Ordinal);
        if (q >= 0) foreach (var kv in Form(target[(q + 1)..])) query[kv.Key] = kv.Value;

        string body = "";
        if (headers.TryGetValue("content-length", out string? len))
        {
            if (!int.TryParse(len, out int length) || length < 0 || length > MaxBody) return null;
            var buffer = new byte[length];
            await stream.ReadExactlyAsync(buffer, ct);
            body = Encoding.UTF8.GetString(buffer);
        }
        else if (headers.ContainsKey("transfer-encoding")) return null;
        return new Request(first[0].ToUpperInvariant(), path, query, headers, body);
    }

    private static async Task WriteAsync(NetworkStream stream, Response r, bool keepAlive, bool headOnly, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.Append($"HTTP/1.1 {r.Status} {Reason(r.Status)}\r\n");
        sb.Append($"Content-Type: {r.Type}\r\n");
        sb.Append($"Content-Length: {r.Body.Length}\r\n");
        sb.Append(keepAlive ? "Connection: keep-alive\r\nKeep-Alive: timeout=15\r\n" : "Connection: close\r\n");
        sb.Append("X-Content-Type-Options: nosniff\r\n");
        sb.Append("X-Frame-Options: DENY\r\n");
        sb.Append("Referrer-Policy: same-origin\r\n");
        sb.Append("Content-Security-Policy: default-src 'self'; img-src 'self' data:; style-src 'self'; script-src 'self'; connect-src 'self'; frame-ancestors 'none'; form-action 'self'\r\n");
        if (r.Extra is null || !r.Extra.ContainsKey("Cache-Control")) sb.Append("Cache-Control: no-store\r\n");
        if (r.Extra is not null)
            foreach ((string key, string value) in r.Extra) sb.Append($"{key}: {value}\r\n");
        sb.Append("\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()), ct);
        if (!headOnly && r.Body.Length > 0) await stream.WriteAsync(r.Body, ct);
    }

    private static string Reason(int status) => status switch
    {
        200 => "OK", 303 => "See Other", 401 => "Unauthorized", 403 => "Forbidden", 404 => "Not Found",
        405 => "Method Not Allowed", 421 => "Misdirected Request", 429 => "Too Many Requests", 503 => "Service Unavailable",
        _ => "Error"
    };
}
