using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

/// <summary>The authenticated counterpart to BeginTwoFactorLoginWebAuthnCommand - the
/// caller already has a session here (unlike login), so UserId is taken directly from
/// the authenticated principal rather than resolved through a challenge token. Operation
/// is carried through only so the /step-up/begin endpoint's shape matches /step-up
/// itself - the assertion options/ceremony token aren't scoped to one operation, the
/// StepUpToken minted afterwards by RequestStepUpTokenCommand is.</summary>
public sealed record BeginStepUpWebAuthnCommand(UserId UserId, StepUpOperation Operation) : IRequest<BeginWebAuthnAssertionResult>;
