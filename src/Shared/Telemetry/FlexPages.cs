using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using TURZX.StarCitizen.Localization;

namespace TURZX.StarCitizen.Bridge;

/// <summary>
/// Single pages for the SC 5.0 data (PTU Dec 2026): navigator, flight instruments, performance and mission.
/// Same building blocks as the ship and player parts, so they fit any size from the 3.5" display to a 14" tablet.
/// </summary>
internal sealed partial class FlexDashboard
{
    // FPS history for the performance page: one value a second, two minutes.
    private readonly Queue<double> fpsHistory = new();
    private DateTime fpsTaken;
    private const int FpsHistoryLength = 120;

    // ---------------------------------------------------------------- shared

    private void PageHeader(Graphics g, RectangleF box, string caption, string? badge, Color badgeColor, bool dimmed = false)
    {
        Fill(g, Panel, box.X, box.Y, box.Width, HeaderH);
        HLine(g, box.Y + HeaderH, box.X, box.Right);
        float badgeW = badge is null ? 0 : g.MeasureString(badge, label).Width + 14;
        DrawText(g, Fit(g, caption, title, box.Width - 2 * Pad - badgeW), title, dimmed ? Dim : Text, box.X + Pad, box.Y + 5);
        if (badge is not null) Badge(g, badge, box.Right - Pad, box.Y + 7, badgeColor);
    }

    private static RectangleF Body(RectangleF box) =>
        RectangleF.FromLTRB(box.X + Pad, box.Y + HeaderH + Pad, box.Right - Pad, box.Bottom - Pad);

    /// <summary>Two columns side by side when the body is wide, else one column of all blocks.</summary>
    private static void TwoColumns(Graphics g, RectangleF body, Block[] left, Block[] right, float share = 0.5f)
    {
        if (body.Width / Math.Max(1, body.Height) >= 1.05f)
        {
            float c1 = body.Width * share;
            Column(g, new RectangleF(body.X, body.Y, c1 - Gap, body.Height), left);
            VLine(g, body.X + c1 + Gap / 2 - 1, body.Y, body.Bottom);
            Column(g, new RectangleF(body.X + c1 + Gap, body.Y, body.Width - c1 - Gap, body.Height), right);
        }
        else
            Column(g, body, [.. left, .. right]);
    }

    /// <summary>A caption and a text that wraps over up to <paramref name="maxLines"/> lines.</summary>
    private Block TextBlock(string caption, string? text, Font f, Color color, int maxLines, string empty = "-") => new(
        (g, w) => 14 + WrapHeight(g, text ?? empty, f, w, maxLines),
        (g, r) =>
        {
            DrawShrunk(g, caption, small, Dim, r.X, r.Y, r.Width, centre: false);
            Wrap(g, text ?? empty, f, text is null ? Dim : color, new RectangleF(r.X, r.Y + 14, r.Width, r.Height - 14), maxLines);
        });

    /// <summary>Height of a wrapped text, at most <paramref name="maxLines"/> lines (GDI needs a little more than
    /// the font height per line, else the last line is dropped).</summary>
    private static float WrapHeight(Graphics g, string text, Font f, float width, int maxLines)
    {
        float cap = f.GetHeight(g) * maxLines * 1.12f;
        float h = g.MeasureString(text, f, new SizeF(Math.Max(10, width), cap)).Height;
        return Math.Min(h, cap) + 2;
    }

