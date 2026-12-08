using CrossLedgerWeb.Application.Abstractions;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed class BeginWebAuthnRegistrationCommandHandler : IRequestHandler<BeginWebAuthnRegistrationCommand, BeginWebAuthnRegistrationResult>
{
    private readonly IWebAuthnCredentialRepository _credentials;
    private readonly IWebAuthnService _webAuthn;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;

    public BeginWebAuthnRegistrationCommandHandler(
        IWebAuthnCredentialRepository credentials, IWebAuthnService webAuthn, IJwtTokenGenerator jwtTokenGenerator)
    {
        _credentials = credentials;
        _webAuthn = webAuthn;
        _jwtTokenGenerator = jwtTokenGenerator;
    }

    public async Task<BeginWebAuthnRegistrationResult> Handle(BeginWebAuthnRegistrationCommand request, CancellationToken cancellationToken)
    {
        var existing = await _credentials.GetByUserIdAsync(request.UserId, cancellationToken);

        // Excluded so the browser won't let the user re-register an authenticator it
        // already registered for this account.
        var excludeCredentials = existing
            .Select(c => new WebAuthnCredentialDescriptor(c.CredentialId, c.PublicKey, c.SignatureCounter))
            .ToList();

        var options = _webAuthn.BeginRegistration(request.UserId, request.Email, excludeCredentials);
        var ceremonyToken = _jwtTokenGenerator.GenerateWebAuthnCeremonyToken(request.UserId, options.OptionsJson);

        return new BeginWebAuthnRegistrationResult(options.OptionsJson, ceremonyToken.Value);
    }
}
