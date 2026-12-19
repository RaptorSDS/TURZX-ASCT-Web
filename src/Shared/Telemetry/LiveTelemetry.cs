using System.Text.RegularExpressions;
using Grpc.Core;
using Grpc.Net.Client;
using TURZX.StarCitizen.Bridge.Telemetry;

namespace TURZX.StarCitizen.Bridge;

// Shared with TURZX.StarCitizen.Mini (linked there): the gRPC reader, its live state and the telemetry setup.

/// <summary>Reads the game's telemetry stream into a <see cref="LiveState"/>, reconnecting while the game is closed.</summary>
internal static class TelemetryReader
{
    /// <summary>SC 5.0: the passphrase the game shows in its options, when the program's settings leave it empty.</summary>
    public const string PassphraseVariable = SharedPassphrase.Variable;

    /// <param name="passphrase">SC 5.0 telemetry passphrase of this program (--passphrase, sc-bridge.json), asked for
    /// again on every connect. Null: the game profile, then the passphrase shared by all TURZX programs, then the user
    /// variable SC_TELEMETRY_PASSPHRASE (see <see cref="SharedPassphrase.Pick"/>); none at all: no header (4.10).</param>
    public static async Task RunAsync(string target, string? gameLog, LiveState live, CancellationToken ct,
        Func<string?>? passphrase = null)
    {
        while (!ct.IsCancellationRequested)
        {
            string address = Setup.Address(gameLog, target);
            bool refused = false, reached = false, noPassphrase = false;
            TimeSpan wait = TimeSpan.FromSeconds(3);
            string? key = SharedPassphrase.Pick(passphrase?.Invoke(), gameLog, out bool allRefused);
            if (allRefused)
            {
                // Every passphrase we know was refused lately: do not knock again until one changes.
                live.Connected(false, true);
                try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { break; }
                continue;
            }
            try
            {
                using GrpcChannel channel = GrpcChannel.ForAddress(address);
                // The call itself is lazy: only report "connected" once the game's server actually answers.
                using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    connectTimeout.CancelAfter(TimeSpan.FromSeconds(3));
                    await channel.ConnectAsync(connectTimeout.Token);
                }
                reached = true;
                var client = new GameTelemetryService.GameTelemetryServiceClient(channel);
                using AsyncServerStreamingCall<TelemetryStreamResponse> call =
                    client.TelemetryStream(new TelemetryStreamRequest(), Headers(key), cancellationToken: ct);
                // A refused passphrase (SC 5.0) ends the stream at once with Unauthenticated: caught below.
                live.Connected(true);
                bool first = true;
                await foreach (TelemetryStreamResponse frame in call.ResponseStream.ReadAllAsync(ct))
                {
                    if (first) { SharedPassphrase.MarkAccepted(key); first = false; }
                    live.Update(frame);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (RpcException e) when (e.StatusCode == StatusCode.Cancelled && ct.IsCancellationRequested) { break; }
            catch (RpcException e) when (e.StatusCode is StatusCode.Unauthenticated or StatusCode.PermissionDenied)
            {
                // SC 5.0: passphrase missing, wrong, or made new in the game during the session. Try the next
                // candidate (e.g. the game profile has the new one) soon; this one is skipped for a while.
                SharedPassphrase.MarkRefused(key);
                refused = true;
                wait = TimeSpan.FromSeconds(1);
            }
            catch (RpcException e) when (e.StatusCode == StatusCode.Unavailable && reached)
            {
                // SC 5.0 (official docs): the game answers but has no passphrase yet (telemetry just turned on).
                noPassphrase = true;
            }
            catch (RpcException e) when (e.StatusCode == StatusCode.ResourceExhausted)
            {
                // SC 5.0: too many wrong passphrases lately; the game refuses everything for up to a second.
                refused = true;
                wait = TimeSpan.FromSeconds(2);
            }
            catch (Exception)
            {
                // Game not running, still loading, closed, or (SC 5.0) no passphrase made yet: try again shortly.
            }
            live.Connected(false, refused && SharedPassphrase.Pick(passphrase?.Invoke(), gameLog, out _) is null, noPassphrase);
            try { await Task.Delay(wait, ct); } catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>"authorization: Bearer &lt;passphrase&gt;" (SC 5.0; "Bearer " is case-sensitive), or no headers.</summary>
    internal static Metadata? Headers(string? key) =>
        key is null ? null : new Metadata { { "authorization", "Bearer " + key } };

    /// <summary>Headers for a single call (Web_IN's buttons): the passphrase the stream uses, else the best candidate.</summary>
    internal static Metadata? AuthHeaders(Func<string?>? passphrase, string? gameLog = null) =>
        Headers(SharedPassphrase.Pick(passphrase?.Invoke(), gameLog, out _));
}

/// <summary>The newest frame from the stream, shared between the reader and the writer loop.</summary>
internal sealed class LiveState
{
    private static readonly TimeSpan FrameTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan EventShown = TimeSpan.FromSeconds(10);

    private readonly Lock gate = new();
    private bool connected, refused, noPass;
    private TelemetryStreamResponse? frame;
    private DateTime frameTime, eventTime;
    // SC 5.0: every frame carries a sequence number. A game that hangs keeps sending its last frame again: the
    // number stands still (same rule as the official StarDeck plugin: 5 s without a new frame = stale).
    private ulong? lastSequence;
    private DateTime sequenceTime;
    private string? lastEvent;

    /// <param name="authRefused">The game answered but refused the passphrase (SC 5.0).</param>
    /// <param name="noPassphrase">The game answered UNAVAILABLE: it has no passphrase yet (SC 5.0).</param>
    public void Connected(bool value, bool authRefused = false, bool noPassphrase = false)
    {
        lock (gate)
        {
            connected = value; refused = !value && authRefused; noPass = !value && noPassphrase;
            if (!value) { frame = null; lastSequence = null; }
        }
    }

    public void Update(TelemetryStreamResponse f)
    {
        lock (gate)
        {
            frame = f;
            frameTime = DateTime.UtcNow;
            if (f.Header is { } header)
            {
                if (lastSequence != header.Sequence) { lastSequence = header.Sequence; sequenceTime = frameTime; }
            }
            else
                lastSequence = null;
            if (f.Events is { Events.Count: > 0 } events)
            {
                lastEvent = TelemetryValues.EventName(events.Events[^1].Type);
                eventTime = frameTime;
            }
        }
    }

    /// <summary>state: "offline" (no connection), "auth" (SC 5.0 refused the passphrase), "nopass" (SC 5.0: the
    /// game has no passphrase yet), "menu" (connected, no frames
    /// yet: frames start after spawning), "stale" (SC 5.0: frames come, but the same one for 5 s: game hangs),
    /// "ship" or "foot".</summary>
    public (TelemetryStreamResponse? Frame, string State, string? LastEvent) Snapshot()
    {
        lock (gate)
        {
            DateTime now = DateTime.UtcNow;
            string? ev = lastEvent is not null && now - eventTime < EventShown ? lastEvent : null;
            if (!connected) return (null, refused ? "auth" : noPass ? "nopass" : "offline", null);
            if (frame is null || now - frameTime > FrameTimeout) return (null, "menu", ev);
            if (lastSequence is not null && now - sequenceTime > FrameTimeout) return (null, "stale", ev);
            // SC 5.0 also streams in the main menu and while loading: still "menu" for the screens.
            if (frame.Game is { } game && game.State is GameState.FrontEnd or GameState.Loading) return (frame, "menu", ev);
            return (frame, frame.Vehicle?.State is null ? "foot" : "ship", ev);
        }
    }
}

internal static partial class Setup
{
    [GeneratedRegex(@"Local services server is running on\s+(\S+)")]
    private static partial Regex ServerLine();

    /// <summary>Where the game listens: the newest Game.log line, else the port from user.cfg (when the target is the
    /// default 127.0.0.1:2942), else the target.</summary>
    public static string Address(string? gameLog, string target)
    {
        if (AddressFromGameLog(gameLog) is { } fromLog) return fromLog;
        bool defaultTarget = target.TrimEnd('/') is "http://127.0.0.1:2942" or "http://localhost:2942";
        return defaultTarget && GameProfile.CfgAddress(gameLog) is { } fromCfg ? fromCfg : target;
    }

    /// <summary>The address of the game's gRPC server from the newest line in Game.log, or null.</summary>
    public static string? AddressFromGameLog(string? gameLog)
    {
        if (string.IsNullOrEmpty(gameLog) || !File.Exists(gameLog)) return null;
        try
        {
            using var stream = new FileStream(gameLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            Match? last = null;
            while (reader.ReadLine() is { } line)
                if (ServerLine().Match(line) is { Success: true } m) last = m;
            if (last is null) return null;
            string address = last.Groups[1].Value.Trim('"', '\'', '.', ',');
            address = address.Replace("0.0.0.0", "127.0.0.1").Replace("[::]", "127.0.0.1");
            return address.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? address : "http://" + address;
        }
        catch (IOException) { return null; }
    }

    /// <summary>--enable: telemetry on (user variable for 4.10, user.cfg for 5.0) in the given folder, or in every
    /// game folder found when it is empty. Never the actions (display only).</summary>
    public static int Enable(string? channelFolder) =>
        TelemetrySwitch.EnableFromCommandLine(string.IsNullOrWhiteSpace(channelFolder) ? null : channelFolder, null, null);
}
