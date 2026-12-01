using CrossLedgerWeb.Application.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CrossLedgerWeb.Api.RealTime;

/// <summary>Backs the Admin Console's "Fraud & risk" tab - mirrors FxRateHub's shape
/// exactly (server-push only, no client-callable methods), gated to Admin instead of
/// Customer. FraudAlertBroadcaster pushes "FraudFlagRaised" whenever
/// RunFraudDetectionCycleCommandHandler raises a new flag.</summary>
[Authorize(Roles = Roles.Admin)]
public sealed class FraudAlertHub : Hub;
