using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CrossLedgerWeb.Infrastructure.Persistence.Configurations;

public sealed class FraudFlagConfiguration : IEntityTypeConfiguration<FraudFlag>
{
    public void Configure(EntityTypeBuilder<FraudFlag> builder)
    {
        builder.ToTable("FraudFlags");

        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).HasConversion(new FraudFlagIdConverter()).ValueGeneratedNever();
        builder.Property(f => f.UserId).HasConversion(new NullableUserIdConverter());
        builder.Property(f => f.WalletId).HasConversion(new NullableWalletIdConverter());
        builder.Property(f => f.SourceIpAddress).HasMaxLength(64);
        builder.Property(f => f.FlagType).HasConversion<string>().HasMaxLength(32);
        builder.Property(f => f.Severity).HasConversion<string>().HasMaxLength(16);
        builder.Property(f => f.Reason).HasMaxLength(512).IsRequired();
        builder.Property(f => f.RaisedAt);
        builder.Property(f => f.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(f => f.ResolvedAt);
        builder.Property(f => f.ResolvedByAdminId).HasConversion(new NullableUserIdConverter());
        builder.Property(f => f.ResolutionNotes).HasMaxLength(512);
        builder.Property(f => f.AutoActionTaken).HasMaxLength(64);

        builder.HasIndex(f => f.UserId);
        builder.HasIndex(f => f.WalletId);
        // Serves HasOpenFlagAsync's dedup check and the admin console's "open flags" filter.
        builder.HasIndex(f => f.Status);
        builder.HasIndex(f => f.RaisedAt);
    }
}
