using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed record BeginTwoFactorLoginWebAuthnCommand(string ChallengeToken) : IRequest<BeginWebAuthnAssertionResult>;

public sealed record BeginWebAuthnAssertionResult(string OptionsJson, string CeremonyToken);
