using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Auth;

public class BeginTwoFactorLoginWebAuthnCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId User = UserId.New();

    private readonly Mock<ITwoFactorChallengeTokenValidator> _challengeValidator = new();
    private readonly Mock<IWebAuthnCredentialRepository> _credentials = new();
    private readonly Mock<IWebAuthnService> _webAuthn = new();
    private readonly Mock<IJwtTokenGenerator> _jwt = new();

    private BeginTwoFactorLoginWebAuthnCommandHandler CreateHandler() =>
        new(_challengeValidator.Object, _credentials.Object, _webAuthn.Object, _jwt.Object);

    [Fact]
    public async Task Handle_returns_assertion_options_scoped_to_the_users_own_credentials()
    {
        _challengeValidator.Setup(x => x.Validate("valid-challenge")).Returns(TwoFactorChallengeValidationResult.Valid(User));
        var credential = new WebAuthnCredential(WebAuthnCredentialId.New(), User, [1, 2, 3], [4, 5, 6], 0, null, "public-key", "My key", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync([credential]);
        _webAuthn
            .Setup(x => x.BeginAssertion(It.Is<IReadOnlyList<WebAuthnCredentialDescriptor>>(d => d.Count == 1 && d[0].CredentialId.SequenceEqual(credential.CredentialId))))
            .Returns(new WebAuthnCeremonyOptions("options-json"));
        _jwt.Setup(x => x.GenerateWebAuthnCeremonyToken(User, "options-json")).Returns(new AccessToken("ceremony-token", Now.AddMinutes(5)));
        var handler = CreateHandler();

        var result = await handler.Handle(new BeginTwoFactorLoginWebAuthnCommand("valid-challenge"), CancellationToken.None);

        result.OptionsJson.Should().Be("options-json");
        result.CeremonyToken.Should().Be("ceremony-token");
    }

    [Fact]
    public async Task Handle_throws_when_the_challenge_token_is_invalid()
    {
        _challengeValidator.Setup(x => x.Validate("bad-token")).Returns(TwoFactorChallengeValidationResult.Invalid);
        var handler = CreateHandler();

        var act = () => handler.Handle(new BeginTwoFactorLoginWebAuthnCommand("bad-token"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidTwoFactorChallengeException>();
    }

    [Fact]
    public async Task Handle_throws_when_the_user_has_no_registered_webauthn_credential()
    {
        _challengeValidator.Setup(x => x.Validate("valid-challenge")).Returns(TwoFactorChallengeValidationResult.Valid(User));
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var handler = CreateHandler();

        var act = () => handler.Handle(new BeginTwoFactorLoginWebAuthnCommand("valid-challenge"), CancellationToken.None);

        await act.Should().ThrowAsync<TwoFactorMethodNotAllowedException>();
    }
}
