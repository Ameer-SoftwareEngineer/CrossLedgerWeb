using CrossLedgerWeb.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CrossLedgerWeb.Infrastructure.Persistence.Converters;

/// <summary>WalletIdConverter's counterpart for columns where a wallet isn't always
/// identified - most fraud-flag types key off a UserId or a source IP instead, only
/// VelocitySpikeDetector ever identifies a WalletId.</summary>
public sealed class NullableWalletIdConverter : ValueConverter<WalletId?, Guid?>
{
    public NullableWalletIdConverter() : base(
        id => id.HasValue ? id.Value.Value : null,
        value => value.HasValue ? new WalletId(value.Value) : null)
    {
    }
}
