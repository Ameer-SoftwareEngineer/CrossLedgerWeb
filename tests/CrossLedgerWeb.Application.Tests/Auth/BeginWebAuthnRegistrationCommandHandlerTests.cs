using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Auth;

public class BeginWebAuthnRegistrationCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId User = UserId.New();

    private readonly Mock<IWebAuthnCredentialRepository> _credentials = new();
    private readonly Mock<IWebAuthnService> _webAuthn = new();
    private readonly Mock<IJwtTokenGenerator> _jwt = new();

    private BeginWebAuthnRegistrationCommandHandler CreateHandler() =>
        new(_credentials.Object, _webAuthn.Object, _jwt.Object);

    [Fact]
    public async Task Handle_excludes_the_users_own_existing_credentials_and_returns_a_ceremony_token()
    {
        var existing = new WebAuthnCredential(WebAuthnCredentialId.New(), User, [1, 2, 3], [4, 5, 6], 0, null, "public-key", "Old key", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync([existing]);
        _webAuthn
            .Setup(x => x.BeginRegistration(User, "user@example.com", It.Is<IReadOnlyList<WebAuthnCredentialDescriptor>>(d => d.Count == 1 && d[0].CredentialId.SequenceEqual(existing.CredentialId))))
            .Returns(new WebAuthnCeremonyOptions("options-json"));
        _jwt.Setup(x => x.GenerateWebAuthnCeremonyToken(User, "options-json")).Returns(new AccessToken("ceremony-token", Now.AddMinutes(5)));
        var handler = CreateHandler();

        var result = await handler.Handle(new BeginWebAuthnRegistrationCommand(User, "user@example.com"), CancellationToken.None);

        result.OptionsJson.Should().Be("options-json");
        result.CeremonyToken.Should().Be("ceremony-token");
    }
}
