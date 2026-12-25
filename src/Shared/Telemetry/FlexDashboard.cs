using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using TURZX.StarCitizen.Localization;

namespace TURZX.StarCitizen.Bridge;

/// <summary>
/// The Star Citizen screen for any size and shape: tablets from 800 x 600 to 2048 x 1960 in both orientations,
/// later also the large Turzx displays (4.6" 960 x 320, 5.2" 1280 x 720, …). Same look as the ASCT Mini, but the
/// parts arrange themselves for the space: wide = side by side, tall = stacked, and each column is scaled down
/// only as far as needed. Shows the values chosen in "Tablet-Anzeige Auswahl" (Dec 2026).
/// Drawn in logical units where the short side of the picture is 320, then scaled to the real pixels.
/// </summary>
internal sealed partial class FlexDashboard : IDisposable
{
    /// <summary>Both, Ship, Player: the ASCT Mini set. Nav, Flight, Perf, Mission: single pages for SC 5.0 data
    /// (FlexPages.cs).</summary>
    public enum Part { Both, Ship, Player, Nav, Flight, Perf, Mission }

    /// <summary>"both", "ship", "player", "nav", "flight", "perf", "mission" (also German names) to a part.</summary>
    public static Part ParsePart(string? name) => (name ?? "").Trim().ToLowerInvariant() switch
    {
        "ship" or "schiff" => Part.Ship,
        "player" or "spieler" => Part.Player,
        "nav" or "navigator" or "navigation" => Part.Nav,
        "flight" or "flug" or "instruments" => Part.Flight,
        "perf" or "performance" => Part.Perf,
        "mission" or "contract" => Part.Mission,
        _ => Part.Both,
    };

    /// <summary>Localized menu text for each part.</summary>
    public static (Part Part, string Name, string Text)[] PartNames =>
    [
        (Part.Both, "both", Localizer.T("part.both")), (Part.Ship, "ship", Localizer.T("part.ship")),
        (Part.Player, "player", Localizer.T("part.player")), (Part.Nav, "nav", Localizer.T("part.nav")),
        (Part.Flight, "flight", Localizer.T("part.flight")), (Part.Perf, "perf", Localizer.T("part.perf")),
        (Part.Mission, "mission", Localizer.T("part.mission")),
    ];

    private const float Short = 320;      // logical length of the short side
    private const float HeaderH = 30, Pad = 8, Gap = 6;

    private static readonly Color Back = Color.FromArgb(0, 0, 0);
    private static readonly Color Panel = Color.FromArgb(24, 38, 54);
    private static readonly Color Line = Color.FromArgb(70, 112, 140);
    private static readonly Color Frame = Color.FromArgb(110, 160, 190);
    private static readonly Color Track = Color.FromArgb(34, 54, 76);
    private static readonly Color Dim = Color.FromArgb(160, 188, 208);
    private static readonly Color Text = Color.FromArgb(255, 255, 255);
    private static readonly Color ChipText = Color.FromArgb(225, 236, 245);
    private static readonly Color Accent = Color.FromArgb(90, 220, 255);
    private static readonly Color Good = Color.FromArgb(90, 245, 150);
    private static readonly Color Warn = Color.FromArgb(255, 196, 30);
    private static readonly Color Bad = Color.FromArgb(255, 85, 85);

    private readonly ShipImages ships;
    private readonly FontFamily family;
    private readonly Font small, label, value, big, huge, title, chip;
    private Dictionary<string, object>? lastShip;
    private bool compact;

    public FlexDashboard(string? shipsFolder)
    {
        ships = new ShipImages(shipsFolder);
        family = new[] { "Bahnschrift", "Segoe UI", "Arial" }
            .Select(TryFamily).FirstOrDefault(f => f is not null) ?? FontFamily.GenericSansSerif;
        small = new Font(family, 8.5f, FontStyle.Regular, GraphicsUnit.Point);
        chip = new Font(family, 9f, FontStyle.Bold, GraphicsUnit.Point);
        label = new Font(family, 9.5f, FontStyle.Regular, GraphicsUnit.Point);
        value = new Font(family, 12f, FontStyle.Bold, GraphicsUnit.Point);
        big = new Font(family, 20f, FontStyle.Bold, GraphicsUnit.Point);
        huge = new Font(family, 26f, FontStyle.Bold, GraphicsUnit.Point);
        title = new Font(family, 13f, FontStyle.Bold, GraphicsUnit.Point);
    }

