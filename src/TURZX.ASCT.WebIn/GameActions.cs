using Grpc.Core;
using Grpc.Net.Client;
using TURZX.StarCitizen.Bridge;
using TURZX.StarCitizen.Bridge.Telemetry;
using TURZX.StarCitizen.Localization;

namespace TURZX.StarCitizen.WebIn;

/// <summary>
/// Sends button presses to the game: TriggerGameAction of the local telemetry API (SC 5.0 and newer, needs
/// server.game.telemetry.trigger.actions.enabled = 1 in user.cfg). One channel, reused while the address stays.
/// </summary>
internal sealed class GameActions(string target, string? gameLog, Func<string?> passphrase) : IDisposable
{
    private readonly Lock gate = new();
    private GrpcChannel? channel;
    private string? channelAddress;
    private string? address;
    private DateTime addressTime;

    internal readonly record struct Result(bool Ok, string Status, string Text);

    /// <summary>The game's address: from Game.log (read at most every 10 s, the file can be large), else the target.</summary>
    private string Address()
    {
        lock (gate)
        {
            if (address is null || DateTime.UtcNow - addressTime > TimeSpan.FromSeconds(10))
            {
                address = Setup.Address(gameLog, target);
                addressTime = DateTime.UtcNow;
            }
            return address;
        }
    }

    private GameTelemetryService.GameTelemetryServiceClient Client()
    {
        string a = Address();
        lock (gate)
        {
            if (channel is null || channelAddress != a)
            {
                channel?.Dispose();
                channel = GrpcChannel.ForAddress(a);
                channelAddress = a;
            }
            return new GameTelemetryService.GameTelemetryServiceClient(channel);
        }
    }

    public async Task<Result> TriggerAsync(string action, int? holdMs, CancellationToken ct)
    {
        try
        {
            var request = new TriggerGameActionRequest { ActionName = action };
            if (holdMs is { } h) request.HoldMs = (uint)h;
            TriggerGameActionResponse r = await Client().TriggerGameActionAsync(request, TelemetryReader.AuthHeaders(passphrase, gameLog),
                deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: ct);
            return r.Status switch
            {
                TriggerGameActionStatus.Ok => new(true, "ok", "OK"),
                TriggerGameActionStatus.UnknownAction => new(false, "unknown", Localizer.T("webin.act.unknown")),
                TriggerGameActionStatus.MapInactive => new(false, "inactive", Localizer.T("webin.act.inactive")),
                TriggerGameActionStatus.RateLimited => new(false, "rate", Localizer.T("webin.act.rate")),
                TriggerGameActionStatus.HoldNotAllowed => new(false, "hold", Localizer.T("webin.act.hold")),
                TriggerGameActionStatus.Filtered => new(false, "filtered", Localizer.T("webin.act.filtered")),
                TriggerGameActionStatus.Failed => new(false, "failed", Short(r.Message) ?? Localizer.T("webin.act.failed")),
                _ => new(false, "failed", Short(r.Message) ?? Localizer.T("webin.act.unknown_answer")),
            };
        }
        catch (RpcException e) { return FromRpc(e); }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException)
        {
            return new(false, "offline", Localizer.T("webin.act.offline"));
        }
    }

    public async Task<(IReadOnlyList<TriggerableAction>? Actions, Result Result)> ListAsync(CancellationToken ct)
    {
        try
        {
            ListTriggerableActionsResponse r = await Client().ListTriggerableActionsAsync(new ListTriggerableActionsRequest(),
                TelemetryReader.AuthHeaders(passphrase, gameLog), deadline: DateTime.UtcNow.AddSeconds(5), cancellationToken: ct);
            return (r.Actions, new(true, "ok", "OK"));
        }
        catch (RpcException e) { return (null, FromRpc(e)); }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException)
        {
            return (null, new(false, "offline", Localizer.T("webin.act.offline")));
        }
    }

    private static Result FromRpc(RpcException e) => e.StatusCode switch
    {
        StatusCode.Unauthenticated or StatusCode.PermissionDenied => new(false, "auth", Localizer.T("webin.act.auth")),
        StatusCode.Unimplemented => new(false, "old", Localizer.T("webin.act.old")),
        StatusCode.DeadlineExceeded => new(false, "timeout", Localizer.T("webin.act.timeout")),
        StatusCode.ResourceExhausted => new(false, "rate", Localizer.T("webin.act.rate")),
        StatusCode.FailedPrecondition => new(false, "filtered", Localizer.T("webin.act.filtered")),
        _ => new(false, "offline", Localizer.T("webin.act.offline")),
    };

    private static string? Short(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Length > 60 ? s[..60] : s;

    public void Dispose()
    {
        lock (gate) { channel?.Dispose(); channel = null; }
    }
}
