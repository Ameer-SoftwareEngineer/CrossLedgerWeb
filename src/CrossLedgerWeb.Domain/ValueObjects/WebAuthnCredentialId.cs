namespace CrossLedgerWeb.Domain.ValueObjects;

public readonly record struct WebAuthnCredentialId(Guid Value)
{
    public static WebAuthnCredentialId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