    private static FontFamily? TryFamily(string name)
    {
        try { return new FontFamily(name); } catch (ArgumentException) { return null; }
    }

    /// <summary>True while a warning light flashes, so the caller redraws every second (blink).</summary>
    public static bool Flashing(IReadOnlyDictionary<string, object> v) =>
        TelemetryValues.LightNames.Any(n => v.TryGetValue("ann_" + n, out object? o) && o is long s && s is 3 or 5);

    /// <param name="blinkOn">Phase of flashing warning lights (toggle once a second).</param>
    /// <param name="compact">Small screens (3.5" to 5"): the SC 5.0 pages show only the most important values, larger.</param>
    public Bitmap Render(IReadOnlyDictionary<string, object> v, Part part, int width, int height, bool blinkOn = true,
        bool compact = false)
    {
        this.compact = compact;
        width = Math.Max(16, width);
        height = Math.Max(16, height);
        var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        bmp.SetResolution(96, 96);
        using Graphics g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Back);
        float s = Math.Min(width, height) / Short;
        g.ScaleTransform(s, s);
        float w = width / s, h = height / s;

        string state = Str(v, "state") ?? "offline";
        if (state == "ship") lastShip = new Dictionary<string, object>(v, StringComparer.OrdinalIgnoreCase);
        // The performance page also works in the main menu (SC 5.0 streams there too).
        if (part == Part.Perf && v.ContainsKey("fps") && state is "menu" or "ship" or "foot")
        {
            DrawPerf(g, new RectangleF(0, 0, w, h), v);
            return bmp;
        }
        if (state is "offline" or "menu" or "auth" or "stale" or "nopass")
        {
            DrawOffline(g, state, Str(v, "idle_hint"), w, h);
            return bmp;
        }

