using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Domain.Exceptions;

public sealed class CardDailySpendingLimitExceededException : DomainException
{
    public CardId CardId { get; }
    public decimal AttemptedAmount { get; }
    public decimal SpentInLastDay { get; }
    public decimal DailyLimit { get; }

    public CardDailySpendingLimitExceededException(CardId cardId, decimal attemptedAmount, decimal spentInLastDay, decimal dailyLimit)
        : base($"Card {cardId}'s daily limit is {dailyLimit}; {spentInLastDay} already spent in the last 24h plus {attemptedAmount} would exceed it.")
    {
        CardId = cardId;
        AttemptedAmount = attemptedAmount;
        SpentInLastDay = spentInLastDay;
        DailyLimit = dailyLimit;
    }
}
