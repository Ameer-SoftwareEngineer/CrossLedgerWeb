using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CrossLedgerWeb.Infrastructure.Persistence.Configurations;

public sealed class WebAuthnCredentialConfiguration : IEntityTypeConfiguration<WebAuthnCredential>
{
    public void Configure(EntityTypeBuilder<WebAuthnCredential> builder)
    {
        builder.ToTable("WebAuthnCredentials");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).HasConversion(new WebAuthnCredentialIdConverter()).ValueGeneratedNever();
        builder.Property(c => c.UserId).HasConversion(new UserIdConverter());

        // 900 bytes comfortably covers every realistic authenticator's credential ID
        // (the spec allows up to 1023, but real authenticators use far fewer) while
        // staying under SQL Server's 900-byte nonclustered index key limit, needed
        // below for the FIDO2-spec-required global uniqueness check.
        builder.Property(c => c.CredentialId).HasMaxLength(900).IsRequired();
        builder.Property(c => c.PublicKey).IsRequired();
        builder.Property(c => c.AaGuid);
        builder.Property(c => c.CredentialType).HasMaxLength(32).IsRequired();
        builder.Property(c => c.Nickname).HasMaxLength(128).IsRequired();
        builder.Property(c => c.CreatedAt);
        builder.Property(c => c.LastUsedAt);

        builder.HasIndex(c => c.CredentialId).IsUnique();
        builder.HasIndex(c => c.UserId);
    }
}
