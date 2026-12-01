namespace CrossLedgerWeb.Domain.ValueObjects;

public readonly record struct FraudFlagId(Guid Value)
{
    public static FraudFlagId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
