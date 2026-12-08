using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed record ListMyWebAuthnCredentialsQuery(UserId UserId) : IRequest<IReadOnlyList<WebAuthnCredentialSummary>>;

public sealed record WebAuthnCredentialSummary(WebAuthnCredentialId Id, string Nickname, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);
