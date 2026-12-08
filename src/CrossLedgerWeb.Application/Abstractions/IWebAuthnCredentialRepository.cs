using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Abstractions;

public interface IWebAuthnCredentialRepository
{
    Task<WebAuthnCredential?> GetByIdAsync(WebAuthnCredentialId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<WebAuthnCredential>> GetByUserIdAsync(UserId userId, CancellationToken cancellationToken);

    /// <summary>The FIDO2 spec requires a credential ID to never collide across
    /// DIFFERENT user accounts - checked globally, not scoped to one user, unlike
    /// GetByUserIdAsync above.</summary>
    Task<bool> ExistsByCredentialIdAsync(byte[] credentialId, CancellationToken cancellationToken);

    void Add(WebAuthnCredential credential);

    void Remove(WebAuthnCredential credential);
}
