using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

/// <summary>UserId is the caller completing the ceremony - checked against the
/// ceremony token's own embedded UserId by the handler, so a leaked/replayed ceremony
/// token can never attach a credential to a different account than the one it was
/// minted for.</summary>
public sealed record CompleteWebAuthnRegistrationCommand(UserId UserId, string CeremonyToken, string AttestationResponseJson, string Nickname)
    : IRequest<WebAuthnCredentialSummary>;
