using MediatR;

namespace CrossLedgerWeb.Application.Auth;

/// <summary>Method is one of TwoFactorMethods.Totp/Sms/RecoveryCode/TrustedDevice/WebAuthn.
/// RememberDevice only has an effect on the Totp/Sms branches - checking it there issues
/// a new TrustedDevice grant (specification 6.1) alongside the login tokens; it's ignored
/// on the TrustedDevice branch itself, which only ever redeems an existing grant, and on
/// Admin logins, which never get a TrustedDevice grant regardless of this flag. Code is
/// unused for the WebAuthn method - WebAuthnCeremonyToken/WebAuthnAssertionResponseJson
/// carry that ceremony's state instead, mirroring how a ceremony token/response pair
/// works for self-service registration.</summary>
public sealed record VerifyTwoFactorLoginCommand(
    string ChallengeToken,
    string Method,
    string Code,
    bool RememberDevice = false,
    string? WebAuthnCeremonyToken = null,
    string? WebAuthnAssertionResponseJson = null) : IRequest<LoginResult>;
