namespace CrossLedgerWeb.Shared.Auth;

/// <summary>OptionsJson is the WebAuthn ceremony options exactly as
/// navigator.credentials.create()/.get() expects (challenge, relying party, user,
/// allow/exclude credentials, ...), serialized by the server. CeremonyToken carries that
/// same state back to the matching /complete call - a short-lived, signed, self-
/// contained token (no server-side session/cache), mirroring how a login challenge token
/// already works.</summary>
public sealed record BeginWebAuthnRegistrationResponse(string OptionsJson, string CeremonyToken);

public sealed record CompleteWebAuthnRegistrationRequest(string CeremonyToken, string AttestationResponseJson, string Nickname);

public sealed record WebAuthnCredentialResponse(Guid Id, string Nickname, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);

/// <summary>The assertion-side counterpart to BeginWebAuthnRegistrationResponse - same
/// shape, kept as a distinct type since it carries a different ceremony (login/step-up
/// assertion, not registration).</summary>
public sealed record BeginWebAuthnAssertionResponse(string OptionsJson, string CeremonyToken);

// ---- Login 2FA (specification 9) - unauthenticated, identified by ChallengeToken. ----

public sealed record BeginTwoFactorLoginWebAuthnRequest(string ChallengeToken);

public sealed record BeginTwoFactorLoginWebAuthnSetupRequest(string ChallengeToken);

/// <summary>No recovery codes come back here, unlike ConfirmTwoFactorLoginTotpSetupRequest's
/// response - WebAuthn is Admin accounts' only accepted method, and a recovery code would
/// itself be a phishable fallback that undermines the whole reason WebAuthn is required.</summary>
public sealed record ConfirmTwoFactorLoginWebAuthnSetupRequest(string ChallengeToken, string CeremonyToken, string AttestationResponseJson, string Nickname);

public sealed record WebAuthnLoginSetupResponse(TokenResponse Tokens, WebAuthnCredentialResponse Credential);

// ---- Step-up (specification 6.3) - authenticated, additive alongside the existing TOTP
// step-up path (RequestStepUpTokenRequest). ----

public sealed record BeginStepUpWebAuthnRequest(string Operation);
