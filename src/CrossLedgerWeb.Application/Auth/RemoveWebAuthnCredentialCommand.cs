using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed record RemoveWebAuthnCredentialCommand(UserId UserId, WebAuthnCredentialId CredentialId) : IRequest;
