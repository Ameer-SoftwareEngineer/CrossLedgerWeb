using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

/// <summary>The assertion-side counterpart to BeginTwoFactorLoginTotpSetupCommandHandler -
/// identifies the caller via the login challenge token rather than an authenticated
/// principal, then mints WebAuthn assertion options scoped to that user's own already-
/// registered credentials.</summary>
public sealed class BeginTwoFactorLoginWebAuthnCommandHandler : IRequestHandler<BeginTwoFactorLoginWebAuthnCommand, BeginWebAuthnAssertionResult>
{
    private readonly ITwoFactorChallengeTokenValidator _challengeValidator;
    private readonly IWebAuthnCredentialRepository _credentials;
    private readonly IWebAuthnService _webAuthn;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;

    public BeginTwoFactorLoginWebAuthnCommandHandler(
        ITwoFactorChallengeTokenValidator challengeValidator,
        IWebAuthnCredentialRepository credentials,
        IWebAuthnService webAuthn,
        IJwtTokenGenerator jwtTokenGenerator)
    {
        _challengeValidator = challengeValidator;
        _credentials = credentials;
        _webAuthn = webAuthn;
        _jwtTokenGenerator = jwtTokenGenerator;
    }

    public async Task<BeginWebAuthnAssertionResult> Handle(BeginTwoFactorLoginWebAuthnCommand request, CancellationToken cancellationToken)
    {
        var validation = _challengeValidator.Validate(request.ChallengeToken);
        if (!validation.IsValid)
            throw new InvalidTwoFactorChallengeException();

        var userId = validation.UserId!.Value;

        var existing = await _credentials.GetByUserIdAsync(userId, cancellationToken);
        if (existing.Count == 0)
            throw new TwoFactorMethodNotAllowedException();

        var allowCredentials = existing
            .Select(c => new WebAuthnCredentialDescriptor(c.CredentialId, c.PublicKey, c.SignatureCounter))
            .ToList();

        var options = _webAuthn.BeginAssertion(allowCredentials);
        var ceremonyToken = _jwtTokenGenerator.GenerateWebAuthnCeremonyToken(userId, options.OptionsJson);

        return new BeginWebAuthnAssertionResult(options.OptionsJson, ceremonyToken.Value);
    }
}
