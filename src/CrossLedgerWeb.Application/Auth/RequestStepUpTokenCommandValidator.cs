using FluentValidation;

namespace CrossLedgerWeb.Application.Auth;

public sealed class RequestStepUpTokenCommandValidator : AbstractValidator<RequestStepUpTokenCommand>
{
    public RequestStepUpTokenCommandValidator()
    {
        // Mutually exclusive with the WebAuthn fields below - a TOTP code is only
        // required when the caller isn't instead submitting a WebAuthn assertion.
        When(x => string.IsNullOrEmpty(x.WebAuthnCeremonyToken), () =>
            RuleFor(x => x.Code).NotEmpty().Length(6).Matches("^[0-9]+$"));

        When(x => !string.IsNullOrEmpty(x.WebAuthnCeremonyToken), () =>
            RuleFor(x => x.WebAuthnAssertionResponseJson).NotEmpty());
    }
}
