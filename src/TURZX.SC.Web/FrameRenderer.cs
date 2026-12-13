using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TURZX.StarCitizen.Bridge;
using TURZX.StarCitizen.Bridge.Telemetry;
using TURZX.StarCitizen.Mini;

namespace TURZX.StarCitizen.Web;

/// <summary>
/// Once a second: telemetry → values → the Star Citizen screen (<see cref="FlexDashboard"/>), drawn for every view
/// and exact pixel size a tablet asked for in the last few seconds, kept as PNG. The layout follows the size
/// (wide = side by side, tall = stacked), so every tablet gets a sharp picture that fills its screen.
/// Nothing is drawn while no tablet watches, and nothing again while the values stay the same.
/// </summary>
internal sealed class FrameRenderer : IFrameSource
{
    private static readonly TimeSpan Wanted = TimeSpan.FromSeconds(5);
    private const int MaxSizes = 12;

    private readonly LiveState live;
    private readonly bool stars;
    private readonly ConcurrentDictionary<(View View, int W, int H), DateTime> requested = new();
    private readonly ConcurrentDictionary<(View View, int W, int H), (byte[] Png, string ETag)> frames = new();
    private string lastLook = "";

    internal string State { get; private set; } = "offline";
    internal string? Ship { get; private set; }

    internal FrameRenderer(LiveState live, bool stars)
    {
        this.live = live;
        this.stars = stars;
    }

    public (byte[] Png, string ETag)? Get(View view, int width, int height)
    {
        var key = (view, width, height);
        if (!requested.ContainsKey(key) && requested.Count >= MaxSizes)
            return null;   // a tablet changing size all the time: the old sizes expire after a few seconds
        requested[key] = DateTime.UtcNow;
        return frames.TryGetValue(key, out var f) ? f : null;
    }

    internal async Task RunAsync(string shipsFolder, CancellationToken ct)
    {
        using var dashboard = new FlexDashboard(shipsFolder);
        var starField = new StarField();
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        DateTime nextTick = DateTime.MinValue;
        bool blink = true;
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            DateTime now = DateTime.UtcNow;
            // A new size or view is drawn at once, everything else once a second.
            bool missing = requested.Keys.Any(k => !frames.ContainsKey(k));
            if (now < nextTick && !missing) continue;
            bool fullTick = now >= nextTick;
            if (fullTick) { nextTick = now + TimeSpan.FromSeconds(1); blink = !blink; }
            try
            {
                (TelemetryStreamResponse? frame, string state, string? lastEvent) = live.Snapshot();
                Dictionary<string, object> values = TelemetryValues.From(frame, state, lastEvent);
                State = state;
                Ship = values.TryGetValue("ship", out object? s) ? s as string : null;
                bool starsOn = (fullTick ? starField.Tick(state, now) : false) && stars;

                foreach (var key in requested.Keys)
                    if (now - requested[key] > Wanted) { requested.TryRemove(key, out _); frames.TryRemove(key, out _); }

                // Same values (and no blinking light, no stars) = same picture: nothing to draw.
                bool flashing = FlexDashboard.Flashing(values);
                string look = Look(values, flashing ? blink.ToString() : "", starsOn ? now.Ticks.ToString() : "");
                bool changed = look != lastLook;
                lastLook = look;
                foreach (var key in requested.Keys.ToArray())
                {
                    if (!changed && frames.ContainsKey(key)) continue;
                    FlexDashboard.Part part = key.View switch { View.Ship => FlexDashboard.Part.Ship, View.Player => FlexDashboard.Part.Player, _ => FlexDashboard.Part.Both };
                    using Bitmap bmp = dashboard.Render(values, part, key.W, key.H, blink || !flashing);
                    if (starsOn) starField.Draw(bmp, now, Math.Min(key.W, key.H) / 320f);
                    frames[key] = (Png(bmp), $"\"{look[..16]}-{key.View}-{key.W}x{key.H}\"");
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or ExternalException)
            {
                // A bad value or GDI hiccup: skip this round.
            }
        }
    }

    private static string Look(Dictionary<string, object> values, string blink, string stars)
    {
        var text = new StringBuilder(blink).Append('|').Append(stars);
        foreach (var kv in values.OrderBy(k => k.Key, StringComparer.Ordinal))
            text.Append('|').Append(kv.Key).Append('=').Append(Convert.ToString(kv.Value, CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static byte[] Png(Bitmap bmp)
    {
        using var memory = new MemoryStream();
        bmp.Save(memory, ImageFormat.Png);
        return memory.ToArray();
    }
}
