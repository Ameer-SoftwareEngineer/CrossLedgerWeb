using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Transfers;

public sealed record ResolveTransferRecipientQuery(string Email, string Currency, UserId CallerId) : IRequest<TransferRecipientResult>;

/// <summary>DisplayName is pre-truncated server-side to first name + last initial (e.g.
/// "Jane D.") - the only PII a transfer sender ever sees about who they're paying, just
/// enough to catch a typo'd email before money moves.</summary>
public sealed record TransferRecipientResult(WalletId WalletId, string DisplayName);
