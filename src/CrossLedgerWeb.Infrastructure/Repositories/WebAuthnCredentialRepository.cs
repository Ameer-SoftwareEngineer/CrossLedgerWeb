using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrossLedgerWeb.Infrastructure.Repositories;

public sealed class WebAuthnCredentialRepository : IWebAuthnCredentialRepository
{
    private readonly CrossLedgerWebDbContext _db;

    public WebAuthnCredentialRepository(CrossLedgerWebDbContext db)
    {
        _db = db;
    }

    public Task<WebAuthnCredential?> GetByIdAsync(WebAuthnCredentialId id, CancellationToken cancellationToken) =>
        _db.WebAuthnCredentials.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WebAuthnCredential>> GetByUserIdAsync(UserId userId, CancellationToken cancellationToken) =>
        await _db.WebAuthnCredentials.Where(c => c.UserId == userId).ToListAsync(cancellationToken);

    public Task<bool> ExistsByCredentialIdAsync(byte[] credentialId, CancellationToken cancellationToken) =>
        _db.WebAuthnCredentials.AnyAsync(c => c.CredentialId == credentialId, cancellationToken);

    public void Add(WebAuthnCredential credential) => _db.WebAuthnCredentials.Add(credential);

    public void Remove(WebAuthnCredential credential) => _db.WebAuthnCredentials.Remove(credential);
}
