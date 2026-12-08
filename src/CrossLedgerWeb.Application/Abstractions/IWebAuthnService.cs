using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Abstractions;

/// <summary>A credential's identity + current state, as needed to drive a WebAuthn
/// ceremony or verify an assertion against it - mirrors how ITotpProvider's VerifyCode
/// takes a raw secret rather than the TwoFactorCredential entity itself, so this
/// boundary stays free of any EF/persistence concern.</summary>
public sealed record WebAuthnCredentialDescriptor(byte[] CredentialId, byte[] PublicKey, uint SignatureCounter);

/// <summary>The WebAuthn ceremony options (challenge, relying party, user, allowed/
/// excluded credentials, ...) as JSON in the exact shape the browser's
/// navigator.credentials API expects - sent to the client as-is, and also the thing an
/// IWebAuthnCeremonyTokenValidator-backed ceremony token carries so the later /complete
/// call can re-verify against it without any server-side session state.</summary>
public sealed record WebAuthnCeremonyOptions(string OptionsJson);

public sealed record WebAuthnRegistrationOutcome(
    bool Success,
    byte[]? CredentialId,
    byte[]? PublicKey,
    uint SignatureCounter,
    Guid? AaGuid,
    string? CredentialType,
    string? ErrorMessage)
{
    public static WebAuthnRegistrationOutcome Failed(string errorMessage) => new(false, null, null, 0, null, null, errorMessage);
}

public sealed record WebAuthnAssertionOutcome(bool Success, byte[]? MatchedCredentialId, uint NewSignatureCounter, string? ErrorMessage)
{
    public static WebAuthnAssertionOutcome Failed(string errorMessage) => new(false, null, 0, errorMessage);
}

/// <summary>The Fido2NetLib boundary - mirrors how ITotpProvider wraps Otp.NET, so
/// Application never references the library directly. Every method here operates only
/// on descriptors already scoped to one specific user's own credentials (the caller
/// decides that scope, e.g. via IWebAuthnCredentialRepository.GetByUserIdAsync) - this
/// boundary never does a global, cross-account credential lookup itself.</summary>
public interface IWebAuthnService
{
    WebAuthnCeremonyOptions BeginRegistration(UserId userId, string email, IReadOnlyList<WebAuthnCredentialDescriptor> excludeCredentials);

    /// <summary>isCredentialIdUnique is the FIDO2-spec-required global uniqueness check
    /// (never scoped to one user) - supplied by the caller rather than this service
    /// reaching into a repository itself, so this boundary stays persistence-free.</summary>
    Task<WebAuthnRegistrationOutcome> CompleteRegistrationAsync(
        string attestationResponseJson,
        string optionsJson,
        Func<byte[], CancellationToken, Task<bool>> isCredentialIdUnique,
        CancellationToken cancellationToken);

    WebAuthnCeremonyOptions BeginAssertion(IReadOnlyList<WebAuthnCredentialDescriptor> allowCredentials);

    /// <summary>Resolves which of candidateCredentials the assertion response claims to
    /// be (by its raw credential ID) before verifying - Fido2NetLib itself verifies
    /// against exactly one stored public key/counter pair per call, it doesn't search a
    /// candidate list.</summary>
    Task<WebAuthnAssertionOutcome> CompleteAssertionAsync(
        UserId expectedUserId,
        string assertionResponseJson,
        string optionsJson,
        IReadOnlyList<WebAuthnCredentialDescriptor> candidateCredentials,
        CancellationToken cancellationToken);
}
