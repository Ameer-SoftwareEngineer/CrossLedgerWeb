using CrossLedgerWeb.Application.Abstractions;
using MediatR;

namespace CrossLedgerWeb.Application.Admin;

public sealed class ListFraudFlagsQueryHandler : IRequestHandler<ListFraudFlagsQuery, FraudFlagPageResult>
{
    private readonly IFraudFlagRepository _fraudFlags;
    private readonly IUserAdminService _userAdmin;
    private readonly IWalletRepository _wallets;

    public ListFraudFlagsQueryHandler(IFraudFlagRepository fraudFlags, IUserAdminService userAdmin, IWalletRepository wallets)
    {
        _fraudFlags = fraudFlags;
        _userAdmin = userAdmin;
        _wallets = wallets;
    }

    public async Task<FraudFlagPageResult> Handle(ListFraudFlagsQuery request, CancellationToken cancellationToken)
    {
        var page = await _fraudFlags.ListAsync(
            request.PageNumber <= 0 ? 1 : request.PageNumber,
            request.PageSize <= 0 ? 20 : request.PageSize,
            request.Status,
            cancellationToken);

        if (page.Items.Count == 0)
            return new FraudFlagPageResult(Array.Empty<EnrichedFraudFlag>(), page.TotalCount, page.PageNumber, page.PageSize);

        // Same owner-email join ListPayoutsPendingManualQueryHandler already does - a flag
        // only ever carries a UserId/ResolvedByAdminId, never the email an admin can act on.
        var users = await _userAdmin.ListUsersAsync(cancellationToken);
        var emailsByUserId = users.ToDictionary(u => u.Id, u => u.Email);

        var items = new List<EnrichedFraudFlag>(page.Items.Count);
        foreach (var flag in page.Items)
        {
            var userEmail = flag.UserId is { } userId ? emailsByUserId.GetValueOrDefault(userId) : null;
            var resolvedByAdminEmail = flag.ResolvedByAdminId is { } adminId ? emailsByUserId.GetValueOrDefault(adminId) : null;

            string? walletCurrencyCode = null;
            if (flag.WalletId is { } walletId)
            {
                var ownership = await _wallets.GetOwnershipAsync(walletId, cancellationToken);
                walletCurrencyCode = ownership?.Currency.Code;
            }

            items.Add(new EnrichedFraudFlag(flag, userEmail, walletCurrencyCode, resolvedByAdminEmail));
        }

        return new FraudFlagPageResult(items, page.TotalCount, page.PageNumber, page.PageSize);
    }
}
