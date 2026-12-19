using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Ledger;
using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Otc;

/// <summary>Accepting a desk offer runs the exact same posting the regular Send Money
/// flow uses (CreateTransferCommandHandler) - the only difference is the Quote and
/// source amount come from the OtcRequest instead of the request body, and the request
/// itself is marked Accepted once the transfer has actually posted. A stale offer is
/// rejected by quote.Convert inside TransferPoster.Post (QuoteExpiredException), same as
/// an expired retail quote - no separate expiry check needed here. Also runs the same
/// AML rolling-24h-limit pre-check a regular transfer does - OTC trades start at
/// CreateOtcRequestCommandValidator's $10,000 minimum, exactly the size the rolling
/// check exists to catch, so it gets no weaker a gate than an everyday transfer.</summary>
public sealed class AcceptOtcRequestCommandHandler : IRequestHandler<AcceptOtcRequestCommand, AcceptOtcRequestResult>
{
    private readonly IOtcRequestRepository _otcRequests;
    private readonly IQuoteRepository _quotes;
    private readonly IWalletRepository _wallets;
    private readonly IFxSettlementWalletResolver _fxSettlementWallets;
    private readonly ITransferLimitsReader _transferLimits;
    private readonly IClock _clock;

    public AcceptOtcRequestCommandHandler(
        IOtcRequestRepository otcRequests,
        IQuoteRepository quotes,
        IWalletRepository wallets,
        IFxSettlementWalletResolver fxSettlementWallets,
        ITransferLimitsReader transferLimits,
        IClock clock)
    {
        _otcRequests = otcRequests;
        _quotes = quotes;
        _wallets = wallets;
        _fxSettlementWallets = fxSettlementWallets;
        _transferLimits = transferLimits;
        _clock = clock;
    }

    public async Task<AcceptOtcRequestResult> Handle(AcceptOtcRequestCommand request, CancellationToken cancellationToken)
    {
        var otcRequest = await _otcRequests.GetByIdAsync(request.OtcRequestId, cancellationToken)
            ?? throw new OtcRequestNotFoundException(request.OtcRequestId);

        // Same 404 whether the request doesn't exist or simply isn't the caller's.
        if (otcRequest.RequestedByUserId != request.CallerId)
            throw new OtcRequestNotFoundException(request.OtcRequestId);

        var quote = await _quotes.GetByIdAsync(otcRequest.QuoteId, cancellationToken)
            ?? throw new QuoteNotFoundException(otcRequest.QuoteId);

        var sourceWallet = await _wallets.GetByIdAsync(otcRequest.SourceWalletId, cancellationToken)
            ?? throw new WalletNotFoundException(otcRequest.SourceWalletId);

        var targetWallet = await _wallets.GetByIdAsync(request.TargetWalletId, cancellationToken)
            ?? throw new WalletNotFoundException(request.TargetWalletId);

        // Same 404 whether the target wallet doesn't exist or simply isn't the
        // caller's - accepting is where the requester (already confirmed above to be
        // this same caller) picks which of their OWN wallets receives the converted
        // funds, unlike a regular transfer's target, which is legitimately someone else's.
        if (targetWallet.OwnerId != request.CallerId)
            throw new WalletNotFoundException(request.TargetWalletId);

        var limitCheck = await _transferLimits.CheckAsync(
            sourceWallet.OwnerId, quote.FromCurrency, otcRequest.RequestedAmount, cancellationToken);
        if (limitCheck.ExceedsLimit)
            throw new TransferLimitExceededException(sourceWallet.OwnerId, quote.FromCurrency, limitCheck.ProjectedTotal, limitCheck.RollingLimit);

        var fxSettlementSource = await _fxSettlementWallets.GetSettlementWalletAsync(quote.FromCurrency, cancellationToken);
        var fxSettlementTarget = await _fxSettlementWallets.GetSettlementWalletAsync(quote.ToCurrency, cancellationToken);

        var now = _clock.UtcNow;
        var transferId = TransferId.New();
        var sourceAmount = new Money(otcRequest.RequestedAmount, quote.FromCurrency);

        var entries = TransferPoster.Post(
            transferId, quote,
            sourceWallet, fxSettlementSource, fxSettlementTarget, targetWallet,
            sourceAmount, now);

        otcRequest.Accept(transferId.Value);

        var targetCreditEntry = entries[^1];

        return new AcceptOtcRequestResult(transferId, sourceAmount, targetCreditEntry.Amount, now);
    }
}
