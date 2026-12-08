using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Exceptions;

public sealed class WebAuthnCredentialNotFoundException : Exception
{
    public WebAuthnCredentialId WebAuthnCredentialId { get; }

    public WebAuthnCredentialNotFoundException(WebAuthnCredentialId webAuthnCredentialId)
        : base($"Security key {webAuthnCredentialId} was not found.")
    {
        WebAuthnCredentialId = webAuthnCredentialId;
    }
}
