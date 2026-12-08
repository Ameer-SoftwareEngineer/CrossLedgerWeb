using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Auth;

public class CompleteWebAuthnRegistrationCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId User = UserId.New();

    private readonly Mock<IWebAuthnCeremonyTokenValidator> _ceremonyValidator = new();
    private readonly Mock<IWebAuthnService> _webAuthn = new();
    private readonly Mock<IWebAuthnCredentialRepository> _credentials = new();
    private readonly Mock<ISecurityAuditLogRepository> _auditLog = new();
    private readonly Mock<IRequestContextAccessor> _requestContext = new();
    private readonly Mock<IClock> _clock = new();

    public CompleteWebAuthnRegistrationCommandHandlerTests()
    {
        _clock.Setup(x => x.UtcNow).Returns(Now);
        _ceremonyValidator.Setup(x => x.Validate("ceremony-token")).Returns(WebAuthnCeremonyValidationResult.Valid(User, "options-json"));
    }

    private CompleteWebAuthnRegistrationCommandHandler CreateHandler() =>
        new(_ceremonyValidator.Object, _webAuthn.Object, _credentials.Object, _auditLog.Object, _requestContext.Object, _clock.Object);

    [Fact]
    public async Task Handle_persists_the_new_credential_and_records_an_audit_event_on_success()
    {
        _webAuthn
            .Setup(x => x.CompleteRegistrationAsync("attestation-json", "options-json", It.IsAny<Func<byte[], CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WebAuthnRegistrationOutcome(true, [1, 2, 3], [4, 5, 6], 0, Guid.NewGuid(), "public-key", null));
        var handler = CreateHandler();

        var result = await handler.Handle(new CompleteWebAuthnRegistrationCommand(User, "ceremony-token", "attestation-json", "My key"), CancellationToken.None);

        result.Nickname.Should().Be("My key");
        _credentials.Verify(x => x.Add(It.Is<WebAuthnCredential>(c => c.UserId == User && c.Nickname == "My key")), Times.Once);
        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == User && e.EventType == SecurityEventType.WebAuthnCredentialRegistered && e.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_throws_when_the_ceremony_token_is_invalid()
    {
        _ceremonyValidator.Setup(x => x.Validate("bad-token")).Returns(WebAuthnCeremonyValidationResult.Invalid);
        var handler = CreateHandler();

        var act = () => handler.Handle(new CompleteWebAuthnRegistrationCommand(User, "bad-token", "attestation-json", "My key"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidWebAuthnCeremonyException>();
    }

    [Fact]
    public async Task Handle_throws_when_the_ceremony_token_belongs_to_a_different_user()
    {
        var handler = CreateHandler();

        var act = () => handler.Handle(new CompleteWebAuthnRegistrationCommand(UserId.New(), "ceremony-token", "attestation-json", "My key"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidWebAuthnCeremonyException>();
    }

    [Fact]
    public async Task Handle_throws_when_registration_verification_fails()
    {
        _webAuthn
            .Setup(x => x.CompleteRegistrationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Func<byte[], CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(WebAuthnRegistrationOutcome.Failed("bad attestation"));
        var handler = CreateHandler();

        var act = () => handler.Handle(new CompleteWebAuthnRegistrationCommand(User, "ceremony-token", "attestation-json", "My key"), CancellationToken.None);

        await act.Should().ThrowAsync<WebAuthnRegistrationFailedException>();
        _credentials.Verify(x => x.Add(It.IsAny<WebAuthnCredential>()), Times.Never);
    }

    [Fact]
    public async Task Handle_passes_a_uniqueness_check_that_inverts_the_repositorys_existence_check()
    {
        Func<byte[], CancellationToken, Task<bool>>? capturedDelegate = null;
        _webAuthn
            .Setup(x => x.CompleteRegistrationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Func<byte[], CancellationToken, Task<bool>>>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, Func<byte[], CancellationToken, Task<bool>>, CancellationToken>((_, _, isUnique, _) => capturedDelegate = isUnique)
            .ReturnsAsync(new WebAuthnRegistrationOutcome(true, [1, 2, 3], [4, 5, 6], 0, null, "public-key", null));
        _credentials.Setup(x => x.ExistsByCredentialIdAsync(It.IsAny<byte[]>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var handler = CreateHandler();

        await handler.Handle(new CompleteWebAuthnRegistrationCommand(User, "ceremony-token", "attestation-json", "My key"), CancellationToken.None);

        capturedDelegate.Should().NotBeNull();
        var isUniqueResult = await capturedDelegate!([9, 9, 9], CancellationToken.None);
        isUniqueResult.Should().BeFalse();
    }
}
