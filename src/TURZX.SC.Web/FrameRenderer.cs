using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TURZX.StarCitizen.Bridge;
using TURZX.StarCitizen.Bridge.Telemetry;
using TURZX.StarCitizen.Mini;

namespace TURZX.StarCitizen.Web;

/// <summary>
/// Once a second: telemetry → values → the SC Mini screen, drawn in every size, orientation and view a tablet
/// asked for in the last few seconds (sharp, not stretched), kept as PNG. Nothing is drawn while no tablet watches.
/// Views: "both" = the SC Mini screen; "ship" = only the ship part (upper 320 x 320 of the portrait screen);
/// "player" = only the pilot part (right half 240 x 320 of the landscape screen). Offline or in the menu every
/// view shows the whole offline screen.
/// </summary>
internal sealed class FrameRenderer : IFrameSource
{
    private static readonly TimeSpan Wanted = TimeSpan.FromSeconds(5);

    private readonly LiveState live;
    private readonly bool stars;
    private readonly ConcurrentDictionary<(View View, bool Wide, float Scale), DateTime> requested = new();
    private readonly ConcurrentDictionary<(View View, bool Wide, float Scale), (byte[] Png, string ETag)> frames = new();
    private readonly Dictionary<bool, string> lastLook = [];
    private string lastState = "";

    internal string State { get; private set; } = "offline";
    internal string? Ship { get; private set; }

    internal FrameRenderer(LiveState live, bool stars)
    {
        this.live = live;
        this.stars = stars;
    }

    public (byte[] Png, string ETag)? Get(View view, bool wide, float scale)
    {
        var key = (view, wide, scale);
        requested[key] = DateTime.UtcNow;
        return frames.TryGetValue(key, out var f) ? f : null;
    }

    /// <summary>The part of a rendered screen that a view shows (in 1x pixels), or null for the whole screen.</summary>
    private static Rectangle? Part(View view, string state) => state is "offline" or "menu" ? null : view switch
    {
        View.Ship => new Rectangle(0, 0, Dashboard.Width, 320),
        View.Player => new Rectangle(Dashboard.Half, 0, Dashboard.WideWidth - Dashboard.Half, Dashboard.WideHeight),
        _ => null
    };

    /// <summary>Which orientation of the screen a view is cut from.</summary>
    private static bool Source(View view, bool wide, string state) => state is "offline" or "menu" ? wide : view switch
    {
        View.Ship => false,
        View.Player => true,
        _ => wide
    };

    internal async Task RunAsync(string shipsFolder, CancellationToken ct)
    {
        using var dashboard = new Dashboard(shipsFolder);
        var starField = new StarField();
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        DateTime nextTick = DateTime.MinValue;
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
        {
            DateTime now = DateTime.UtcNow;
            // A new size or orientation is drawn at once, everything else once a second.
            bool missing = requested.Keys.Any(k => !frames.ContainsKey(k));
            if (now < nextTick && !missing) continue;
            bool fullTick = now >= nextTick;
            if (fullTick) nextTick = now + TimeSpan.FromSeconds(1);
            try
            {
                (TelemetryStreamResponse? frame, string state, string? lastEvent) = live.Snapshot();
                Dictionary<string, object> values = TelemetryValues.From(frame, state, lastEvent);
                State = state;
                Ship = values.TryGetValue("ship", out object? s) ? s as string : null;
                bool starsOn = (fullTick ? starField.Tick(state, now) : false) && stars;

                foreach (var key in requested.Keys)
                    if (now - requested[key] > Wanted) { requested.TryRemove(key, out _); frames.TryRemove(key, out _); }

                // A change of game state changes which part a view shows: draw everything again.
                bool stateChanged = state != lastState;
                lastState = state;
                var wanted = requested.Keys.Select(k => (Key: k, Wide: Source(k.View, k.Wide, state))).ToArray();
                foreach (bool wide in wanted.Select(k => k.Wide).Distinct().ToArray())
                {
                    // Draw small first: only when the screen really changed are the big pictures drawn again.
                    using Bitmap small = dashboard.Render(values, wide, 1f);
                    if (starsOn) starField.Draw(small, now, 1f);
                    string look = Look(small);
                    bool changed = stateChanged || !lastLook.TryGetValue(wide, out string? old) || old != look;
                    lastLook[wide] = look;
                    foreach (var key in wanted.Where(k => k.Wide == wide).Select(k => k.Key))
                    {
                        if (!changed && frames.ContainsKey(key)) continue;
                        using Bitmap big = key.Scale == 1f ? new Bitmap(small) : dashboard.Render(values, wide, key.Scale);
                        if (starsOn && key.Scale != 1f) starField.Draw(big, now, key.Scale);
                        byte[] png;
                        if (Part(key.View, state) is { } part)
                        {
                            var cut = new Rectangle((int)Math.Round(part.X * key.Scale), (int)Math.Round(part.Y * key.Scale),
                                (int)Math.Round(part.Width * key.Scale), (int)Math.Round(part.Height * key.Scale));
                            cut.Intersect(new Rectangle(0, 0, big.Width, big.Height));
                            using Bitmap piece = big.Clone(cut, big.PixelFormat);
                            png = Png(piece);
                        }
                        else
                            png = Png(big);
                        frames[key] = (png, $"\"{look[..16]}-{key.View}-{(wide ? "w" : "t")}-{key.Scale}\"");
                    }
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or ExternalException)
            {
                // A bad value or GDI hiccup: skip this round.
            }
        }
    }

    /// <summary>Hash of the pixels of the small picture.</summary>
    private static string Look(Bitmap bmp)
    {
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            return Convert.ToHexString(SHA256.HashData(bytes));
        }
        finally { bmp.UnlockBits(data); }
    }

    private static byte[] Png(Bitmap bmp)
    {
        using var memory = new MemoryStream();
        bmp.Save(memory, ImageFormat.Png);
        return memory.ToArray();
    }
}
