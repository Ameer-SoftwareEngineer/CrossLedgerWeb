using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Domain.Exceptions;

public sealed class CardCountryNotAllowedException : DomainException
{
    public CardId CardId { get; }
    public string MerchantCountry { get; }

    public CardCountryNotAllowedException(CardId cardId, string merchantCountry)
        : base($"Card {cardId}'s country allowlist does not include {merchantCountry}.")
    {
        CardId = cardId;
        MerchantCountry = merchantCountry;
    }
}
