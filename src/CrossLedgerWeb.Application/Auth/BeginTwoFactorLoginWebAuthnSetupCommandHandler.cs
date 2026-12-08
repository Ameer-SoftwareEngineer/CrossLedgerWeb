using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

/// <summary>Reuses BeginWebAuthnRegistrationCommand's own logic via IMediator rather
/// than duplicating it - mirrors BeginTwoFactorLoginTotpSetupCommandHandler, identifying
/// the caller via the login challenge token instead of an authenticated principal. Used
/// when an Admin account has no WebAuthn credential yet and must enrol one to finish
/// signing in (specification: Admin accounts accept WebAuthn only).</summary>
public sealed class BeginTwoFactorLoginWebAuthnSetupCommandHandler : IRequestHandler<BeginTwoFactorLoginWebAuthnSetupCommand, BeginWebAuthnRegistrationResult>
{
    private readonly ITwoFactorChallengeTokenValidator _challengeValidator;
    private readonly IIdentityService _identity;
    private readonly IMediator _mediator;

    public BeginTwoFactorLoginWebAuthnSetupCommandHandler(
        ITwoFactorChallengeTokenValidator challengeValidator, IIdentityService identity, IMediator mediator)
    {
        _challengeValidator = challengeValidator;
        _identity = identity;
        _mediator = mediator;
    }

    public async Task<BeginWebAuthnRegistrationResult> Handle(BeginTwoFactorLoginWebAuthnSetupCommand request, CancellationToken cancellationToken)
    {
        var validation = _challengeValidator.Validate(request.ChallengeToken);
        if (!validation.IsValid)
            throw new InvalidTwoFactorChallengeException();

        var userId = validation.UserId!.Value;
        var profile = await _identity.GetProfileAsync(userId, cancellationToken)
            ?? throw new InvalidCredentialsException();

        return await _mediator.Send(new BeginWebAuthnRegistrationCommand(userId, profile.Email), cancellationToken);
    }
}
