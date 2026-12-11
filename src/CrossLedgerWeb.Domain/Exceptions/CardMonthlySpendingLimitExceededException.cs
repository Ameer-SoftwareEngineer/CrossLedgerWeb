using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Domain.Exceptions;

public sealed class CardMonthlySpendingLimitExceededException : DomainException
{
    public CardId CardId { get; }
    public decimal AttemptedAmount { get; }
    public decimal SpentInLastMonth { get; }
    public decimal MonthlyLimit { get; }

    public CardMonthlySpendingLimitExceededException(CardId cardId, decimal attemptedAmount, decimal spentInLastMonth, decimal monthlyLimit)
        : base($"Card {cardId}'s monthly limit is {monthlyLimit}; {spentInLastMonth} already spent in the last 30 days plus {attemptedAmount} would exceed it.")
    {
        CardId = cardId;
        AttemptedAmount = attemptedAmount;
        SpentInLastMonth = spentInLastMonth;
        MonthlyLimit = monthlyLimit;
    }
}