        // Not in a seat: the ship last flown stays visible, dimmed.
        IReadOnlyDictionary<string, object>? shipValues = state == "ship" ? v : lastShip;
        bool dimmed = state != "ship";
        var all = new RectangleF(0, 0, w, h);
        switch (part)
        {
            case Part.Ship:
                DrawShip(g, all, shipValues, dimmed, blinkOn);
                break;
            case Part.Player:
                DrawPlayer(g, all, v);
                break;
            case Part.Nav:
                DrawNav(g, all, v, shipValues, dimmed);
                break;
            case Part.Flight:
                DrawFlight(g, all, shipValues, dimmed);
                break;
            case Part.Perf:
                DrawPerf(g, all, v);
                break;
            case Part.Mission:
                DrawMission(g, all, v);
                break;
            default:
                if (w >= h * 1.15f)
                {
                    float split = MathF.Round(w * 0.55f);
                    DrawShip(g, new RectangleF(0, 0, split, h), shipValues, dimmed, blinkOn);
                    DrawPlayer(g, new RectangleF(split + 1, 0, w - split - 1, h), v);
                    VLine(g, split, 0, h);
                }
                else
                {
                    float split = MathF.Round(h * 0.62f);
                    DrawShip(g, new RectangleF(0, 0, w, split), shipValues, dimmed, blinkOn);
                    DrawPlayer(g, new RectangleF(0, split + 1, w, h - split - 1), v);
                    HLine(g, split, 0, w);
                }
                break;
        }
        return bmp;
    }

    // ---------------------------------------------------------------- layout

    /// <summary>A part of a column: its height for a given width, and how to draw it into a box.</summary>
    /// <param name="MinWidth">Logical width the block needs to look right: a column is never scaled up so far that it gets narrower.</param>
    private sealed record Block(Func<Graphics, float, float> Height, Action<Graphics, RectangleF> Draw, float MinWidth = 0);

    /// <summary>
    /// Stacks blocks top to bottom in a box. The column is scaled so it fills the box: down when too tall, up (to
    /// 1.8x) when there is room, laid out again each time at the logical width this gives. Space left over goes
    /// into the gaps (up to a limit), the rest centres the column vertically.
    /// </summary>
    private static void Column(Graphics g, RectangleF box, IReadOnlyList<Block> blocks)
    {
        if (blocks.Count == 0 || box.Width < 4 || box.Height < 4) return;
        float Total(float width) => blocks.Sum(b => b.Height(g, width)) + Gap * (blocks.Count - 1);
        // Scaling up makes the logical width smaller: stop where a block would get too narrow (e.g. a wide, low
        // phone screen where a short column would otherwise grow 1.8x and squeeze its text together).
        float minWidth = blocks.Max(b => b.MinWidth);
        float maxF = minWidth > 0 ? Math.Clamp(box.Width / minWidth, 1f, 1.8f) : 1.8f;
        float f = 1;
        for (int i = 0; i < 6; i++)
        {
            float total = Total(box.Width / f);
            if (total <= 0) break;
            float next = Math.Clamp(box.Height / total, 0.35f, maxF);
            if (Math.Abs(next - f) < 0.01f) break;
            // Never let a scaled-up layout overflow: take the smaller step when growing.
            f = next > f ? f + (next - f) * 0.6f : next;
        }
        while (Total(box.Width / f) * f > box.Height + 0.5f && f > 0.35f) f *= 0.97f;
        float lw = box.Width / f, lh = box.Height / f;
        float[] heights = blocks.Select(b => b.Height(g, lw)).ToArray();
        float used = heights.Sum() + Gap * (blocks.Count - 1);
        float extra = Math.Max(0, lh - used);
        float add = blocks.Count > 1 ? Math.Min(extra / (blocks.Count - 1), 18) : 0;
        float gap = Gap + add;
        float top = (extra - add * (blocks.Count - 1)) / 2;

        GraphicsState saved = g.Save();
        g.TranslateTransform(box.X, box.Y);
        g.ScaleTransform(f, f);
        float y = top;
        for (int i = 0; i < blocks.Count; i++)
        {
            blocks[i].Draw(g, new RectangleF(0, y, lw, heights[i]));
            y += heights[i] + gap;
        }
        g.Restore(saved);
    }

    /// <summary>Two blocks side by side (left share of the width), as one block.</summary>
    private static Block Row(Block left, Block right, float share) => new(
        (g, w) => Math.Max(left.Height(g, w * share - Gap / 2), right.Height(g, w * (1 - share) - Gap / 2)),
        (g, r) =>
        {
            float lw = r.Width * share - Gap / 2;
            left.Draw(g, new RectangleF(r.X, r.Y, lw, r.Height));
            right.Draw(g, new RectangleF(r.X + lw + Gap, r.Y, r.Width - lw - Gap, r.Height));
        },
        Math.Max(left.MinWidth > 0 ? left.MinWidth / share + Gap : 0, right.MinWidth > 0 ? right.MinWidth / (1 - share) + Gap : 0));

    // ---------------------------------------------------------------- ship

    private void DrawShip(Graphics g, RectangleF box, IReadOnlyDictionary<string, object>? v, bool dimmed, bool blinkOn)
    {
        // Header: ship name, master mode.
        Fill(g, Panel, box.X, box.Y, box.Width, HeaderH);
        HLine(g, box.Y + HeaderH, box.X, box.Right);
        if (v is null)
        {
            DrawText(g, Localizer.T("dash.no_ship"), title, Dim, box.X + Pad, box.Y + 5);
            DrawCentered(g, Localizer.T("dash.on_foot"), label, Dim, box.X + box.Width / 2, box.Y + box.Height / 2);
            return;
        }
        string mode = Str(v, "mode") ?? (Bool(v, "cruise") == true ? Localizer.T("chip.cruise.long") : "");
        float badge = mode.Length > 0 ? g.MeasureString(mode, label).Width + 14 : 0;
        string name = Dashboard.ShipName(Str(v, "ship") ?? Str(v, "ship_class") ?? Localizer.T("dash.ship_fallback")).ToUpperInvariant();
        DrawText(g, Fit(g, name, title, box.Width - 2 * Pad - badge), title, dimmed ? Dim : Text, box.X + Pad, box.Y + 5);
        if (mode.Length > 0) Badge(g, mode, box.Right - Pad, box.Y + 7, mode == "SCM" ? Warn : Accent);

        var body = RectangleF.FromLTRB(box.X + Pad, box.Y + HeaderH + Pad, box.Right - Pad, box.Bottom - Pad);
        Block ring = RingBlock(v, dimmed);
        Block instruments = InstrumentBlock(v, dimmed);
        Block bars = BarBlock(v, dimmed);
        Block chips = ChipBlock(v, dimmed);
        Block lamps = LampBlock(v, dimmed, blinkOn);
        Block maker = MakerBlock(v);

        float ratio = body.Width / Math.Max(1, body.Height);
        if (ratio >= 1.9f)
        {
            // Very wide (e.g. 4.6" Turzx 960 x 320): ring | instruments | bars, chips, lamps.
            float c1 = body.Width * 0.27f, c2 = body.Width * 0.25f;
            Column(g, new RectangleF(body.X, body.Y, c1 - Gap, body.Height), [ring]);
            Column(g, new RectangleF(body.X + c1, body.Y, c2 - Gap, body.Height), [instruments]);
            Column(g, new RectangleF(body.X + c1 + c2, body.Y, body.Width - c1 - c2, body.Height), [bars, chips, lamps, maker]);
        }
        else if (ratio >= 1.05f)
        {
            // Landscape: ring and instruments left, the rest right.
            float c1 = body.Width * 0.5f;
            Column(g, new RectangleF(body.X, body.Y, c1 - Gap, body.Height), [Row(ring, instruments, 0.55f), bars]);
            Column(g, new RectangleF(body.X + c1 + Gap, body.Y, body.Width - c1 - Gap, body.Height), [chips, lamps, maker]);
        }
        else
            // Portrait: ring beside the instruments, then bars, chips, lamps.
            Column(g, body, [Row(ring, instruments, 0.55f), bars, chips, lamps, maker]);
    }

    private Block RingBlock(IReadOnlyDictionary<string, object> v, bool dimmed) => new(
        (g, w) => Math.Min(w, 190),
        (g, r) =>
        {
            float d = Math.Min(r.Width, r.Height) - 6;
            var circle = new RectangleF(r.X + (r.Width - d) / 2, r.Y + 3, d, d);
            ShieldRing.Draw(g, circle, v, dimmed);
            RectangleF inner = RectangleF.Inflate(circle, -d * 0.17f, -d * 0.17f);
            ships.Draw(g, Rectangle.Round(inner), v, dimmed ? Dim : Accent, dimmed);
            if (dimmed) DrawCentered(g, Localizer.T("dash.not_on_board"), small, Dim, circle.X + d / 2, circle.Bottom - 14);
        });

    private Block InstrumentBlock(IReadOnlyDictionary<string, object> v, bool dimmed) => new(
        (g, w) => 50 + 3 * 42,
        (g, r) =>
        {
            Reading(g, r.X, r.Y, r.Width, Localizer.T("dash.speed"), Num(v, "speed", "0"), "m/s", dimmed, huge);
            Reading(g, r.X, r.Y + 50, r.Width, Localizer.T("dash.alt"), Distance(v, "radar_alt") ?? Distance(v, "alt") ?? "-", "", dimmed, value);
            Reading(g, r.X, r.Y + 92, r.Width, Localizer.T("dash.hdg"), Num(v, "heading", "000"), "°", dimmed, value);
            Reading(g, r.X, r.Y + 134, r.Width, "G", Num(v, "g", "0.0"), "", dimmed, value);
        });

    private Block BarBlock(IReadOnlyDictionary<string, object> v, bool dimmed)
    {
        (string Caption, string Key)[] list = [("H2", "h2"), ("QT", "qt"), (Localizer.T("dash.shield"), "shield"), (Localizer.T("dash.hull"), "hull")];
        return Bars(list, v, dimmed);
    }

    private Block Bars((string Caption, string Key)[] list, IReadOnlyDictionary<string, object> v, bool dimmed) => new(
        (g, w) => (w >= 230 ? (list.Length + 1) / 2 : list.Length) * 32 - 4,
        (g, r) =>
        {
            int cols = r.Width >= 230 ? 2 : 1;
            float cw = (r.Width - (cols - 1) * 10) / cols;
            for (int i = 0; i < list.Length; i++)
                HBar(g, r.X + i % cols * (cw + 10), r.Y + i / cols * 32, cw, list[i].Caption, Frac(v, list[i].Key), dimmed);
        });

    /// <summary>Status chips in the order of the selection list; the counter-measures and the G limit as numbers.</summary>
    private Block ChipBlock(IReadOnlyDictionary<string, object> v, bool dimmed)
    {
        string? gear = Str(v, "gear");
        var chips = new List<(string Text, Color Color)>
        {
            (Localizer.F("chip.gear_status", gear is null ? "-" : Dashboard.LabelValue("state", gear)), gear == "DOWN" ? Good : gear == "MOVING" ? Warn : Dim),
            (Localizer.T("chip.light.long"), Bool(v, "lights") == true ? Accent : Dim),
        };
        if (Str(v, "doors") is { } doors)
            chips.Add((Localizer.T(doors == "OPENED" ? "chip.door_open" : "chip.door_closed"), doors == "OPENED" ? Warn : Dim));
        chips.Add((Localizer.T(Bool(v, "coupled") == false ? "chip.decoupled.flex" : "chip.coupled.flex"), Bool(v, "coupled") == false ? Warn : Dim));
        chips.Add((Localizer.T("chip.cruise.long"), Bool(v, "cruise") == true ? Accent : Dim));
        chips.Add((Localizer.T("chip.limiter"), Bool(v, "limiter") == true ? Accent : Dim));
        chips.Add((Localizer.T("chip.grav_comp"), Bool(v, "gcomp") == true ? Accent : Dim));
        if (Str(v, "transform") is { } t && t != "-")
            chips.Add((Localizer.F("chip.transform", Dashboard.LabelValue("state", t)), t == "DOWN" ? Accent : t == "MOVING" ? Warn : Dim));
        chips.Add((Localizer.T("chip.night_vis"), Bool(v, "nightvision") == true ? Accent : Dim));
        chips.Add((Localizer.T("chip.gimbal_lock"), Bool(v, "gimbals") == true ? Accent : Dim));
        chips.Add((Localizer.T("chip.stagger"), Bool(v, "staggered") == true ? Accent : Dim));
        chips.Add((Localizer.F("chip.cm.long", $"{Num(v, "decoys", "0")}/{Num(v, "noise", "0")}"), Dim));
        if (v.ContainsKey("g_max")) chips.Add((Localizer.F("chip.gl_limit", Num(v, "g_max", "0.0")), Dim));

        return new Block(
            (g, w) => FlowChips(g, chips, new RectangleF(0, 0, w, 1000), dimmed, draw: false),
            (g, r) => FlowChips(g, chips, r, dimmed, draw: true));
    }

    private float FlowChips(Graphics g, List<(string Text, Color Color)> chips, RectangleF r, bool dimmed, bool draw)
    {
        const float h = 20, gapX = 4, gapY = 5;
        float x = r.X, y = r.Y;
        foreach ((string full, Color color) in chips)
        {
            // A chip wider than the whole row (long place names) is shortened.
            string text = g.MeasureString(full, chip).Width + 5 > r.Width ? Fit(g, full, chip, r.Width - 6) : full;
            float w = MathF.Ceiling(g.MeasureString(text, chip).Width) + 5;
            if (x > r.X && x + w > r.Right) { x = r.X; y += h + gapY; }
            if (draw) Chip(g, x, y, w, h, text, color, dimmed);
            x += w + gapX;
        }
        return y + h - r.Y;
    }

    /// <summary>The ten cockpit warning lights: off dark, minor amber, major red; flashing ones blink.</summary>
    private Block LampBlock(IReadOnlyDictionary<string, object> v, bool dimmed, bool blinkOn) => new(
        (g, w) => w >= 330 ? 22 : 22 * 2 + 4,
        (g, r) =>
        {
            string[] names = TelemetryValues.LightNames;
            int cols = r.Width >= 330 ? names.Length : (names.Length + 1) / 2;
            float lw = (r.Width - (cols - 1) * 4) / cols;
            // One text size for all lights: the widest name decides.
            float widest = names.Max(n => g.MeasureString(n, chip).Width);
            float k = widest > lw - 4 ? Math.Max(0.4f, (lw - 4) / widest) : 1;
            for (int i = 0; i < names.Length; i++)
            {
                long state = v.TryGetValue("ann_" + names[i], out object? o) && o is long l ? l : 0;
                bool lit = !dimmed && state >= 3 && (state is 4 or 6 || blinkOn);
                Color c = state >= 5 ? Bad : Warn;
                float x = r.X + i % cols * (lw + 4), y = r.Y + i / cols * 26;
                Fill(g, lit ? c : Panel, x, y, lw, 22);
                using (var pen = new Pen(lit ? c : Line)) g.DrawRectangle(pen, x, y, lw, 22);
                float tw = g.MeasureString(names[i], chip).Width * k;
                GraphicsState saved = g.Save();
                g.TranslateTransform(x + (lw - tw) / 2, y + 4 + (1 - k) * 7);
                g.ScaleTransform(k, k);
                DrawText(g, names[i], chip, lit ? Back : dimmed ? Line : Dim, 0, 0);
                g.Restore(saved);
            }
        });

    private Block MakerBlock(IReadOnlyDictionary<string, object> v) => new(
        (g, w) => Str(v, "maker") is null ? 0 : 14,
        (g, r) =>
        {
            if (Str(v, "maker") is { } maker)
                DrawText(g, Fit(g, maker.ToUpperInvariant(), small, r.Width), small, Dim, r.X, r.Y);
        });

    // ---------------------------------------------------------------- player

    private void DrawPlayer(Graphics g, RectangleF box, IReadOnlyDictionary<string, object> v)
    {
        Fill(g, Panel, box.X, box.Y, box.Width, HeaderH);
        HLine(g, box.Y + HeaderH, box.X, box.Right);
        string who = Dashboard.Who(v);
        DrawText(g, Fit(g, who.Length > 0 ? who : Localizer.T("dash.pilot"), value, box.Width - 2 * Pad), value, Text, box.X + Pad, box.Y + 6);

        var body = RectangleF.FromLTRB(box.X + Pad, box.Y + HeaderH + Pad, box.Right - Pad, box.Bottom - Pad);
        var uec = new Block(
            (g, w) => v.ContainsKey("uec") ? 24 : 0,
            (g, r) =>
            {
                if (v.TryGetValue("uec", out object? o) && o is long credits)
                {
                    DrawText(g, "aUEC", small, Dim, r.X, r.Y + 4);
                    DrawRight(g, credits.ToString("N0", CultureInfo.CurrentCulture), value, Warn, r.Right, r.Y + 2);
                }
            });
        Block bars = Bars([(Localizer.T("dash.health"), "hp"), ("O2", "o2"), (Localizer.T("dash.food"), "food"), (Localizer.T("dash.water"), "water")], v, false);
        var big3 = new Block(
            (g, w) => 50,
            (g, r) =>
            {
                float cw = r.Width / 3;
                string temp = v.TryGetValue("ext_temp", out object? t) && t is double d ? d.ToString("0", CultureInfo.CurrentCulture) + "°" : "-";
                bool? air = Bool(v, "air");
                Big(g, r.X, r.Y, cw - 6, Localizer.T("dash.temp"), temp, Text);
                Big(g, r.X + cw, r.Y, cw - 6, Localizer.T("dash.pulse"), Num(v, "heart", "0"), Text);
                Big(g, r.X + 2 * cw, r.Y, cw, Localizer.T("dash.air"), air is null ? "-" : air.Value ? Localizer.T("dash.ok") : Localizer.T("dash.none"), air == false ? Bad : Good);
            }, MinWidth: 240);
        string? ev = Str(v, "event");
        var banner = new Block(
            (g, w) => ev is null ? 0 : 30,
            (g, r) =>
            {
                if (ev is null) return;
                Color c = ev is "DEAD" or "DOWNED" ? Bad : Warn;
                using (var pen = new Pen(c, 2f)) g.DrawRectangle(pen, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
                DrawShrunk(g, Dashboard.LabelValue("event", ev), value, c, r.X + 4, r.Y + 6, r.Width - 8, centre: true);
            }, MinWidth: ev is null ? 0 : 160);

        if (body.Width / Math.Max(1, body.Height) >= 1.9f)
        {
            float c1 = body.Width * 0.55f;
            Column(g, new RectangleF(body.X, body.Y, c1 - Gap, body.Height), [uec, bars]);
            Column(g, new RectangleF(body.X + c1 + Gap, body.Y, body.Width - c1 - Gap, body.Height), [big3, banner]);
        }
        else
            Column(g, body, [uec, bars, big3, banner]);
    }

    // ---------------------------------------------------------------- offline

    private void DrawOffline(Graphics g, string state, string? hint, float width, float height)
    {
        float cx = width / 2, cy = height / 2;
        using (var pen = new Pen(Frame, 2f)) g.DrawEllipse(pen, cx - 80, cy - 80, 160, 160);
        DrawCentered(g, "STAR CITIZEN", title, Text, cx, cy - 16);
        DrawCentered(g, Localizer.T("dash.state." + (state is "menu" or "auth" or "stale" or "nopass" ? state : "offline")),
            label, state is "auth" or "stale" or "nopass" ? Warn : Accent, cx, cy + 8);
        if (hint is not null) DrawCentered(g, hint, label, Warn, cx, Math.Min(cy + 100, height - 24));
    }

    // ---------------------------------------------------------------- building blocks

    private void Reading(Graphics g, float x, float y, float width, string caption, string text, string unit, bool dimmed, Font f)
    {
        DrawText(g, caption, small, Dim, x, y);
        float unitW = unit.Length > 0 ? g.MeasureString(unit, small).Width : 0;
        // Too narrow: the number gets smaller, never cut.
        SizeF size = g.MeasureString(text, f);
        float k = size.Width > width - unitW && size.Width > 0 ? Math.Max(0.4f, (width - unitW) / size.Width) : 1;
        DrawShrunk(g, text, f, dimmed ? Dim : Text, x, y + 12, width - unitW, centre: false);
        if (unit.Length > 0)
            DrawText(g, unit, small, Dim, x + size.Width * k - 4, unit == "°" ? y + 12 : y + 12 + size.Height * k - 18);
    }

    private void Big(Graphics g, float x, float y, float width, string caption, string text, Color color)
    {
        DrawShrunk(g, caption, small, Dim, x, y, width, centre: false);
        DrawShrunk(g, text, big, color, x, y + 12, width, centre: false);
    }

    /// <summary>Text that is too wide is drawn smaller (never cut): numbers and short words must stay whole.</summary>
    private static void DrawShrunk(Graphics g, string s, Font f, Color c, float x, float y, float width, bool centre)
    {
        float w = g.MeasureString(s, f).Width;
        float k = w > width && w > 0 ? Math.Max(0.4f, width / w) : 1;
        float left = centre ? x + (width - w * k) / 2 : x;
        GraphicsState saved = g.Save();
        g.TranslateTransform(left, y);
        g.ScaleTransform(k, k);
        DrawText(g, s, f, c, 0, 0);
        g.Restore(saved);
    }

    private void HBar(Graphics g, float x, float y, float w, string caption, double? fraction, bool dimmed)
    {
        DrawText(g, caption, small, Dim, x, y);
        DrawRight(g, Percent(fraction), small, dimmed ? Dim : Text, x + w, y);
        var frame = new RectangleF(x, y + 15, w, 10);
        Fill(g, Track, frame.X, frame.Y, w, frame.Height);
        if (fraction is { } f)
            Fill(g, dimmed ? Dim : LevelColor(f), x, frame.Y, MathF.Round(w * (float)Math.Clamp(f, 0, 1)), frame.Height);
        using var pen = new Pen(Frame);
        g.DrawRectangle(pen, frame.X, frame.Y, frame.Width, frame.Height);
    }

    private void Chip(Graphics g, float x, float y, float w, float h, string text, Color color, bool dimmed)
    {
        bool active = !dimmed && color != Dim;
        Fill(g, active ? color : dimmed ? Back : Panel, x, y, w, h);
        using (var pen = new Pen(active ? color : dimmed ? Line : Frame)) g.DrawRectangle(pen, x, y, w, h);
        DrawText(g, text, chip, active ? Back : dimmed ? Dim : ChipText, x + 2.5f, y + 3);
    }

    private void Badge(Graphics g, string text, float right, float y, Color color)
    {
        float w = MathF.Ceiling(g.MeasureString(text, label).Width) + 8;
        Fill(g, color, right - w, y, w, 17);
        DrawText(g, text, label, Back, right - w + 4, y + 1);
    }

    private static Color LevelColor(double f) => f < 0.25 ? Bad : f < 0.5 ? Warn : Good;

    private static void Fill(Graphics g, Color c, float x, float y, float w, float h)
    {
        if (w <= 0 || h <= 0) return;
        using var brush = new SolidBrush(c);
        g.FillRectangle(brush, x, y, w, h);
    }

    private static void HLine(Graphics g, float y, float x0, float x1)
    {
        using var pen = new Pen(Line);
        g.DrawLine(pen, x0, y, x1, y);
    }

    private static void VLine(Graphics g, float x, float y0, float y1)
    {
        using var pen = new Pen(Line);
        g.DrawLine(pen, x, y0, x, y1);
    }

    private static void DrawText(Graphics g, string s, Font f, Color c, float x, float y)
    {
        using var brush = new SolidBrush(c);
        g.DrawString(s, f, brush, x, y);
    }

    private static void DrawRight(Graphics g, string s, Font f, Color c, float right, float y) =>
        DrawText(g, s, f, c, right - g.MeasureString(s, f).Width, y);

    private static void DrawCentered(Graphics g, string s, Font f, Color c, float centre, float y) =>
        DrawText(g, s, f, c, centre - g.MeasureString(s, f).Width / 2, y);

    private static string Fit(Graphics g, string s, Font f, float width)
    {
        if (width <= 4) return "";
        if (g.MeasureString(s, f).Width <= width) return s;
        while (s.Length > 1 && g.MeasureString(s + "…", f).Width > width) s = s[..^1];
        return s.TrimEnd() + "…";
    }

    // ---------------------------------------------------------------- values

    private static string? Str(IReadOnlyDictionary<string, object> v, string key) =>
        v.TryGetValue(key, out object? o) && o is string s && s.Length > 0 ? s : null;

    private static bool? Bool(IReadOnlyDictionary<string, object> v, string key) =>
        v.TryGetValue(key, out object? o) && o is bool b ? b : null;

    private static string Num(IReadOnlyDictionary<string, object> v, string key, string format) =>
        v.TryGetValue(key, out object? o) ? o switch
        {
            double d => d.ToString(format, CultureInfo.CurrentCulture),
            long l => l.ToString(format, CultureInfo.CurrentCulture),
            _ => "-",
        } : "-";

    private static double? Frac(IReadOnlyDictionary<string, object> v, string key)
    {
        if (!v.TryGetValue(key, out object? o) || o is not double d || double.IsNaN(d)) return null;
        return Math.Clamp(d > 1.5 ? d / 100 : d, 0, 1);
    }

    private static string Percent(double? f) => f is { } x ? Math.Round(x * 100).ToString("0", CultureInfo.CurrentCulture) + "%" : "-";

    private static string? Distance(IReadOnlyDictionary<string, object> v, string key)
    {
        if (!v.TryGetValue(key, out object? o) || o is not double m) return null;
        return Math.Abs(m) >= 10000 ? (m / 1000).ToString("0", CultureInfo.CurrentCulture) + " km"
             : m.ToString("0", CultureInfo.CurrentCulture) + " m";
    }

    public void Dispose()
    {
        ships.Dispose();
        small.Dispose(); label.Dispose(); value.Dispose(); big.Dispose(); huge.Dispose(); title.Dispose(); chip.Dispose();
    }
}
