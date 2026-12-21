using CrossLedgerWeb.Domain.Fraud;

namespace CrossLedgerWeb.Application.Admin;

/// <summary>A FraudFlag plus the display data an admin actually needs to act on it - the
/// owner's email (not just UserId), the flagged wallet's currency (not just WalletId), and
/// the resolving admin's email (not just ResolvedByAdminId) - same join
/// ListPayoutsPendingManualQueryHandler already does for stuck payouts.</summary>
public sealed record EnrichedFraudFlag(
    FraudFlag Flag,
    string? UserEmail,
    string? WalletCurrencyCode,
    string? ResolvedByAdminEmail);

public sealed record FraudFlagPageResult(IReadOnlyList<EnrichedFraudFlag> Items, int TotalCount, int PageNumber, int PageSize);
