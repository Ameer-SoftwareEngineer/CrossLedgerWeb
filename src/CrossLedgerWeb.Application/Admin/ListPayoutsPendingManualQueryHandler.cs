using CrossLedgerWeb.Application.Abstractions;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

public sealed class ListPayoutsPendingManualQueryHandler : IRequestHandler<ListPayoutsPendingManualQuery, IReadOnlyList<PayoutPendingManual>>
{
    private readonly IPayoutRepository _payouts;
    private readonly IWalletRepository _wallets;
    private readonly IUserAdminService _userAdmin;

    public ListPayoutsPendingManualQueryHandler(IPayoutRepository payouts, IWalletRepository wallets, IUserAdminService userAdmin)
    {
        _payouts = payouts;
        _wallets = wallets;
        _userAdmin = userAdmin;
    }

    public async Task<IReadOnlyList<PayoutPendingManual>> Handle(ListPayoutsPendingManualQuery request, CancellationToken cancellationToken)
    {
        var pending = await _payouts.ListPendingManualAsync(cancellationToken);
        if (pending.Count == 0)
            return Array.Empty<PayoutPendingManual>();

        // Payout carries only SourceWalletId, not an owner email - same join
        // ListPendingCardRequestsQueryHandler already does for cards.
        var users = await _userAdmin.ListUsersAsync(cancellationToken);
        var emailsByOwnerId = users.ToDictionary(u => u.Id, u => u.Email);

        var results = new List<PayoutPendingManual>(pending.Count);
        foreach (var payout in pending)
        {
            var sourceWallet = await _wallets.GetByIdAsync(payout.SourceWalletId, cancellationToken);
            var ownerEmail = sourceWallet is not null
                ? emailsByOwnerId.GetValueOrDefault(sourceWallet.OwnerId, "(unknown)")
                : "(unknown)";

            results.Add(new PayoutPendingManual(
                payout.Id,
                payout.TransferId,
                payout.SourceWalletId,
                ownerEmail,
                payout.Amount.Amount,
                payout.Amount.Currency.Code,
                payout.ProviderCode,
                payout.UpdatedAt));
        }

        return results;
    }
}