    private static void Wrap(Graphics g, string text, Font f, Color c, RectangleF r, int maxLines)
    {
        r.Height = Math.Min(r.Height, f.GetHeight(g) * maxLines * 1.12f + 2);
        using var brush = new SolidBrush(c);
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisWord };
        g.DrawString(text, f, brush, r, format);
    }

    /// <summary>A row of equally wide big readings (caption over a large value).</summary>
    private Block BigRow(params (string Caption, string Text, Color Color)[] cells) => new(
        (g, w) => 50,
        (g, r) =>
        {
            float cw = r.Width / cells.Length;
            for (int i = 0; i < cells.Length; i++)
            {
                float x = r.X + i * cw, w = cw - (i < cells.Length - 1 ? 8 : 0);
                DrawShrunk(g, cells[i].Caption, small, Dim, x, r.Y, w, centre: false);
                DrawShrunk(g, cells[i].Text, big, cells[i].Color, x, r.Y + 12, w, centre: false);
            }
        });

    private Block ChipRow(List<(string Text, Color Color)> chips) => new(
        (g, w) => chips.Count == 0 ? 0 : FlowChips(g, chips, new RectangleF(0, 0, w, 1000), false, draw: false),
        (g, r) => { if (chips.Count > 0) FlowChips(g, chips, r, false, draw: true); });

    private static double? Dbl(IReadOnlyDictionary<string, object> v, string key) =>
        v.TryGetValue(key, out object? o) ? o switch { double d when !double.IsNaN(d) => d, long l => l, _ => null } : null;

    private static string Duration(double? seconds)
    {
        if (seconds is not { } s) return "-";
        var t = TimeSpan.FromSeconds(Math.Max(0, Math.Round(s)));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// <summary>Quantum distances: Gm, Mm, km or m like the game's HUD.</summary>
    private static string Far(double? metres)
    {
        if (metres is not { } m) return "-";
        CultureInfo c = CultureInfo.CurrentCulture;
        return m >= 1e9 ? (m / 1e9).ToString("0.00", c) + " Gm"
             : m >= 1e6 ? (m / 1e6).ToString("0.0", c) + " Mm"
             : m >= 1e4 ? (m / 1e3).ToString("0", c) + " km"
             : m >= 1e3 ? (m / 1e3).ToString("0.0", c) + " km"
             : m.ToString("0", c) + " m";
    }

    // ---------------------------------------------------------------- navigator

    /// <summary>Location (works on foot too), quantum target, distance left, time left, arrival time, spool/calibration.</summary>
    private void DrawNav(Graphics g, RectangleF box, IReadOnlyDictionary<string, object> v,
        IReadOnlyDictionary<string, object>? ship, bool dimmed)
    {
        // Quantum data only from the ship you sit in.
        IReadOnlyDictionary<string, object> q = !dimmed && ship is not null ? ship : new Dictionary<string, object>();
        string? qtState = Str(q, "qt_state");
        (string? badge, Color badgeColor) = qtState switch
        {
            "TRAVEL" => (Localizer.T("qt.badge.travel"), Accent),
            "ALIGN" => (Localizer.T("qt.badge.align"), Warn),
            "IDLE" => (Localizer.T("qt.badge.ready"), Good),
            "COOLDOWN" => (Localizer.T("qt.badge.cooldown"), Warn),
            "OFF" => (Localizer.T("qt.badge.off"), Dim),
            _ => (null, Dim),
        };
        PageHeader(g, box, Localizer.T("page.nav.title"), badge, badgeColor);
        RectangleF body = Body(box);

        var place = new Block(
            (g, w) => 14 + 34 + (Str(v, "location_path") is null ? 0 : 16),
            (g, r) =>
            {
                DrawText(g, Localizer.T("nav.location"), small, Dim, r.X, r.Y);
                string here = Str(v, "location") ?? Localizer.T("nav.unknown");
                DrawShrunk(g, here.ToUpperInvariant(), big, Str(v, "location") is null ? Dim : Text, r.X, r.Y + 12, r.Width, centre: false);
                if (Str(v, "location_path") is { } path)
                    DrawText(g, Fit(g, path, small, r.Width), small, Dim, r.X, r.Y + 48);
            });
        var where = new List<(string, Color)>();
        if (Str(v, "jurisdiction") is { } jur) where.Add((jur.ToUpperInvariant(), Dim));
        if (Bool(v, "armistice") is { } armistice)
            where.Add((Localizer.T(armistice ? "nav.armistice" : "nav.no_armistice"), armistice ? Good : Dim));
        if (Dbl(v, "crimestat") is { } cs && cs > 0) where.Add((Localizer.F("nav.crimestat", cs.ToString("0", CultureInfo.CurrentCulture)), Bad));

        string? dest = Str(q, "qt_dest");
        Block target = TextBlock(Localizer.T("nav.quantum_target"), dest?.ToUpperInvariant(), title, Accent, 2,
            ship is null ? Localizer.T("nav.no_ship") : dimmed ? Localizer.T("nav.not_on_board") : Localizer.T("nav.no_target_chosen"));
        double? eta = Dbl(q, "qt_eta");
        string arrive = eta is { } e ? DateTime.Now.AddSeconds(e).ToString("HH:mm", CultureInfo.CurrentCulture) : "-";
        Block numbers = BigRow((Localizer.T("nav.distance"), Far(Dbl(q, "qt_dist")), Text), (Localizer.T("dash.time_left"), Duration(eta), Text), (Localizer.T("nav.arrival"), arrive, Accent));
        (string, string)[] barList = qtState == "TRAVEL"
            ? [(Localizer.T("nav.flight"), "qt_progress"), (Localizer.T("nav.qt_tank"), "qt")]
            : [(Localizer.T("nav.spool"), "qt_spool"), (Localizer.T("nav.calibration"), "qt_calib"), (Localizer.T("nav.qt_tank"), "qt")];
        Block bars = Bars(barList, q, false);

        if (compact)
        {
            // Small screens: where am I, where to, how far, how long.
            Block here = new(
                (g, w) => 14 + 34,
                (g, r) =>
                {
                    DrawText(g, Localizer.T("nav.location"), small, Dim, r.X, r.Y);
                    string at = Str(v, "location") ?? Localizer.T("nav.unknown");
                    DrawShrunk(g, at.ToUpperInvariant(), big, Str(v, "location") is null ? Dim : Text, r.X, r.Y + 12, r.Width, centre: false);
                });
            Block destination = TextBlock(Localizer.T("nav.quantum_target"), dest?.ToUpperInvariant(), big, Accent, 2,
                ship is null ? Localizer.T("nav.no_ship") : dimmed ? Localizer.T("nav.not_on_board") : Localizer.T("nav.no_target"));
            Block left = BigRow((Localizer.T("nav.distance"), Far(Dbl(q, "qt_dist")), Text), (Localizer.T("dash.time_left"), Duration(eta), Text));
            Block progress = Bars([(Localizer.T(qtState == "TRAVEL" ? "nav.flight" : "nav.spool"), qtState == "TRAVEL" ? "qt_progress" : "qt_spool")], q, false);
            TwoColumns(g, body, [here, destination], [left, progress]);
            return;
        }
        TwoColumns(g, body, [place, ChipRow(where)], [target, numbers, bars], 0.45f);
    }

    // ---------------------------------------------------------------- flight instruments

    /// <summary>Altimeter (sea level and radar), vertical speed dial, heading tape, speed, G, air density.</summary>
    private void DrawFlight(Graphics g, RectangleF box, IReadOnlyDictionary<string, object>? v, bool dimmed)
    {
        if (v is null)
        {
            PageHeader(g, box, Localizer.T("page.flight.title"), null, Dim);
            DrawCentered(g, Localizer.T("nav.no_ship"), label, Dim, box.X + box.Width / 2, box.Y + box.Height / 2);
            return;
        }
        string name = Dashboard.ShipName(Str(v, "ship") ?? Str(v, "ship_class") ?? Localizer.T("dash.ship_fallback")).ToUpperInvariant();
        string? mode = Str(v, "mode");
        PageHeader(g, box, name, mode, mode == "SCM" ? Warn : Accent, dimmed);
        RectangleF body = Body(box);
        Color fg = dimmed ? Dim : Text;

        var altimeter = new Block(
            (g, w) => 150,
            (g, r) =>
            {
                float tapeW = Math.Min(34, r.Width * 0.22f);
                float tx = r.Right - tapeW;
                Reading(g, r.X, r.Y, tx - r.X - 6, Localizer.T("flight.altitude_msl"), Distance(v, "alt") ?? "-", "", dimmed, huge);
                Reading(g, r.X, r.Y + 56, tx - r.X - 6, Localizer.T("flight.radar_ground"), Distance(v, "radar_alt") ?? "-", "", dimmed, big);
                string? landed = Bool(v, "landed") == true ? Localizer.T("flight.landed") : Str(v, "gear") == "DOWN" ? Localizer.T("flight.gear_down") : null;
                if (landed is not null) DrawText(g, landed, chip, dimmed ? Dim : Good, r.X, r.Y + 110);
                RadarTape(g, new RectangleF(tx, r.Y + 2, tapeW, r.Height - 4), Dbl(v, "radar_alt"), dimmed);
            });
        var vsi = new Block(
            (g, w) => Math.Min(w * 0.62f + 30, 200),
            (g, r) => VsiDial(g, r, Dbl(v, "vsi"), dimmed));
        var heading = new Block(
            (g, w) => 40,
            (g, r) => HeadingTape(g, r, Dbl(v, "heading"), dimmed));
        double? g0 = Dbl(v, "g"), gMax = Dbl(v, "g_max");
        Color gColor = dimmed ? Dim : g0 is { } gv && gMax is { } gm && gm > 0 && gv > gm * 0.85 ? Bad : Text;
        Block misc = BigRow((Localizer.T("flight.speed_ms"), Num(v, "speed", "0"), fg), ("G", Num(v, "g", "0.0"), gColor),
            (Localizer.T("flight.atmosphere"), Num(v, "density", "0.00"), fg));

        float ratio = body.Width / Math.Max(1, body.Height);
        if (compact)
        {
            // Small screens: height, height above ground, climb/sink.
            var heights = new Block(
                (g, w) => 2 * 56,
                (g, r) =>
                {
                    Reading(g, r.X, r.Y, r.Width, Localizer.T("flight.altitude_msl"), Distance(v, "alt") ?? "-", "", dimmed, huge);
                    double? agl = Dbl(v, "radar_alt");
                    Color c = dimmed || agl is null ? Dim : agl < 25 ? Bad : agl < 150 ? Warn : Text;
                    DrawText(g, Localizer.T("flight.above_ground"), small, Dim, r.X, r.Y + 56);
                    DrawShrunk(g, Distance(v, "radar_alt") ?? "-", huge, c, r.X, r.Y + 68, r.Width, centre: false);
                });
            if (ratio >= 1.05f) TwoColumns(g, body, [heights], [vsi]);
            else Column(g, body, [heights, vsi]);
            return;
        }
        if (ratio >= 1.9f)
        {
            float c = body.Width / 3;
            Column(g, new RectangleF(body.X, body.Y, c - Gap, body.Height), [altimeter]);
            Column(g, new RectangleF(body.X + c, body.Y, c - Gap, body.Height), [vsi]);
            Column(g, new RectangleF(body.X + 2 * c, body.Y, body.Width - 2 * c, body.Height), [heading, misc]);
        }
        else if (ratio >= 1.05f)
            TwoColumns(g, body, [altimeter, misc], [vsi, heading]);
        else
            Column(g, body, [altimeter, vsi, heading, misc]);
    }

    /// <summary>Radar altitude as a vertical tape, 0 to 5 km on a log scale (fine near the ground).</summary>
    private void RadarTape(Graphics g, RectangleF r, double? metres, bool dimmed)
    {
        Fill(g, Track, r.X, r.Y, r.Width, r.Height);
        const double top = 5000;
        float Y(double m) => r.Bottom - (float)(Math.Log10(1 + Math.Clamp(m, 0, top)) / Math.Log10(1 + top)) * r.Height;
        if (metres is { } m)
        {
            float y = Y(m);
            Color c = dimmed ? Dim : m < 25 ? Bad : m < 150 ? Warn : Good;
            Fill(g, Color.FromArgb(150, c), r.X, y, r.Width, r.Bottom - y);
            using var pen = new Pen(c, 2f);
            g.DrawLine(pen, r.X - 3, y, r.Right, y);
        }
        foreach (double tick in new double[] { 10, 100, 1000 })
        {
            float y = Y(tick);
            HLine(g, y, r.X, r.X + r.Width * 0.4f);
            string t = tick >= 1000 ? $"{tick / 1000:0}k" : tick.ToString("0", CultureInfo.InvariantCulture);
            DrawText(g, t, small, Dim, r.X + r.Width * 0.4f, y - 7);
        }
        using (var pen = new Pen(Frame)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
    }

    /// <summary>Vertical speed: half dial, 0 at the top, climb to the right, sink to the left, square-root scale to ±300 m/s.</summary>
    private void VsiDial(Graphics g, RectangleF r, double? vsi, bool dimmed)
    {
        DrawShrunk(g, Localizer.T("flight.climb_sink"), small, Dim, r.X, r.Y, r.Width, centre: false);
        float radius = Math.Min(r.Width / 2 - 6, r.Height - 50);
        if (radius < 20) radius = 20;
        float cx = r.X + r.Width / 2, cy = r.Y + 18 + radius;
        const double max = 300;
        // -max = 180° (left), 0 = 270° (top), +max = 360° (right), in GDI angles (clockwise from 3 o'clock).
        float Angle(double s) => 270f + 90f * (float)(Math.Sign(s) * Math.Sqrt(Math.Min(Math.Abs(s), max) / max));
        var arc = new RectangleF(cx - radius, cy - radius, 2 * radius, 2 * radius);
        using (var pen = new Pen(Track, 10f)) g.DrawArc(pen, RectangleF.Inflate(arc, -5, -5), 180, 180);
        using (var pen = new Pen(Frame)) g.DrawArc(pen, arc, 180, 180);
        foreach (double tick in new double[] { -300, -100, -30, -10, 0, 10, 30, 100, 300 })
        {
            double a = Angle(tick) * Math.PI / 180;
            float x0 = cx + (float)Math.Cos(a) * radius, y0 = cy + (float)Math.Sin(a) * radius;
            float x1 = cx + (float)Math.Cos(a) * (radius - 10), y1 = cy + (float)Math.Sin(a) * (radius - 10);
            using (var pen = new Pen(Dim, tick == 0 ? 2f : 1f)) g.DrawLine(pen, x0, y0, x1, y1);
            if (radius > 60 && Math.Abs(tick) >= 30)
            {
                string t = Math.Abs(tick).ToString("0", CultureInfo.InvariantCulture);
                SizeF size = g.MeasureString(t, small);
                float tx = cx + (float)Math.Cos(a) * (radius - 22) - size.Width / 2;
                float ty = cy + (float)Math.Sin(a) * (radius - 22) - size.Height / 2;
                DrawText(g, t, small, Dim, tx, ty);
            }
        }
        if (vsi is { } s)
        {
            Color c = dimmed ? Dim : s < -50 ? Bad : s < -5 ? Warn : s > 5 ? Good : Text;
            double a = Angle(s) * Math.PI / 180;
            using (var pen = new Pen(c, 3f) { EndCap = LineCap.Round, StartCap = LineCap.Round })
                g.DrawLine(pen, cx, cy, cx + (float)Math.Cos(a) * (radius - 14), cy + (float)Math.Sin(a) * (radius - 14));
            Fill(g, c, cx - 4, cy - 4, 8, 8);
            string text = (s > 0.05 ? "+" : "") + s.ToString(Math.Abs(s) < 100 ? "0.0" : "0", CultureInfo.CurrentCulture);
            DrawShrunk(g, text, big, c, r.X, cy + 4, r.Width - 30, centre: true);
            DrawText(g, "m/s", small, Dim, r.X + r.Width / 2 + Math.Min(g.MeasureString(text, big).Width, r.Width - 30) / 2 - 2, cy + 22);
        }
        else
            DrawCentered(g, "-", big, Dim, cx, cy + 4);
    }

    /// <summary>Compass strip, 90° wide, with the heading in a box in the middle.</summary>
    private void HeadingTape(Graphics g, RectangleF r, double? heading, bool dimmed)
    {
        Fill(g, Track, r.X, r.Y, r.Width, r.Height);
        double hdg = heading ?? 0;
        float pxPerDeg = r.Width / 90f;
        GraphicsState saved = g.Save();
        g.SetClip(r);
        for (int deg = (int)Math.Floor(hdg - 50); deg <= hdg + 50; deg++)
        {
            if (deg % 5 != 0) continue;
            float x = r.X + r.Width / 2 + (float)(deg - hdg) * pxPerDeg;
            int d = ((deg % 360) + 360) % 360;
            bool major = d % 30 == 0;
            using (var pen = new Pen(major ? Frame : Line)) g.DrawLine(pen, x, r.Bottom, x, r.Bottom - (major ? 10 : 5));
            if (major)
            {
                string t = d switch
                {
                    0 => Localizer.T("flight.compass.north"),
                    90 => Localizer.T("flight.compass.east"),
                    180 => Localizer.T("flight.compass.south"),
                    270 => Localizer.T("flight.compass.west"),
                    _ => (d / 10).ToString(CultureInfo.InvariantCulture)
                };
                DrawCentered(g, t, chip, d % 90 == 0 ? Accent : Dim, x, r.Y + 3);
            }
        }
        g.Restore(saved);
        string text = heading is null ? "---" : (((int)Math.Round(hdg) % 360 + 360) % 360).ToString("000", CultureInfo.InvariantCulture) + "°";
        float bw = g.MeasureString(text, value).Width + 8;
        Fill(g, Back, r.X + (r.Width - bw) / 2, r.Bottom - 22, bw, 22);
        using (var pen = new Pen(dimmed ? Dim : Accent)) g.DrawRectangle(pen, r.X + (r.Width - bw) / 2, r.Bottom - 22, bw, 22);
        DrawCentered(g, text, value, dimmed ? Dim : Text, r.X + r.Width / 2, r.Bottom - 20);
        using (var frame = new Pen(Frame)) g.DrawRectangle(frame, r.X, r.Y, r.Width, r.Height);
    }

    // ---------------------------------------------------------------- performance

    /// <summary>FPS, CPU (main thread) / render / GPU times, video memory, ping, server FPS. Needs "Game Telemetry
    /// Debug Info" on in the game's options (Comms, FOIP …) or server.game.telemetry.debug.displayinfo=1 in user.cfg; the game sends it once a second.</summary>
    private void DrawPerf(Graphics g, RectangleF box, IReadOnlyDictionary<string, object> v)
    {
        double? fps = Dbl(v, "fps");
        if (fps is { } f && DateTime.UtcNow - fpsTaken >= TimeSpan.FromSeconds(0.9))
        {
            fpsTaken = DateTime.UtcNow;
            fpsHistory.Enqueue(f);
            while (fpsHistory.Count > FpsHistoryLength) fpsHistory.Dequeue();
        }
        PageHeader(g, box, Localizer.T("page.perf.title"), Str(v, "game_mode")?.ToUpperInvariant(), Dim);
        RectangleF body = Body(box);
        if (fps is null)
        {
            Column(g, body, [TextBlock(Localizer.T("perf.no_debug_title"),
                Localizer.T("perf.no_debug_hint"),
                label, Text, 5)]);
            return;
        }

        static Color Rate(double? x, double good, double ok) => x is not { } r ? Dim : r >= good ? Good : r >= ok ? Warn : Bad;
        double? ping = Dbl(v, "ping");
        Color pingColor = ping is not { } p ? Dim : p < 80 ? Good : p < 150 ? Warn : Bad;
        Block top = BigRow(("FPS", Num(v, "fps", "0"), Rate(fps, 50, 30)),
            (Localizer.T("perf.server"), Num(v, "server_fps", "0"), Rate(Dbl(v, "server_fps"), 20, 10)),
            ("PING ms", Num(v, "ping", "0"), pingColor));

        var spark = new Block(
            (g, w) => 44,
            (g, r) => Sparkline(g, r));

        // Which part limits the frame rate: the slowest of main thread, render thread and GPU.
        (string Caption, string Key)[] times = [(Localizer.T("perf.cpu_main"), "cpu_ms"), (Localizer.T("perf.render"), "render_ms"), ("GPU", "gpu_ms")];
        string? limit = times.Where(t => Dbl(v, t.Key) is not null).OrderByDescending(t => Dbl(v, t.Key)).Select(t => t.Caption).FirstOrDefault();
        var timeBars = new Block(
            (g, w) => 14 + (times.Length + 1) * 26,
            (g, r) =>
            {
                string brake = limit is null ? "" : Localizer.F("perf.brake", limit.Split(' ')[0]);
                float bw = limit is null ? 0 : g.MeasureString(brake, small).Width;
                DrawShrunk(g, Localizer.T("perf.frame_times"), small, Dim, r.X, r.Y, r.Width - bw - 4, centre: false);
                if (limit is not null) DrawRight(g, brake, small, Warn, r.Right, r.Y);
                float y = r.Y + 16;
                foreach ((string caption, string key) in times.Append((Localizer.T("perf.frame"), "frame_ms")))
                {
                    MsBar(g, r.X, y, r.Width, caption, Dbl(v, key), caption == limit);
                    y += 26;
                }
            });

        double? used = Dbl(v, "vram_used"), budget = Dbl(v, "vram_budget");
        var vram = new Block(
            (g, w) => used is null ? 0 : 30,
            (g, r) =>
            {
                if (used is not { } u) return;
                double? share = budget is { } b && b > 0 ? u / b : null;
                string text = budget is { } bb ? $"{u / 1024:0.0} / {bb / 1024:0.0} GB" : $"{u / 1024:0.0} GB";
                DrawText(g, "VRAM", small, Dim, r.X, r.Y);
                DrawRight(g, text, small, Text, r.Right, r.Y);
                var frame = new RectangleF(r.X, r.Y + 15, r.Width, 10);
                Fill(g, Track, frame.X, frame.Y, frame.Width, frame.Height);
                if (share is { } s)
                    Fill(g, s > 0.95 ? Bad : s > 0.85 ? Warn : Good, frame.X, frame.Y, frame.Width * (float)Math.Clamp(s, 0, 1), frame.Height);
                using var pen = new Pen(Frame);
                g.DrawRectangle(pen, frame.X, frame.Y, frame.Width, frame.Height);
            });

        var net = new List<(string, Color)>();
        if (Dbl(v, "loss") is { } loss) net.Add((Localizer.F("perf.loss", loss.ToString("0.0", CultureInfo.CurrentCulture)), loss > 1 ? Bad : loss > 0 ? Warn : Dim));
        if (Dbl(v, "net_in") is { } nin) net.Add((Localizer.F("perf.in", $"{nin / 1000:0}"), Dim));
        if (Dbl(v, "net_out") is { } nout) net.Add((Localizer.F("perf.out", $"{nout / 1000:0}"), Dim));
        if (Dbl(v, "server_hitches") is { } hitches) net.Add((Localizer.F("perf.server_hitches", $"{hitches:0}"), hitches > 0 ? Warn : Dim));
        if (Str(v, "shard") is { } shard) net.Add((Localizer.F("perf.shard", shard.ToUpperInvariant()), Dim));

        if (compact)
        {
            // Small screens: FPS, server FPS, what slows it down (CPU or GPU), video memory.
            Block fpsRow = BigRow(("FPS", Num(v, "fps", "0"), Rate(fps, 50, 30)),
                (Localizer.T("perf.server"), Num(v, "server_fps", "0"), Rate(Dbl(v, "server_fps"), 20, 10)));
            (string Caption, string Key)[] two = [("CPU", "cpu_ms"), ("GPU", "gpu_ms")];
            string? slow = two.Where(t => Dbl(v, t.Key) is not null).OrderByDescending(t => Dbl(v, t.Key)).Select(t => t.Caption).FirstOrDefault();
            var cpuGpu = new Block(
                (g, w) => 2 * 26,
                (g, r) =>
                {
                    for (int i = 0; i < two.Length; i++)
                        MsBar(g, r.X, r.Y + i * 26, r.Width, two[i].Caption, Dbl(v, two[i].Key), two[i].Caption == slow);
                });
            TwoColumns(g, body, [fpsRow], [cpuGpu, vram]);
            return;
        }
        TwoColumns(g, body, [top, spark, vram], [timeBars, ChipRow(net)]);
    }

    /// <summary>One frame time: bar to 50 ms with marks at 16.7 ms (60 FPS) and 33.3 ms (30 FPS).</summary>
    private void MsBar(Graphics g, float x, float y, float w, string caption, double? ms, bool slowest)
    {
        DrawText(g, caption, small, slowest ? Warn : Dim, x, y);
        DrawRight(g, ms is { } m ? m.ToString("0.0", CultureInfo.CurrentCulture) + " ms" : "-", small, Text, x + w, y);
        var frame = new RectangleF(x, y + 14, w, 8);
        Fill(g, Track, frame.X, frame.Y, w, frame.Height);
        if (ms is { } t)
            Fill(g, t <= 16.7 ? Good : t <= 33.3 ? Warn : Bad, frame.X, frame.Y, w * (float)Math.Clamp(t / 50, 0, 1), frame.Height);
        foreach (double mark in new[] { 16.7, 33.3 })
        {
            float mx = frame.X + w * (float)(mark / 50);
            using var pen = new Pen(Text);
            g.DrawLine(pen, mx, frame.Y - 2, mx, frame.Bottom + 1);
        }
        using (var pen = new Pen(Frame)) g.DrawRectangle(pen, frame.X, frame.Y, frame.Width, frame.Height);
    }

    /// <summary>FPS over the last two minutes, scaled to the highest value seen (at least 60).</summary>
    private void Sparkline(Graphics g, RectangleF r)
    {
        double[] list = fpsHistory.ToArray();
        string stats = list.Length >= 2 ? Localizer.F("perf.min_max", list.Min().ToString("0", CultureInfo.CurrentCulture), list.Max().ToString("0", CultureInfo.CurrentCulture)) : "";
        float sw = stats.Length > 0 ? g.MeasureString(stats, small).Width : 0;
        DrawShrunk(g, Localizer.T("perf.fps_2min"), small, Dim, r.X, r.Y, r.Width - sw - 4, centre: false);
        if (stats.Length > 0) DrawRight(g, stats, small, Dim, r.Right, r.Y);
        var area = new RectangleF(r.X, r.Y + 14, r.Width, r.Height - 14);
        Fill(g, Track, area.X, area.Y, area.Width, area.Height);
        if (list.Length >= 2)
        {
            double top = Math.Max(60, list.Max());
            float step = area.Width / (FpsHistoryLength - 1);
            float x0 = area.Right - (list.Length - 1) * step;
            PointF[] points = list.Select((f, i) => new PointF(x0 + i * step,
                area.Bottom - (float)(Math.Clamp(f / top, 0, 1)) * (area.Height - 2) - 1)).ToArray();
            float y30 = area.Bottom - (float)(30 / top) * area.Height;
            using (var dash = new Pen(Line) { DashStyle = DashStyle.Dash }) g.DrawLine(dash, area.X, y30, area.Right, y30);
            using var pen = new Pen(Accent, 1.5f);
            g.DrawLines(pen, points);
        }
        using (var frame = new Pen(Frame)) g.DrawRectangle(frame, area.X, area.Y, area.Width, area.Height);
    }

    // ---------------------------------------------------------------- mission

    /// <summary>The tracked contract: title, giver, current objective, objectives done / total, time left.</summary>
    private void DrawMission(Graphics g, RectangleF box, IReadOnlyDictionary<string, object> v)
    {
        long done = v.TryGetValue("mission_done", out object? d) && d is long dl ? dl : 0;
        long total = v.TryGetValue("mission_total", out object? t) && t is long tl ? tl : 0;
        PageHeader(g, box, Localizer.T("page.mission.title"), total > 0 ? $"{done} / {total}" : null, done >= total && total > 0 ? Good : Accent);
        RectangleF body = Body(box);
        string? mission = Str(v, "mission");
        if (mission is null)
        {
            Column(g, body, [TextBlock(Localizer.T("mission.no_contract"),
                Localizer.T("mission.no_contract_hint"), label, Text, 4)]);
            return;
        }

        Block head = TextBlock(Localizer.T("mission.contract") + (Str(v, "mission_giver") is { } giver ? " · " + giver.ToUpperInvariant() : ""),
            mission.ToUpperInvariant(), title, Text, 3);
        Block goal = new(
            (g, w) => 14 + WrapHeight(g, Str(v, "mission_goal") ?? "-", value, w - 12, 5) + 10,
            (g, r) =>
            {
                DrawText(g, Localizer.T("mission.current_objective"), small, Dim, r.X, r.Y);
                Fill(g, Panel, r.X, r.Y + 14, r.Width, r.Height - 14);
                Fill(g, Accent, r.X, r.Y + 14, 3, r.Height - 14);
                Wrap(g, Str(v, "mission_goal") ?? "-", value, Text, new RectangleF(r.X + 9, r.Y + 19, r.Width - 12, r.Height - 19), 5);
            });
        var steps = new Block(
            (g, w) => total > 0 ? 44 : 0,
            (g, r) =>
            {
                if (total <= 0) return;
                string count = Localizer.F("mission.progress_count", done, total);
                float cw = g.MeasureString(count, small).Width;
                DrawShrunk(g, Localizer.T("mission.progress"), small, Dim, r.X, r.Y, r.Width - cw - 4, centre: false);
                DrawRight(g, count, small, Text, r.Right, r.Y);
                int n = (int)Math.Min(total, 20);
                float gap = n > 10 ? 2 : 4, sw = (r.Width - (n - 1) * gap) / n;
                long filled = total <= 20 ? done : (long)Math.Round(done * 20.0 / total);
                for (int i = 0; i < n; i++)
                {
                    float x = r.X + i * (sw + gap);
                    Fill(g, i < filled ? Good : Track, x, r.Y + 16, sw, 20);
                    using var pen = new Pen(i < filled ? Good : Frame);
                    g.DrawRectangle(pen, x, r.Y + 16, sw, 20);
                }
            });
        double? left = Dbl(v, "mission_left");
        Color leftColor = left is not { } l ? Dim : l < 120 ? Bad : l < 600 ? Warn : Text;
        Block time = BigRow((Localizer.T("dash.time_left"), left is null ? Localizer.T("mission.open") : Duration(left), leftColor),
            (Localizer.T("nav.location"), Str(v, "location") ?? "-", Text));
        var extra = new List<(string, Color)>();
        if (Dbl(v, "crimestat") is { } cs && cs > 0) extra.Add((Localizer.F("nav.crimestat", cs.ToString("0", CultureInfo.CurrentCulture)), Bad));
        if (Bool(v, "armistice") == true) extra.Add((Localizer.T("nav.armistice"), Good));

        if (compact)
        {
            // Small screens: what to do now, how far, how long. The contract title in one line.
            Block name = new(
                (g, w) => 22,
                (g, r) => DrawText(g, Fit(g, mission.ToUpperInvariant(), value, r.Width), value, Dim, r.X, r.Y + 2));
            Block now = TextBlock(Localizer.T("mission.current_objective"), Str(v, "mission_goal"), title, Text, 5);
            Block rest = BigRow((Localizer.T("dash.time_left"), left is null ? Localizer.T("mission.open") : Duration(left), leftColor));
            TwoColumns(g, body, [name, now], [steps, rest], 0.55f);
            return;
        }
        TwoColumns(g, body, [head, goal], [steps, time, ChipRow(extra)], 0.55f);
    }
}
