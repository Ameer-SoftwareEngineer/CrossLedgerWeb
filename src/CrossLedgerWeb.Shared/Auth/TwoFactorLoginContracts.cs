namespace CrossLedgerWeb.Shared.Auth;

public sealed record LoginChallengeResponse(
    string ChallengeToken,
    DateTimeOffset ChallengeExpiresAt,
    bool RequiresSetup,
    IReadOnlyList<string> AvailableMethods,
    string? MaskedPhoneNumber);

public sealed record SendLoginSmsCodeRequest(string ChallengeToken, string? BotVerificationToken = null);

/// <summary>Method is "Totp", "Sms", "RecoveryCode", "TrustedDevice" or "WebAuthn".
/// RememberDevice only has an effect on the Totp/Sms branches - see
/// VerifyTwoFactorLoginCommand. Code is unused for the WebAuthn method -
/// WebAuthnCeremonyToken/WebAuthnAssertionResponseJson carry that ceremony's state
/// instead.</summary>
public sealed record VerifyTwoFactorLoginRequest(
    string ChallengeToken,
    string Method,
    string Code,
    bool RememberDevice = false,
    string? WebAuthnCeremonyToken = null,
    string? WebAuthnAssertionResponseJson = null);

public sealed record BeginTwoFactorLoginTotpSetupRequest(string ChallengeToken);

public sealed record ConfirmTwoFactorLoginTotpSetupRequest(string ChallengeToken, string Secret, string Code);

public sealed record TwoFactorLoginSetupResponse(TokenResponse Tokens, IReadOnlyList<string> RecoveryCodes);
