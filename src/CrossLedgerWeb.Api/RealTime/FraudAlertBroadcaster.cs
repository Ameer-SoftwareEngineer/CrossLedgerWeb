using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Fraud;
using Microsoft.AspNetCore.SignalR;

namespace CrossLedgerWeb.Api.RealTime;

/// <summary>The Api-layer implementation of IFraudAlertBroadcaster - exists only so
/// RunFraudDetectionCycleCommandHandler (Application) never references
/// IHubContext&lt;FraudAlertHub&gt; (Api) directly. Registered in Program.cs, not
/// Infrastructure/DependencyInjection.cs, since it depends on AddSignalR() having run.</summary>
public sealed class FraudAlertBroadcaster : IFraudAlertBroadcaster
{
    private readonly IHubContext<FraudAlertHub> _hub;

    public FraudAlertBroadcaster(IHubContext<FraudAlertHub> hub)
    {
        _hub = hub;
    }

    public Task BroadcastAsync(FraudFlagRaisedNotification notification, CancellationToken cancellationToken) =>
        _hub.Clients.All.SendAsync("FraudFlagRaised", notification, cancellationToken);
}
