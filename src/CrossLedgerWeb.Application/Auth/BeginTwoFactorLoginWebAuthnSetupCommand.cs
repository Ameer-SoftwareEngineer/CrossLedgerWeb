using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed record BeginTwoFactorLoginWebAuthnSetupCommand(string ChallengeToken) : IRequest<BeginWebAuthnRegistrationResult>;
