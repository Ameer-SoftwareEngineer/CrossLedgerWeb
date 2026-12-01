using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Exceptions;

public sealed class FraudFlagNotFoundException : Exception
{
    public FraudFlagId FraudFlagId { get; }

    public FraudFlagNotFoundException(FraudFlagId fraudFlagId)
        : base($"Fraud flag {fraudFlagId} was not found.")
    {
        FraudFlagId = fraudFlagId;
    }
}
