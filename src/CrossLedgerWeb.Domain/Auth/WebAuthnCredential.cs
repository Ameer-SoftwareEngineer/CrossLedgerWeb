using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Domain.Auth;

/// <summary>
/// A registered WebAuthn/FIDO2 authenticator (passkey or hardware security key) - the
/// phishing-resistant login factor Admin-role accounts are required to use instead of
/// Totp/Sms/RecoveryCode/TrustedDevice. Unlike TwoFactorCredential's Secret, PublicKey is
/// not a secret - it's exactly what it sounds like, so no IDataProtector encryption at
/// rest is needed the way the TOTP secret has. SignatureCounter is FIDO2's own
/// clone-detection mechanism: an authenticator increments it on every use, so a
/// resulting value that doesn't advance signals a cloned authenticator.
/// </summary>
public sealed class WebAuthnCredential
{
    public WebAuthnCredentialId Id { get; }
    public UserId UserId { get; }

    /// <summary>The authenticator's own credential ID (raw bytes, not base64url) - the
    /// identifier the browser returns on both registration and every later assertion.
    /// Globally unique per the WebAuthn spec, enforced by a unique index in Infrastructure.</summary>
    public byte[] CredentialId { get; }

    /// <summary>The COSE public key used to verify future assertion signatures.</summary>
    public byte[] PublicKey { get; }

    public uint SignatureCounter { get; private set; }

    /// <summary>The authenticator model identifier, informational only - not used for
    /// any security decision.</summary>
    public Guid? AaGuid { get; }

    public string CredentialType { get; }
    public string Nickname { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? LastUsedAt { get; private set; }

    public WebAuthnCredential(
        WebAuthnCredentialId id,
        UserId userId,
        byte[] credentialId,
        byte[] publicKey,
        uint signatureCounter,
        Guid? aaGuid,
        string credentialType,
        string nickname,
        DateTimeOffset createdAt)
    {
        if (credentialId is null or { Length: 0 })
            throw new ArgumentException("A WebAuthn credential must have a credential ID.", nameof(credentialId));

        if (publicKey is null or { Length: 0 })
            throw new ArgumentException("A WebAuthn credential must have a public key.", nameof(publicKey));

        if (string.IsNullOrWhiteSpace(credentialType))
            throw new ArgumentException("A WebAuthn credential must have a credential type.", nameof(credentialType));

        if (string.IsNullOrWhiteSpace(nickname))
            throw new ArgumentException("A WebAuthn credential must have a nickname.", nameof(nickname));

        Id = id;
        UserId = userId;
        CredentialId = credentialId;
        PublicKey = publicKey;
        SignatureCounter = signatureCounter;
        AaGuid = aaGuid;
        CredentialType = credentialType;
        Nickname = nickname;
        CreatedAt = createdAt;
    }

    public void UpdateSignatureCounter(uint newCounter, DateTimeOffset usedAt)
    {
        SignatureCounter = newCounter;
        LastUsedAt = usedAt;
    }

    public void Rename(string nickname)
    {
        if (string.IsNullOrWhiteSpace(nickname))
            throw new ArgumentException("A WebAuthn credential must have a nickname.", nameof(nickname));

        Nickname = nickname;
    }
}
