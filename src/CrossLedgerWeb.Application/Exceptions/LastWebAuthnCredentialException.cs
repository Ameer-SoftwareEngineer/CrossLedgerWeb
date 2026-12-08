namespace CrossLedgerWeb.Application.Exceptions;

/// <summary>Thrown when an Admin-role caller tries to remove their last remaining
/// WebAuthn credential - WebAuthn is their only accepted login method, so this would
/// lock them out with no fallback (recovery codes aren't accepted for Admin accounts).
/// Non-admin callers may remove their last credential freely, since WebAuthn is only an
/// optional extra factor for them.</summary>
public sealed class LastWebAuthnCredentialException : Exception
{
    public LastWebAuthnCredentialException()
        : base("Cannot remove your last security key while it is required to sign in. Register another one first.")
    {
    }
}
