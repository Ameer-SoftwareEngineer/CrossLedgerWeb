namespace CrossLedgerWeb.Shared.Admin;

public sealed record FraudFlagResponse(
    Guid Id,
    Guid? UserId,
    string? UserEmail,
    Guid? WalletId,
    string? WalletCurrencyCode,
    string? SourceIpAddress,
    string FlagType,
    string Severity,
    string Reason,
    DateTimeOffset RaisedAt,
    string Status,
    DateTimeOffset? ResolvedAt,
    Guid? ResolvedByAdminId,
    string? ResolvedByAdminEmail,
    string? ResolutionNotes,
    string? AutoActionTaken);

public sealed record FraudFlagPageResponse(IReadOnlyList<FraudFlagResponse> Entries, int TotalCount, int PageNumber, int PageSize);
