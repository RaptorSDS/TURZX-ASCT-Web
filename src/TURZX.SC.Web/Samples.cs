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
        ["mode"] = "SCM", ["lights"] = true, ["doors"] = "CLOSED", ["hull"] = 0.96, ["shield"] = 0.82,
        ["speed"] = 215.0, ["alt"] = 1830.0, ["heading"] = 87.0, ["g"] = 2.4, ["g_max"] = 9.5,
        ["h2"] = 0.71, ["qt"] = 0.45, ["gear"] = "UP", ["coupled"] = true, ["cruise"] = false, ["limiter"] = true,
        ["gcomp"] = true, ["nightvision"] = false, ["gimbals"] = true, ["staggered"] = false, ["decoys"] = 8L, ["noise"] = 4L,
        ["ann_PWR"] = 1L, ["ann_WPN"] = 4L, ["ann_THR"] = 1L, ["ann_SHLD"] = 1L, ["ann_COOL"] = 1L, ["ann_QDRV"] = 1L,
        ["ann_RADR"] = 1L, ["ann_PROX"] = 1L, ["ann_HIT"] = 6L, ["ann_MISL"] = 1L,
        ["loco"] = "SEAT", ["role"] = "PILOT", ["uec"] = 1284500L, ["hp"] = 0.92, ["o2"] = 1.0, ["food"] = 0.64, ["water"] = 0.38,
        ["heart"] = 84.0, ["ext_temp"] = -12.0, ["air"] = false, ["event"] = "ENTER SEAT",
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
