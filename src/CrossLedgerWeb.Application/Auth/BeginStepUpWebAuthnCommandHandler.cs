using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Exceptions;
using MediatR;

namespace CrossLedgerWeb.Application.Auth;

public sealed class BeginStepUpWebAuthnCommandHandler : IRequestHandler<BeginStepUpWebAuthnCommand, BeginWebAuthnAssertionResult>
{
    private readonly IWebAuthnCredentialRepository _credentials;
    private readonly IWebAuthnService _webAuthn;
    private readonly IJwtTokenGenerator _jwtTokenGenerator;

    public BeginStepUpWebAuthnCommandHandler(
        IWebAuthnCredentialRepository credentials, IWebAuthnService webAuthn, IJwtTokenGenerator jwtTokenGenerator)
    {
        _credentials = credentials;
        _webAuthn = webAuthn;
        _jwtTokenGenerator = jwtTokenGenerator;
    }

    public async Task<BeginWebAuthnAssertionResult> Handle(BeginStepUpWebAuthnCommand request, CancellationToken cancellationToken)
    {
        var existing = await _credentials.GetByUserIdAsync(request.UserId, cancellationToken);
        if (existing.Count == 0)
            throw new TwoFactorNotEnabledException();

        var allowCredentials = existing
            .Select(c => new WebAuthnCredentialDescriptor(c.CredentialId, c.PublicKey, c.SignatureCounter))
            .ToList();

        var options = _webAuthn.BeginAssertion(allowCredentials);
        var ceremonyToken = _jwtTokenGenerator.GenerateWebAuthnCeremonyToken(request.UserId, options.OptionsJson);

        return new BeginWebAuthnAssertionResult(options.OptionsJson, ceremonyToken.Value);
    }
}
