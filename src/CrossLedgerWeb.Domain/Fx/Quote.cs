using CrossLedgerWeb.Domain.Exceptions;
using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Domain.Fx;

/// <summary>
/// A rate locked for a short window (specification section 2.2). A transfer converts
/// money through an accepted <see cref="Quote"/>, never through a raw rate lookup at
/// execution time — this is what stops a user viewing a rate, waiting, and executing
/// against a now-stale favourable price.
/// </summary>
public sealed class Quote
{
    public QuoteId Id { get; }
    public Currency FromCurrency { get; }
    public Currency ToCurrency { get; }
    public decimal MidMarketRate { get; }

    /// <summary>The platform's margin, e.g. 0.005m for 0.50%. Applied against the
    /// mid-market rate to produce <see cref="CustomerRate"/> and recorded as platform
    /// revenue, never silently absorbed.</summary>
    public decimal SpreadRate { get; }

    /// <summary>The rate actually applied to the customer's conversion — always worse
    /// than <see cref="MidMarketRate"/> by exactly <see cref="SpreadRate"/>.</summary>
    public decimal CustomerRate { get; }

    public DateTimeOffset IssuedAt { get; }
    public DateTimeOffset ExpiresAt { get; }

    /// <summary>Set the first (and only) time this quote is actually posted through
    /// TransferPoster.Post - a quote is single-use even within its validity window, so
    /// the same locked rate can't be redeemed twice by minting a fresh Idempotency-Key
    /// per call.</summary>
    public DateTimeOffset? UsedAt { get; private set; }

    public bool IsUsed => UsedAt is not null;

    public Quote(
        QuoteId id,
        Currency fromCurrency,
        Currency toCurrency,
        decimal midMarketRate,
        decimal spreadRate,
        DateTimeOffset issuedAt,
        TimeSpan validFor)
    {
        if (fromCurrency == toCurrency)
            throw new ArgumentException("A quote requires two different currencies.", nameof(toCurrency));

        if (midMarketRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(midMarketRate), midMarketRate, "The mid-market rate must be positive.");

        if (spreadRate is < 0 or >= 1)
            throw new ArgumentOutOfRangeException(nameof(spreadRate), spreadRate, "The spread rate must be between 0 (inclusive) and 1 (exclusive).");

        if (validFor <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(validFor), validFor, "A quote must be valid for a positive duration.");

        Id = id;
        FromCurrency = fromCurrency;
        ToCurrency = toCurrency;
        MidMarketRate = midMarketRate;
        SpreadRate = spreadRate;
        CustomerRate = Math.Round(midMarketRate * (1 - spreadRate), 8, MidpointRounding.ToEven);
        IssuedAt = issuedAt;
        ExpiresAt = issuedAt + validFor;
    }

    /// <summary>Rehydrates a quote exactly as it was persisted, bypassing the public
    /// constructor's validation and spread computation — a row that made it into storage
    /// was already valid when created, and CustomerRate is the value that was actually
    /// quoted, not a value to recompute. Used by EF Core materialization only.</summary>
    private Quote(
        QuoteId id,
        Currency fromCurrency,
        Currency toCurrency,
        decimal midMarketRate,
        decimal spreadRate,
        decimal customerRate,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt,
        DateTimeOffset? usedAt)
    {
        Id = id;
        FromCurrency = fromCurrency;
        ToCurrency = toCurrency;
        MidMarketRate = midMarketRate;
        SpreadRate = spreadRate;
        CustomerRate = customerRate;
        IssuedAt = issuedAt;
        ExpiresAt = expiresAt;
        UsedAt = usedAt;
    }

    public bool IsExpired(DateTimeOffset asOf) => asOf > ExpiresAt;

    /// <summary>Converts an amount in <see cref="FromCurrency"/> into <see cref="ToCurrency"/>
    /// at <see cref="CustomerRate"/>. Throws <see cref="QuoteExpiredException"/> rather than
    /// silently applying a stale rate, and <see cref="QuoteAlreadyUsedException"/> rather
    /// than letting an already-redeemed quote convert a second time. A pure calculation -
    /// it does not itself mark the quote used; <see cref="MarkUsed"/> is called separately,
    /// by the caller that actually commits the result (see TransferPoster.Post), so a
    /// failed attempt elsewhere can never burn a quote it didn't successfully spend.</summary>
    public Money Convert(Money sourceAmount, DateTimeOffset asOf)
    {
        if (sourceAmount.Currency != FromCurrency)
            throw new CurrencyMismatchException(FromCurrency, sourceAmount.Currency);

        if (IsUsed)
            throw new QuoteAlreadyUsedException(Id);

        if (IsExpired(asOf))
            throw new QuoteExpiredException(Id, ExpiresAt, asOf);

        var converted = Math.Round(sourceAmount.Amount * CustomerRate, ToCurrency.DecimalPlaces, MidpointRounding.ToEven);
        return new Money(converted, ToCurrency);
    }

    /// <summary>Marks this quote spent. Idempotent calls aren't the intent here -
    /// calling this twice is itself the bug single-use enforcement exists to catch, so
    /// it throws the same as a second Convert would.</summary>
    public void MarkUsed(DateTimeOffset usedAt)
    {
        if (IsUsed)
            throw new QuoteAlreadyUsedException(Id);

        UsedAt = usedAt;
    }
}
