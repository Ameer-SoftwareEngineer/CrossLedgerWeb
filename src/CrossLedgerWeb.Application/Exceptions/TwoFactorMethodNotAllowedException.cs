namespace CrossLedgerWeb.Application.Exceptions;

/// <summary>Thrown when an Admin-role account's login 2FA challenge is answered with
/// anything other than WebAuthn - Totp/Sms/RecoveryCode/TrustedDevice are all phishable,
/// so Admin accounts are WebAuthn-only regardless of what they enrolled before this
/// policy existed.</summary>
public sealed class TwoFactorMethodNotAllowedException : Exception
{
    public TwoFactorMethodNotAllowedException()
        : base("This account requires a security key or passkey to sign in.")
    {
    }
}
