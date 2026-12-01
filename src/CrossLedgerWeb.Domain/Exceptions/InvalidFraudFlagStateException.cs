using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Domain.Exceptions;

public sealed class InvalidFraudFlagStateException : DomainException
{
    public FraudFlagId FraudFlagId { get; }
    public FraudFlagStatus ActualStatus { get; }
    public string AttemptedAction { get; }

    public InvalidFraudFlagStateException(FraudFlagId fraudFlagId, FraudFlagStatus actualStatus, string attemptedAction)
        : base($"Cannot {attemptedAction} fraud flag {fraudFlagId} - it is {actualStatus}.")
    {
        FraudFlagId = fraudFlagId;
        ActualStatus = actualStatus;
        AttemptedAction = attemptedAction;
    }
}
