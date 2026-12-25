using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using TURZX.StarCitizen.Localization;

namespace TURZX.StarCitizen.Web;

/// <summary>What a tablet shows: the whole ASCT Mini screen, only the ship or only the player, or one of the SC 5.0
/// pages. Same order as FlexDashboard.Part. Compact (added to a view) = short form of the SC 5.0 pages for phones.</summary>
internal enum View { Both, Ship, Player, Nav, Flight, Perf, Mission, Compact = 16 }

/// <summary>The current screen as PNG for one view and pixel size; null while it is not drawn yet.</summary>
internal interface IFrameSource
{
    (byte[] Png, string ETag)? Get(View view, int width, int height);
}

/// <summary>
/// A tiny HTTP server (no admin rights or URL reservation needed): login page, the viewer page and the screen
/// as PNG. Only the own subnet gets an answer at all, and everything but the login needs the session cookie.
/// </summary>
internal sealed class WebServer
{
    private const string Cookie = "scweb";
    private const int MaxHeader = 8192, MaxBody = 1024;

    private readonly TokenStore tokens;
    private readonly LanFilter lan;
    private readonly IFrameSource frames;
    private readonly Action<string> log;
    private readonly Dictionary<string, (byte[] Body, string Type)> files = [];
    private readonly SemaphoreSlim connections = new(32);

