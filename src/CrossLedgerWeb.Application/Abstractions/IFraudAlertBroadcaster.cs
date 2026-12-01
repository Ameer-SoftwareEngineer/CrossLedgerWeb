using CrossLedgerWeb.Application.Fraud;

namespace CrossLedgerWeb.Application.Abstractions;

/// <summary>The Api-layer SignalR push, abstracted so RunFraudDetectionCycleCommandHandler
/// (Application) never references IHubContext&lt;FraudAlertHub&gt; (Api) directly - Clean
/// Architecture's dependencies-point-inward rule, same split IRequestContextAccessor
/// already uses. Implemented by FraudAlertBroadcaster in Api/RealTime, registered in
/// Program.cs rather than Infrastructure/DependencyInjection.cs since it depends on
/// AddSignalR() having already run.</summary>
public interface IFraudAlertBroadcaster
{
    Task BroadcastAsync(FraudFlagRaisedNotification notification, CancellationToken cancellationToken);
}
