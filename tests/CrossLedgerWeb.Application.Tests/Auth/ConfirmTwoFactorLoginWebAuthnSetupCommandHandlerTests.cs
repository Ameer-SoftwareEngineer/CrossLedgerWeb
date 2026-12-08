using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using MediatR;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Auth;

public class ConfirmTwoFactorLoginWebAuthnSetupCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId User = UserId.New();

    private readonly Mock<ITwoFactorChallengeTokenValidator> _challengeValidator = new();
    private readonly Mock<IIdentityService> _identity = new();
    private readonly Mock<ILoginTokenIssuer> _tokenIssuer = new();
    private readonly Mock<IMediator> _mediator = new();

    private ConfirmTwoFactorLoginWebAuthnSetupCommandHandler CreateHandler() =>
        new(_challengeValidator.Object, _identity.Object, _tokenIssuer.Object, _mediator.Object);

    [Fact]
    public async Task Handle_enrolls_webauthn_and_issues_tokens_without_any_recovery_codes()
    {
        _challengeValidator.Setup(x => x.Validate("valid-challenge")).Returns(TwoFactorChallengeValidationResult.Valid(User));
        var summary = new WebAuthnCredentialSummary(WebAuthnCredentialId.New(), "My key", Now, null);
        _mediator
            .Setup(x => x.Send(
                It.Is<CompleteWebAuthnRegistrationCommand>(c => c.UserId == User && c.CeremonyToken == "ceremony-token" && c.AttestationResponseJson == "attestation-json" && c.Nickname == "My key"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(summary);
        _identity.Setup(x => x.GetProfileAsync(User, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProfile(User, "admin@example.com", ["Admin"], RegistrationStatus.Approved));
        _tokenIssuer.Setup(x => x.IssueTokens(User, "admin@example.com", It.Is<IReadOnlyList<string>>(r => r.Contains("Admin"))))
            .Returns(new LoginResult("jwt", Now.AddMinutes(15), "refresh", Now.AddDays(30)));
        var handler = CreateHandler();

        var result = await handler.Handle(
            new ConfirmTwoFactorLoginWebAuthnSetupCommand("valid-challenge", "ceremony-token", "attestation-json", "My key"), CancellationToken.None);

        result.Tokens.AccessToken.Should().Be("jwt");
        result.Credential.Nickname.Should().Be("My key");
    }

    [Fact]
    public async Task Handle_throws_when_the_challenge_token_is_invalid()
    {
        _challengeValidator.Setup(x => x.Validate("bad-token")).Returns(TwoFactorChallengeValidationResult.Invalid);
        var handler = CreateHandler();

        var act = () => handler.Handle(
            new ConfirmTwoFactorLoginWebAuthnSetupCommand("bad-token", "ceremony-token", "attestation-json", "My key"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidTwoFactorChallengeException>();
        _mediator.Verify(x => x.Send(It.IsAny<CompleteWebAuthnRegistrationCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
