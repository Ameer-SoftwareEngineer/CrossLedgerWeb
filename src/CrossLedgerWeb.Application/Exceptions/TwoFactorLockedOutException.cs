namespace CrossLedgerWeb.Application.Exceptions;

/// <summary>Thrown before the submitted code is even checked, once too many
/// TwoFactorChallenge failures (across Totp/Sms/RecoveryCode) have landed for this user
/// inside the lockout window - mirrors Identity's own password-lockout shape
/// (Lockout.MaxFailedAccessAttempts) for the 2FA step, which had no account-level signal
/// of its own before this, only the generic per-IP/per-user API rate limit.</summary>
public sealed class TwoFactorLockedOutException : Exception
{
    public TwoFactorLockedOutException()
        : base("Too many failed verification attempts. Try again later.")
    {
    }
}