    internal WebServer(TokenStore tokens, LanFilter lan, IFrameSource frames, Action<string> log)
    {
        this.tokens = tokens;
        this.lan = lan;
        this.frames = frames;
        this.log = log;
        Assembly assembly = typeof(WebServer).Assembly;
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
                ".png" => "image/png",
                ".svg" => "image/svg+xml",
                ".webmanifest" => "application/manifest+json",
                _ => "application/octet-stream"
            };
            files[name[4..]] = (memory.ToArray(), type);
        }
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
            listener = new TcpListener(IPAddress.Any, port);   // no IPv6 on this PC
            listener.Start();
        }
        using CancellationTokenRegistration stopOnCancel = ct.Register(listener.Stop);
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct); }
            catch (Exception) when (ct.IsCancellationRequested) { break; }
            catch (SocketException) { continue; }
            _ = Task.Run(() => HandleAsync(client, ct), CancellationToken.None);
        }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            if (client.Client.RemoteEndPoint is not IPEndPoint remote) return;
            IPAddress ip = remote.Address.IsIPv4MappedToIPv6 ? remote.Address.MapToIPv4() : remote.Address;
            if (!lan.Allows(ip))
            {
                // Not from the own subnet: no page, no hint, just closed.
                log(Localizer.F("con.log.other_network", ip));
                return;
            }
            if (!await connections.WaitAsync(0, ct)) return;   // flooded
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                client.NoDelay = true;
                NetworkStream stream = client.GetStream();
                // Keep-alive: a tablet asks for a picture every second, so reuse the connection.
                for (int request = 0; request < 1000 && !timeout.IsCancellationRequested; request++)
                {
                    Request? r = await ReadRequestAsync(stream, timeout.Token);
                    if (r is null) return;
                    Response response = Handle(r, ip);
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

    internal Response Handle(Request r, IPAddress ip)
    {
        // DNS rebinding: a web page elsewhere must not reach this server through a made-up host name.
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
                    TokenStore.Access.Ok => File("viewer.html"),
                    TokenStore.Access.Full => LoginPage(503, Localizer.F("web.http.full_login", tokens.MaxClients)),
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
                        log(Localizer.F("web.log.signed_in", slot, ip));
                        return Redirect("/", $"{Cookie}={newSession}; Path=/; Max-Age=31536000; HttpOnly; SameSite=Strict");
                    case TokenStore.LoginResult.Full:
                        return LoginPage(503, Localizer.F("web.http.full_login", tokens.MaxClients));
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
            case ("GET" or "HEAD", "/frame.png"):
            {
                (TokenStore.Access access, _) = tokens.Check(session, ip);
                if (access == TokenStore.Access.Unknown) return Text(401, Localizer.T("web.http.sign_in"));
                if (access == TokenStore.Access.Full) return Text(503, Localizer.T("web.http.full")) with { Extra = new() { ["X-ASCT-Full"] = "1" } };
                (int width, int height) = SnapSize(r.Query.GetValueOrDefault("w"), r.Query.GetValueOrDefault("h"));
                View view = (View)TURZX.StarCitizen.Bridge.FlexDashboard.ParsePart(r.Query.GetValueOrDefault("v"));
                if (r.Query.GetValueOrDefault("c") == "1") view |= View.Compact;
                (byte[] Png, string ETag)? frame = WaitForFrame(view, width, height);
                if (frame is null) return Text(503, Localizer.T("web.http.drawing")) with { Extra = new() { ["Retry-After"] = "1" } };
                string etag = frame.Value.ETag;
                var extra = new Dictionary<string, string> { ["ETag"] = etag, ["Cache-Control"] = "no-cache, private" };
                if (r.Header("if-none-match") == etag) return new Response(304, "image/png", [], extra);
                return new Response(200, "image/png", frame.Value.Png, extra);
            }
            case ("GET" or "HEAD", _):
            {
                string name = r.Path.TrimStart('/');
                if (name is "viewer.html" or "login.html" || !files.ContainsKey(name)) return Text(404, Localizer.T("web.http.not_found"));
                return File(name);
            }
            default:
                return Text(405, Localizer.T("web.http.not_allowed"));
        }
    }

    /// <summary>
    /// The picture size the tablet asked for (its screen in real pixels), in steps of 8 pixels, from 160 up to
    /// 3200 a side and at most about 7 megapixels (a 14" tablet is 2048 x 1960 = 4 MP).
    /// </summary>
    internal static (int Width, int Height) SnapSize(string? w, string? h)
    {
        static int Parse(string? s, int fallback) => int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int v) ? v : fallback;
        int width = Math.Clamp(Parse(w, 800), 160, 3200), height = Math.Clamp(Parse(h, 600), 160, 3200);
        double area = (double)width * height, max = 7_000_000;
        if (area > max)
        {
            double f = Math.Sqrt(max / area);
            width = (int)(width * f);
            height = (int)(height * f);
        }
        return (Math.Max(160, width / 8 * 8), Math.Max(160, height / 8 * 8));
    }

    /// <summary>A new size or view is drawn by the next tick of the render loop: wait for it a little.</summary>
    private (byte[] Png, string ETag)? WaitForFrame(View view, int width, int height)
    {
        for (int i = 0; i < 30; i++)
        {
            if (frames.Get(view, width, height) is { } f) return f;
            Thread.Sleep(100);
        }
        return null;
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

    /// <summary>Form posts must come from the own page (Origin, if the browser sends one, has the same host).</summary>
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

    private static Response Text(int status, string text) => new(status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text));

    private static Response Redirect(string to, string cookie) =>
        new(303, "text/plain; charset=utf-8", [], new() { ["Location"] = to, ["Set-Cookie"] = cookie });

    // ---------------------------------------------------------------- HTTP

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
        sb.Append("Content-Security-Policy: default-src 'self'; img-src 'self' blob:; style-src 'self'; script-src 'self'; frame-ancestors 'none'; form-action 'self'\r\n");
        if (r.Extra is null || !r.Extra.ContainsKey("Cache-Control")) sb.Append("Cache-Control: no-store\r\n");
        if (r.Extra is not null)
            foreach ((string key, string value) in r.Extra) sb.Append($"{key}: {value}\r\n");
        sb.Append("\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()), ct);
        if (!headOnly && r.Body.Length > 0) await stream.WriteAsync(r.Body, ct);
    }

    private static string Reason(int status) => status switch
    {
        200 => "OK", 303 => "See Other", 304 => "Not Modified", 401 => "Unauthorized", 403 => "Forbidden",
        404 => "Not Found", 405 => "Method Not Allowed", 421 => "Misdirected Request", 429 => "Too Many Requests",
        503 => "Service Unavailable", _ => "Error"
    };
}
