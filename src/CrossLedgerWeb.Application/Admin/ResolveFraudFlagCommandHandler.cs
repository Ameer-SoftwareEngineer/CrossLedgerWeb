using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

public sealed class ResolveFraudFlagCommandHandler : IRequestHandler<ResolveFraudFlagCommand>
{
    private readonly IFraudFlagRepository _fraudFlags;
    private readonly IWalletRepository _wallets;
    private readonly ISecurityAuditLogRepository _auditLog;
    private readonly IRequestContextAccessor _requestContext;
    private readonly IClock _clock;

    public ResolveFraudFlagCommandHandler(
        IFraudFlagRepository fraudFlags, IWalletRepository wallets, ISecurityAuditLogRepository auditLog,
        IRequestContextAccessor requestContext, IClock clock)
    {
        _fraudFlags = fraudFlags;
        _wallets = wallets;
        _auditLog = auditLog;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task Handle(ResolveFraudFlagCommand request, CancellationToken cancellationToken)
    {
        var flag = await _fraudFlags.GetByIdAsync(request.FraudFlagId, cancellationToken)
            ?? throw new FraudFlagNotFoundException(request.FraudFlagId);

        var now = _clock.UtcNow;
        flag.Resolve(request.AdminUserId, request.ResolutionNotes, now);

        // Deliberately the admin's own separate, explicit choice - resolving a flag never
        // unfreezes a wallet by itself, same "acknowledgment only, no automatic money
        // movement" spirit as ResolveCardAuthorizationManualReviewCommandHandler.
        if (request.UnfreezeWallet && flag.WalletId is { } walletId)
        {
            var wallet = await _wallets.GetByIdAsync(walletId, cancellationToken);
            if (wallet is { Status: WalletStatus.Frozen })
                wallet.Unfreeze();
        }

        await _auditLog.RecordAsync(
            new SecurityAuditEvent(
                SecurityAuditEventId.New(), request.AdminUserId, $"Resolved fraud flag {request.FraudFlagId}",
                SecurityEventType.FraudFlagResolved, succeeded: true, failureReason: null,
                _requestContext.IpAddress, _requestContext.UserAgent, now),
            cancellationToken);
    }
}
