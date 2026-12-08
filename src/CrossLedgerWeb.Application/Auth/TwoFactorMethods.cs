namespace CrossLedgerWeb.Application.Auth;

/// <summary>The two login 2FA methods a user can choose between (specification 9) -
/// plain strings on the wire, matching how StepUpOperation is already exposed as a
/// string in RequestStepUpTokenRequest rather than a numeric enum.</summary>
public static class TwoFactorMethods
{
    public const string Totp = "Totp";
    public const string Sms = "Sms";

    /// <summary>The fallback for a user who has lost whatever device Totp/Sms needs -
    /// offered on the ChooseMethod screen like Totp/Sms, unlike TrustedDevice below.
    /// Each of the ten codes issued at enrolment (RecoveryCodeGenerator) is single-use.</summary>
    public const string RecoveryCode = "RecoveryCode";

    /// <summary>Not offered on the ChooseMethod screen and deliberately excluded from
    /// All - the client submits it silently, on its own, right after a fresh login
    /// challenge, never as something the user picks from a list.</summary>
    public const string TrustedDevice = "TrustedDevice";

    /// <summary>Origin-bound public-key cryptography (a passkey or hardware security
    /// key) - the only phishing-resistant method here, since Totp/Sms codes can both be
    /// typed into a convincing fake login page. Required for Admin-role accounts
    /// (LoginCommandHandler/VerifyTwoFactorLoginCommandHandler enforce this), optional
    /// for everyone else. Deliberately not added to All - a non-admin's first-time
    /// setup chooser stays Totp/Sms/RecoveryCode-only; an admin's forced setup sets
    /// AvailableMethods to [WebAuthn] directly instead of relying on All.</summary>
    public const string WebAuthn = "WebAuthn";

    public static readonly IReadOnlyList<string> All = [Totp, Sms, RecoveryCode];
}
