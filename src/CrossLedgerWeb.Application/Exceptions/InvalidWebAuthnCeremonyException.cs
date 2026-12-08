namespace CrossLedgerWeb.Application.Exceptions;

/// <summary>Thrown when a WebAuthn ceremony token (the signed carrier of the
/// begin-step's challenge options, between /begin and /complete) is missing, invalid,
/// expired, or was issued to a different user than the one completing the ceremony.</summary>
public sealed class InvalidWebAuthnCeremonyException : Exception
{
    public InvalidWebAuthnCeremonyException()
        : base("This verification session is invalid or has expired. Please try again.")
    {
    }
}
