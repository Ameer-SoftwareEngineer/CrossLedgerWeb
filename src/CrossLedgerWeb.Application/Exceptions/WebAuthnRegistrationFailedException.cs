namespace CrossLedgerWeb.Application.Exceptions;

public sealed class WebAuthnRegistrationFailedException : Exception
{
    public WebAuthnRegistrationFailedException(string reason)
        : base($"Security key registration failed: {reason}")
    {
    }
}
