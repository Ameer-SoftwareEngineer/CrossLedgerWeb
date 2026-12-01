using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

/// <summary>Admin-only - same trust boundary as ResolveCardAuthorizationManualReviewCommand.
/// UnfreezeWallet is the admin's explicit, separate choice (mirrors that command's own
/// "deliberate acknowledgment, no automatic money movement" spirit) - resolving a flag
/// does not itself unfreeze anything unless this is set.</summary>
public sealed record ResolveFraudFlagCommand(FraudFlagId FraudFlagId, UserId AdminUserId, string? ResolutionNotes, bool UnfreezeWallet) : IRequest;
