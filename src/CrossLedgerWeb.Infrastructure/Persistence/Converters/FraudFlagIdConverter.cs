using CrossLedgerWeb.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CrossLedgerWeb.Infrastructure.Persistence.Converters;

public sealed class FraudFlagIdConverter : ValueConverter<FraudFlagId, Guid>
{
    public FraudFlagIdConverter() : base(id => id.Value, value => new FraudFlagId(value))
    {
    }
}
