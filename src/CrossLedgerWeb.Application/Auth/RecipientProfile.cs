using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Auth;

/// <summary>The minimal shape a transfer-recipient lookup ever reveals about another
/// customer - deliberately narrower than <see cref="UserProfile"/>/<see cref="MyProfile"/>,
/// which are only ever returned to the account they describe.</summary>
public sealed record RecipientProfile(UserId UserId, string FirstName, string LastName);
