using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Payments;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

public sealed class ReversePayoutCommandHandler : IRequestHandler<ReversePayoutCommand>
{
    private readonly IPayoutRepository _payouts;
    private readonly IWalletRepository _wallets;
    private readonly IPayoutReserveWalletResolver _reserveWallets;
    private readonly ISecurityAuditLogRepository _auditLog;
    private readonly IRequestContextAccessor _requestContext;
    private readonly IClock _clock;

    public ReversePayoutCommandHandler(
        IPayoutRepository payouts,
        IWalletRepository wallets,
        IPayoutReserveWalletResolver reserveWallets,
        ISecurityAuditLogRepository auditLog,
        IRequestContextAccessor requestContext,
        IClock clock)
    {
        _payouts = payouts;
        _wallets = wallets;
        _reserveWallets = reserveWallets;
        _auditLog = auditLog;
        _requestContext = requestContext;
        _clock = clock;
    }

    public async Task Handle(ReversePayoutCommand request, CancellationToken cancellationToken)
    {
        var payout = await _payouts.GetByIdAsync(request.PayoutId, cancellationToken)
            ?? throw new PayoutNotFoundException(request.PayoutId);

        var sourceWallet = await _wallets.GetByIdAsync(payout.SourceWalletId, cancellationToken)
            ?? throw new WalletNotFoundException(payout.SourceWalletId);
        var reserveWallet = await _reserveWallets.GetPayoutReserveWalletAsync(payout.Amount.Currency, cancellationToken);

        var now = _clock.UtcNow;
        PayoutReserver.ReverseReservation(payout, sourceWallet, reserveWallet, now);

        await _auditLog.RecordAsync(
            new SecurityAuditEvent(
                SecurityAuditEventId.New(), request.AdminUserId,
                $"Reversed stuck payout {request.PayoutId} - funds returned to the customer's wallet",
                SecurityEventType.PayoutManuallyReversed, succeeded: true, failureReason: null,
                _requestContext.IpAddress, _requestContext.UserAgent, now),
            cancellationToken);
    }
}
