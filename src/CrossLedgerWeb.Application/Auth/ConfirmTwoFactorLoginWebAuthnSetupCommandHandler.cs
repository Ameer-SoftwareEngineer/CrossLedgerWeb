using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

/// <summary>Reuses CompleteWebAuthnRegistrationCommand for the actual enrolment (attestation
/// verification, credential persisted), then issues real tokens in the same step - mirrors
/// ConfirmTwoFactorLoginTotpSetupCommandHandler, deliberately WITHOUT recovery codes.</summary>
public sealed class ConfirmTwoFactorLoginWebAuthnSetupCommandHandler
    : IRequestHandler<ConfirmTwoFactorLoginWebAuthnSetupCommand, WebAuthnLoginSetupResult>
{
    private readonly ITwoFactorChallengeTokenValidator _challengeValidator;
    private readonly IIdentityService _identity;
    private readonly ILoginTokenIssuer _tokenIssuer;
    private readonly IMediator _mediator;

    public ConfirmTwoFactorLoginWebAuthnSetupCommandHandler(
        ITwoFactorChallengeTokenValidator challengeValidator,
        IIdentityService identity,
        ILoginTokenIssuer tokenIssuer,
        IMediator mediator)
    {
        _challengeValidator = challengeValidator;
        _identity = identity;
        _tokenIssuer = tokenIssuer;
        _mediator = mediator;
    }

    public async Task<WebAuthnLoginSetupResult> Handle(ConfirmTwoFactorLoginWebAuthnSetupCommand request, CancellationToken cancellationToken)
    {
        var validation = _challengeValidator.Validate(request.ChallengeToken);
        if (!validation.IsValid)
            throw new InvalidTwoFactorChallengeException();

        var userId = validation.UserId!.Value;

        var credential = await _mediator.Send(
            new CompleteWebAuthnRegistrationCommand(userId, request.CeremonyToken, request.AttestationResponseJson, request.Nickname),
            cancellationToken);

        var profile = await _identity.GetProfileAsync(userId, cancellationToken)
            ?? throw new InvalidCredentialsException();

        var tokens = _tokenIssuer.IssueTokens(userId, profile.Email, profile.Roles);

        return new WebAuthnLoginSetupResult(tokens, credential);
    }
}
