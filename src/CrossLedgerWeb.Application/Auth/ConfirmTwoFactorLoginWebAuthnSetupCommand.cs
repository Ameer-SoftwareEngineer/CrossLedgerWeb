using MediatR;

namespace CrossLedgerWeb.Application.Auth;

/// <summary>No recovery codes are issued here, unlike ConfirmTwoFactorLoginTotpSetupCommand -
/// WebAuthn is Admin accounts' only accepted method, and a recovery code would itself be
/// a phishable fallback that undermines the whole reason WebAuthn is required.</summary>
public sealed record ConfirmTwoFactorLoginWebAuthnSetupCommand(string ChallengeToken, string CeremonyToken, string AttestationResponseJson, string Nickname)
    : IRequest<WebAuthnLoginSetupResult>;

public sealed record WebAuthnLoginSetupResult(LoginResult Tokens, WebAuthnCredentialSummary Credential);
