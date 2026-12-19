using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

/// <summary>Admin-only - specification 9's Admin Console, same trust boundary as
/// ResolveCardAuthorizationManualReviewCommand. Unlike that command's acknowledgment-only
/// semantics (an over-captured authorization has nothing left to give back), a payout
/// stuck in PendingManual still has the customer's funds sitting in a reserve wallet
/// (specification 5.5's "funds stay reserved but unspent") - this actually moves the
/// money back, posting the same compensating entries an inbound webhook's failure event
/// would have if one had ever arrived (see ReceivePayoutWebhookCommandHandler).</summary>
public sealed record ReversePayoutCommand(PayoutId PayoutId, UserId AdminUserId) : IRequest;
