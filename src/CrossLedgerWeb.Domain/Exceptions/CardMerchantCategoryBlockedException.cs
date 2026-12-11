using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Domain.Exceptions;

public sealed class CardMerchantCategoryBlockedException : DomainException
{
    public CardId CardId { get; }
    public string MerchantCategoryCode { get; }

    public CardMerchantCategoryBlockedException(CardId cardId, string merchantCategoryCode)
        : base($"Card {cardId} blocks merchant category {merchantCategoryCode}.")
    {
        CardId = cardId;
        MerchantCategoryCode = merchantCategoryCode;
    }
}
