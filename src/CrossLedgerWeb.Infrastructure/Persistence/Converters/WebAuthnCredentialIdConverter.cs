using CrossLedgerWeb.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CrossLedgerWeb.Infrastructure.Persistence.Converters;

public sealed class WebAuthnCredentialIdConverter : ValueConverter<WebAuthnCredentialId, Guid>
{
    public WebAuthnCredentialIdConverter() : base(id => id.Value, value => new WebAuthnCredentialId(value))
    {
    }
}
