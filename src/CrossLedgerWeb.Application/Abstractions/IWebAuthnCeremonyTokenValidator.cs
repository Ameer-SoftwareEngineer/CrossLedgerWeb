using CrossLedgerWeb.Domain.ValueObjects;

namespace CrossLedgerWeb.Application.Abstractions;

public sealed record WebAuthnCeremonyValidationResult(bool IsValid, UserId? UserId, string? OptionsJson)
{
    public static WebAuthnCeremonyValidationResult Invalid { get; } = new(false, null, null);

    public static WebAuthnCeremonyValidationResult Valid(UserId userId, string optionsJson) => new(true, userId, optionsJson);
}

/// <summary>The write side lives on IJwtTokenGenerator (GenerateWebAuthnCeremonyToken) -
/// mirrors ITwoFactorChallengeTokenValidator/IStepUpTokenValidator's own reason for
/// existing: a short-lived, self-contained signed token carries ceremony state between
/// a WebAuthn /begin call and its /complete call, with no server-side session/cache.</summary>
public interface IWebAuthnCeremonyTokenValidator
{
    WebAuthnCeremonyValidationResult Validate(string token);
}
