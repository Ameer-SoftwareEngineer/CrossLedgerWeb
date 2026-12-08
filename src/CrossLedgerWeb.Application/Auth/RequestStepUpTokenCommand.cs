using CrossLedgerWeb.Domain.ValueObjects;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

/// <summary>Code is the TOTP path (unchanged). WebAuthnCeremonyToken/
/// WebAuthnAssertionResponseJson are the additive WebAuthn path (specification: step-up
/// accepts either, Code is simply left empty when the caller submits a WebAuthn
/// assertion instead) - mirrors VerifyTwoFactorLoginCommand's own shape.</summary>
public sealed record RequestStepUpTokenCommand(
    UserId UserId,
    StepUpOperation Operation,
    string Code,
    string? WebAuthnCeremonyToken = null,
    string? WebAuthnAssertionResponseJson = null) : IRequest<StepUpTokenResult>;

public sealed record StepUpTokenResult(string StepUpToken, DateTimeOffset ExpiresAt);
