using FluentValidation;

namespace CrossLedgerWeb.Application.Auth;

public sealed class VerifyTwoFactorLoginCommandValidator : AbstractValidator<VerifyTwoFactorLoginCommand>
{
    public VerifyTwoFactorLoginCommandValidator()
    {
        RuleFor(x => x.ChallengeToken).NotEmpty();
        RuleFor(x => x.Method)
            .NotEmpty()
            .Must(m => m is TwoFactorMethods.Totp or TwoFactorMethods.Sms or TwoFactorMethods.RecoveryCode
                or TwoFactorMethods.TrustedDevice or TwoFactorMethods.WebAuthn)
            .WithMessage("Method must be 'Totp', 'Sms', 'RecoveryCode', 'TrustedDevice' or 'WebAuthn'.");

        // Totp/Sms codes are always a 6-digit code; a TrustedDevice "code" is actually
        // the opaque, high-entropy raw grant token from a previous login, and a
        // RecoveryCode is a one-off alphanumeric code, so both get no digit/length
        // constraint beyond simply being present.
        When(x => x.Method is TwoFactorMethods.Totp or TwoFactorMethods.Sms, () =>
            RuleFor(x => x.Code).NotEmpty().Length(6).Matches("^[0-9]+$"));
        When(x => x.Method is TwoFactorMethods.TrustedDevice or TwoFactorMethods.RecoveryCode, () =>
            RuleFor(x => x.Code).NotEmpty());

        // WebAuthn carries no "code" at all - its ceremony state travels in these two
        // fields instead (mirrors CompleteWebAuthnRegistrationCommand's own shape).
        When(x => x.Method == TwoFactorMethods.WebAuthn, () =>
        {
            RuleFor(x => x.WebAuthnCeremonyToken).NotEmpty();
            RuleFor(x => x.WebAuthnAssertionResponseJson).NotEmpty();
        });
    }
}
