namespace CrossLedgerWeb.Application.Fraud;

/// <summary>The SignalR payload pushed to every connected admin - a plain DTO (not the
/// FraudFlag entity itself) since it crosses to JS/Blazor client code the same way every
/// other hub payload in this codebase does (compare FxRateUpdate).</summary>
public sealed record FraudFlagRaisedNotification(
    Guid FraudFlagId, string FlagType, string Severity, string Reason, Guid? UserId, Guid? WalletId, DateTimeOffset RaisedAt);
