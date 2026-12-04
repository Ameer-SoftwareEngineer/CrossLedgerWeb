using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Domain.Exceptions;

public sealed class QuoteAlreadyUsedException : DomainException
{
    public QuoteId QuoteId { get; }

    public QuoteAlreadyUsedException(QuoteId quoteId)
        : base($"Quote {quoteId} has already been used.")
    {
        QuoteId = quoteId;
    }
}
