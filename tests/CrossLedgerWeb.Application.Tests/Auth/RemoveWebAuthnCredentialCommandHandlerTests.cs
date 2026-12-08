using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Auth;

public class RemoveWebAuthnCredentialCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId Owner = UserId.New();

    private readonly Mock<IWebAuthnCredentialRepository> _credentials = new();
    private readonly Mock<IIdentityService> _identity = new();
    private readonly Mock<ISecurityAuditLogRepository> _auditLog = new();
    private readonly Mock<IRequestContextAccessor> _requestContext = new();
    private readonly Mock<IClock> _clock = new();

    public RemoveWebAuthnCredentialCommandHandlerTests()
    {
        _clock.Setup(x => x.UtcNow).Returns(Now);
    }

    private RemoveWebAuthnCredentialCommandHandler CreateHandler() =>
        new(_credentials.Object, _identity.Object, _auditLog.Object, _requestContext.Object, _clock.Object);

    private WebAuthnCredential CreateCredential(UserId owner, string nickname = "My key") =>
        new(WebAuthnCredentialId.New(), owner, [1, 2, 3], [4, 5, 6], 0, null, "public-key", nickname, Now);

    [Fact]
    public async Task Handle_removes_a_non_admins_last_credential_freely()
    {
        var credential = CreateCredential(Owner);
        _credentials.Setup(x => x.GetByIdAsync(credential.Id, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _identity.Setup(x => x.GetProfileAsync(Owner, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProfile(Owner, "user@example.com", ["Customer"], RegistrationStatus.Approved));
        _credentials.Setup(x => x.GetByUserIdAsync(Owner, It.IsAny<CancellationToken>())).ReturnsAsync([credential]);
        var handler = CreateHandler();

        await handler.Handle(new RemoveWebAuthnCredentialCommand(Owner, credential.Id), CancellationToken.None);

        _credentials.Verify(x => x.Remove(credential), Times.Once);
        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == Owner && e.EventType == SecurityEventType.WebAuthnCredentialRemoved && e.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_blocks_an_admin_from_removing_their_last_credential()
    {
        var credential = CreateCredential(Owner);
        _credentials.Setup(x => x.GetByIdAsync(credential.Id, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _identity.Setup(x => x.GetProfileAsync(Owner, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProfile(Owner, "admin@example.com", ["Admin"], RegistrationStatus.Approved));
        _credentials.Setup(x => x.GetByUserIdAsync(Owner, It.IsAny<CancellationToken>())).ReturnsAsync([credential]);
        var handler = CreateHandler();

        var act = () => handler.Handle(new RemoveWebAuthnCredentialCommand(Owner, credential.Id), CancellationToken.None);

        await act.Should().ThrowAsync<LastWebAuthnCredentialException>();
        _credentials.Verify(x => x.Remove(It.IsAny<WebAuthnCredential>()), Times.Never);
    }

    [Fact]
    public async Task Handle_allows_an_admin_to_remove_one_of_several_credentials()
    {
        var credential = CreateCredential(Owner);
        var other = CreateCredential(Owner, "Other key");
        _credentials.Setup(x => x.GetByIdAsync(credential.Id, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _identity.Setup(x => x.GetProfileAsync(Owner, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProfile(Owner, "admin@example.com", ["Admin"], RegistrationStatus.Approved));
        _credentials.Setup(x => x.GetByUserIdAsync(Owner, It.IsAny<CancellationToken>())).ReturnsAsync([credential, other]);
        var handler = CreateHandler();

        await handler.Handle(new RemoveWebAuthnCredentialCommand(Owner, credential.Id), CancellationToken.None);

        _credentials.Verify(x => x.Remove(credential), Times.Once);
    }

    [Fact]
    public async Task Handle_throws_when_the_credential_does_not_exist()
    {
        _credentials.Setup(x => x.GetByIdAsync(It.IsAny<WebAuthnCredentialId>(), It.IsAny<CancellationToken>())).ReturnsAsync((WebAuthnCredential?)null);
        var handler = CreateHandler();

        var act = () => handler.Handle(new RemoveWebAuthnCredentialCommand(Owner, WebAuthnCredentialId.New()), CancellationToken.None);

        await act.Should().ThrowAsync<WebAuthnCredentialNotFoundException>();
    }

    [Fact]
    public async Task Handle_throws_when_the_credential_belongs_to_another_user()
    {
        var credential = CreateCredential(UserId.New());
        _credentials.Setup(x => x.GetByIdAsync(credential.Id, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        var handler = CreateHandler();

        var act = () => handler.Handle(new RemoveWebAuthnCredentialCommand(Owner, credential.Id), CancellationToken.None);

        await act.Should().ThrowAsync<WebAuthnCredentialNotFoundException>();
        _credentials.Verify(x => x.Remove(It.IsAny<WebAuthnCredential>()), Times.Never);
    }
}
