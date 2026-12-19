using System.Drawing.Imaging;
using TURZX.StarCitizen.Bridge;

namespace TURZX.StarCitizen.Web;

/// <summary>
/// --render-samples &lt;folder&gt;: draws the screen with made-up values in typical tablet and display sizes
/// (for the README and to check the layout without the game).
/// </summary>
internal static class Samples
{
    internal static readonly (string Name, int W, int H)[] Sizes =
    [
        ("tablet-5-quer", 800, 600), ("tablet-5-hoch", 600, 800),
        ("tablet-10-quer", 1920, 1200), ("tablet-10-hoch", 1200, 1920),
        ("tablet-14", 2048, 1960),
        ("turzx-4.6", 960, 320), ("turzx-5.2", 1280, 720),
        ("turzx-4.6-hoch", 320, 960), ("turzx-5.2-hoch", 720, 1280),
        // 5" phone 720 x 1280 in the browser: address bar and Android keys take part of the screen.
        ("handy-hoch-browser", 720, 1056), ("handy-quer-browser", 1184, 544), ("handy-quer-vollbild", 1280, 720),
    ];

    internal static Dictionary<string, object> Values() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["state"] = "ship", ["ship"] = "AEGS_Gladius_1234567890", ["ship_class"] = "AEGS_Gladius", ["maker"] = "Aegis Dynamics",
        ["mode"] = "SCM", ["lights"] = true, ["doors"] = "CLOSED", ["hull"] = 0.96, ["shield"] = 0.82, ["shield_faces"] = 4L, ["shield_front"] = 0.95, ["shield_back"] = 0.9, ["shield_left"] = 0.55, ["shield_right"] = 0.2,
        ["speed"] = 215.0, ["alt"] = 1830.0, ["heading"] = 87.0, ["g"] = 2.4, ["g_max"] = 9.5,
        ["h2"] = 0.71, ["qt"] = 0.45, ["gear"] = "UP", ["coupled"] = true, ["cruise"] = false, ["limiter"] = true,
        ["gcomp"] = true, ["nightvision"] = false, ["gimbals"] = true, ["staggered"] = false, ["decoys"] = 8L, ["noise"] = 4L,
        ["ann_PWR"] = 1L, ["ann_WPN"] = 4L, ["ann_THR"] = 1L, ["ann_SHLD"] = 1L, ["ann_COOL"] = 1L, ["ann_QDRV"] = 1L,
        ["ann_RADR"] = 1L, ["ann_PROX"] = 1L, ["ann_HIT"] = 6L, ["ann_MISL"] = 1L,
        ["loco"] = "SEAT", ["role"] = "PILOT", ["uec"] = 1284500L, ["hp"] = 0.92, ["o2"] = 1.0, ["food"] = 0.64, ["water"] = 0.38,
        ["heart"] = 84.0, ["ext_temp"] = -12.0, ["air"] = false, ["event"] = "ENTER SEAT",
        // SC 5.0 (PTU Dec 2026): navigator, flight, performance, mission.
        ["radar_alt"] = 640.0, ["vsi"] = -18.5, ["density"] = 0.82, ["landed"] = false,
        ["location"] = "Orison", ["location_area"] = "Crusader", ["location_path"] = "Stanton › Crusader › Orison",
        ["jurisdiction"] = "Crusader Industries", ["armistice"] = false, ["crimestat"] = 0L, ["op_mode"] = "FLIGHT",
        ["qt_state"] = "TRAVEL", ["qt_spool"] = 1.0, ["qt_calib"] = 1.0, ["qt_dest"] = "Port Tressler",
        ["qt_eta"] = 134.0, ["qt_dist"] = 3.46e9, ["qt_progress"] = 0.62,
        ["mission"] = "Bounty: Wanted Criminal (Moderate Risk)", ["mission_giver"] = "Bounty Hunters Guild",
        ["mission_goal"] = "Eliminate the target near Daymar and collect the bounty", ["mission_done"] = 2L,
        ["mission_total"] = 4L, ["mission_left"] = 2790.0,
        ["game_state"] = "INGAME", ["game_mode"] = "PU", ["fps"] = 58.4, ["frame_ms"] = 17.1, ["cpu_ms"] = 15.2,
        ["render_ms"] = 11.8, ["gpu_ms"] = 16.4, ["vram_used"] = 9420L, ["vram_budget"] = 11800L, ["vram"] = 0.8,
        ["ping"] = 42.0, ["loss"] = 0.0, ["net_in"] = 412000L, ["net_out"] = 96000L, ["server_fps"] = 12.0,
        ["server_hitches"] = 3L, ["shard"] = "EU-1-12",
    };

    internal static int Render(string folder)
    {
        Directory.CreateDirectory(folder);
        using var dashboard = new FlexDashboard(Path.Combine(AppContext.BaseDirectory, "ships"));
        Dictionary<string, object> values = Values();
        foreach ((string name, int w, int h) in Sizes)
            foreach (FlexDashboard.Part part in Enum.GetValues<FlexDashboard.Part>())
            {
                using var bmp = dashboard.Render(values, part, w, h);
                string file = Path.Combine(folder, $"{name}-{part.ToString().ToLowerInvariant()}.png");
                bmp.Save(file, ImageFormat.Png);
                Console.WriteLine(file);
            }
        return 0;
    }
}
