using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;
using MediatR;

namespace CrossLedgerWeb.Application.Transfers;

/// <summary>Turns "an email + a currency" into "a wallet id to send to" for the
/// send-to-another-customer flow. The target wallet itself is never ownership-checked
/// by CreateTransferCommandHandler - it's shared like an account number - so this is
/// the one place that decides who is even allowed to be looked up that way.</summary>
public sealed class ResolveTransferRecipientQueryHandler : IRequestHandler<ResolveTransferRecipientQuery, TransferRecipientResult>
{
    private readonly IIdentityService _identity;
    private readonly IWalletRepository _wallets;

    public ResolveTransferRecipientQueryHandler(IIdentityService identity, IWalletRepository wallets)
    {
        _identity = identity;
        _wallets = wallets;
    }

    public async Task<TransferRecipientResult> Handle(ResolveTransferRecipientQuery request, CancellationToken cancellationToken)
    {
        var recipient = await _identity.FindTransferRecipientAsync(request.Email, cancellationToken)
            ?? throw new RecipientNotFoundException();

        var currency = Currency.From(request.Currency);
        var recipientWallets = await _wallets.ListByOwnerAsync(recipient.UserId, cancellationToken);
        var wallet = recipientWallets.FirstOrDefault(w => w.Kind == WalletKind.Customer && w.Currency == currency)
            ?? throw new RecipientNotFoundException();

        var displayName = $"{recipient.FirstName} {recipient.LastName[0]}.";

        return new TransferRecipientResult(wallet.Id, displayName);
    }
}
