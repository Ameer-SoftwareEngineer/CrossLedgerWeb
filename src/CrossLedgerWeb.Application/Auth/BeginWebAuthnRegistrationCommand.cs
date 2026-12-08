using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed record BeginWebAuthnRegistrationCommand(UserId UserId, string Email) : IRequest<BeginWebAuthnRegistrationResult>;

public sealed record BeginWebAuthnRegistrationResult(string OptionsJson, string CeremonyToken);
