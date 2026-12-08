using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Auth;

public class LoginCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly Mock<IIdentityService> _identity = new();
    private readonly Mock<ITwoFactorCredentialRepository> _twoFactorCredentials = new();
    private readonly Mock<IWebAuthnCredentialRepository> _webAuthnCredentials = new();
    private readonly Mock<IJwtTokenGenerator> _jwt = new();
    private readonly Mock<ISecurityAuditLogRepository> _auditLog = new();
    private readonly Mock<IRequestContextAccessor> _requestContext = new();
    private readonly Mock<IClock> _clock = new();
    private readonly Mock<IBotVerificationService> _botVerification = new();

    public LoginCommandHandlerTests()
    {
        _clock.Setup(x => x.UtcNow).Returns(Now);
        _botVerification.Setup(x => x.VerifyAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _webAuthnCredentials.Setup(x => x.GetByUserIdAsync(It.IsAny<UserId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<WebAuthnCredential>)[]);
    }

    private LoginCommandHandler CreateHandler() =>
        new(_identity.Object, _twoFactorCredentials.Object, _webAuthnCredentials.Object, _jwt.Object, _auditLog.Object,
            _requestContext.Object, _clock.Object, _botVerification.Object);

    private void SetUpValidCredentials(UserId userId, RegistrationStatus status = RegistrationStatus.Approved, IReadOnlyList<string>? roles = null)
    {
        _identity.Setup(x => x.ValidateCredentialsAsync("user@example.com", "correct-password", It.IsAny<CancellationToken>()))
            .ReturnsAsync(CredentialValidationOutcome.Success(userId));
        _identity.Setup(x => x.GetProfileAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProfile(userId, "user@example.com", roles ?? ["Customer"], status));
    }

    [Fact]
    public async Task Handle_requires_setup_when_no_two_factor_method_is_enrolled()
    {
        var userId = UserId.New();
        SetUpValidCredentials(userId);
        _twoFactorCredentials.Setup(x => x.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync((TwoFactorCredential?)null);
        _identity.Setup(x => x.GetTwoFactorPhoneStatusAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TwoFactorPhoneStatus(false, null));
        _jwt.Setup(x => x.GenerateTwoFactorChallengeToken(userId)).Returns(new AccessToken("challenge-value", Now.AddMinutes(10)));
        var handler = CreateHandler();

        var result = await handler.Handle(new LoginCommand("user@example.com", "correct-password"), CancellationToken.None);

        result.RequiresSetup.Should().BeTrue();
        result.AvailableMethods.Should().BeEquivalentTo(TwoFactorMethods.All);
        result.ChallengeToken.Should().Be("challenge-value");
    }

    [Fact]
    public async Task Handle_offers_only_totp_when_only_totp_is_enrolled()
    {
        var userId = UserId.New();
        SetUpValidCredentials(userId);
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), userId, "SECRET", Now);
        _twoFactorCredentials.Setup(x => x.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _identity.Setup(x => x.GetTwoFactorPhoneStatusAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TwoFactorPhoneStatus(false, null));
        _jwt.Setup(x => x.GenerateTwoFactorChallengeToken(userId)).Returns(new AccessToken("challenge-value", Now.AddMinutes(10)));
        var handler = CreateHandler();

        var result = await handler.Handle(new LoginCommand("user@example.com", "correct-password"), CancellationToken.None);

        result.RequiresSetup.Should().BeFalse();
        result.AvailableMethods.Should().BeEquivalentTo([TwoFactorMethods.Totp]);
    }

    [Fact]
    public async Task Handle_offers_sms_with_a_masked_phone_number_when_the_phone_is_verified()
    {
        var userId = UserId.New();
        SetUpValidCredentials(userId);
        _twoFactorCredentials.Setup(x => x.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync((TwoFactorCredential?)null);
        _identity.Setup(x => x.GetTwoFactorPhoneStatusAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TwoFactorPhoneStatus(true, "••••4567"));
        _jwt.Setup(x => x.GenerateTwoFactorChallengeToken(userId)).Returns(new AccessToken("challenge-value", Now.AddMinutes(10)));
        var handler = CreateHandler();

        var result = await handler.Handle(new LoginCommand("user@example.com", "correct-password"), CancellationToken.None);

        result.RequiresSetup.Should().BeFalse();
        result.AvailableMethods.Should().BeEquivalentTo([TwoFactorMethods.Sms]);
        result.MaskedPhoneNumber.Should().Be("••••4567");
    }

    [Fact]
    public async Task Handle_requires_webauthn_setup_for_an_admin_with_no_webauthn_credential_even_if_totp_is_enrolled()
    {
        var userId = UserId.New();
        SetUpValidCredentials(userId, roles: ["Admin"]);
        // A pre-existing TOTP credential must never be surfaced for an Admin account -
        // WebAuthn is the only method it's ever offered, even if this predates the policy.
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), userId, "SECRET", Now);
        _twoFactorCredentials.Setup(x => x.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _jwt.Setup(x => x.GenerateTwoFactorChallengeToken(userId)).Returns(new AccessToken("challenge-value", Now.AddMinutes(10)));
        var handler = CreateHandler();

        var result = await handler.Handle(new LoginCommand("user@example.com", "correct-password"), CancellationToken.None);

        result.RequiresSetup.Should().BeTrue();
        result.AvailableMethods.Should().BeEquivalentTo([TwoFactorMethods.WebAuthn]);
    }

    [Fact]
    public async Task Handle_offers_only_webauthn_for_an_admin_who_has_a_webauthn_credential()
    {
        var userId = UserId.New();
        SetUpValidCredentials(userId, roles: ["Customer", "Admin"]);
        var credential = new WebAuthnCredential(
            WebAuthnCredentialId.New(), userId, [1, 2, 3], [4, 5, 6], 0, null, "public-key", "My key", Now);
        _webAuthnCredentials.Setup(x => x.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync([credential]);
        _jwt.Setup(x => x.GenerateTwoFactorChallengeToken(userId)).Returns(new AccessToken("challenge-value", Now.AddMinutes(10)));
        var handler = CreateHandler();

        var result = await handler.Handle(new LoginCommand("user@example.com", "correct-password"), CancellationToken.None);

        result.RequiresSetup.Should().BeFalse();
        result.AvailableMethods.Should().BeEquivalentTo([TwoFactorMethods.WebAuthn]);
    }

    [Fact]
    public async Task Handle_offers_webauthn_alongside_totp_for_a_non_admin_who_voluntarily_registered_it()
    {
        var userId = UserId.New();
        SetUpValidCredentials(userId);
        var totpCredential = new TwoFactorCredential(TwoFactorCredentialId.New(), userId, "SECRET", Now);
        _twoFactorCredentials.Setup(x => x.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(totpCredential);
        _identity.Setup(x => x.GetTwoFactorPhoneStatusAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TwoFactorPhoneStatus(false, null));
        var webAuthnCredential = new WebAuthnCredential(
            WebAuthnCredentialId.New(), userId, [1, 2, 3], [4, 5, 6], 0, null, "public-key", "My key", Now);
        _webAuthnCredentials.Setup(x => x.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync([webAuthnCredential]);
        _jwt.Setup(x => x.GenerateTwoFactorChallengeToken(userId)).Returns(new AccessToken("challenge-value", Now.AddMinutes(10)));
        var handler = CreateHandler();

        var result = await handler.Handle(new LoginCommand("user@example.com", "correct-password"), CancellationToken.None);

        result.RequiresSetup.Should().BeFalse();
        result.AvailableMethods.Should().BeEquivalentTo([TwoFactorMethods.Totp, TwoFactorMethods.WebAuthn]);
    }

    [Fact]
    public async Task Handle_throws_when_bot_verification_fails()
    {
        _botVerification.Setup(x => x.VerifyAsync(It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var handler = CreateHandler();

        var act = () => handler.Handle(new LoginCommand("user@example.com", "correct-password"), CancellationToken.None);

        await act.Should().ThrowAsync<BotVerificationFailedException>();
        _identity.Verify(x => x.ValidateCredentialsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_throws_invalid_credentials_when_validation_fails()
    {
        _identity.Setup(x => x.ValidateCredentialsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CredentialValidationOutcome.Failed);
        var handler = CreateHandler();

        var act = () => handler.Handle(new LoginCommand("user@example.com", "wrong-password"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidCredentialsException>();
    }

    [Fact]
    public async Task Handle_throws_the_same_invalid_credentials_error_when_the_account_is_locked_out()
    {
        // Same exception (and so the same 401) as a wrong password - a distinguishing 423
        // would let an attacker tell which candidate emails are real accounts just by
        // sending 5 wrong guesses and watching the response change.
        _identity.Setup(x => x.ValidateCredentialsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CredentialValidationOutcome.LockedOut);
        var handler = CreateHandler();

        var act = () => handler.Handle(new LoginCommand("user@example.com", "password"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidCredentialsException>();
        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.FailureReason == "AccountLocked"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_throws_account_pending_approval_when_registration_is_not_yet_reviewed()
    {
        var userId = UserId.New();
        SetUpValidCredentials(userId, RegistrationStatus.Pending);
        var handler = CreateHandler();

        var act = () => handler.Handle(new LoginCommand("user@example.com", "correct-password"), CancellationToken.None);

        await act.Should().ThrowAsync<AccountPendingApprovalException>();
    }

    [Fact]
    public async Task Handle_throws_account_registration_rejected_when_an_admin_rejected_the_kyc_review()
    {
        var userId = UserId.New();
        SetUpValidCredentials(userId, RegistrationStatus.Rejected);
        var handler = CreateHandler();

        var act = () => handler.Handle(new LoginCommand("user@example.com", "correct-password"), CancellationToken.None);

        await act.Should().ThrowAsync<AccountRegistrationRejectedException>();
    }

    [Fact]
    public async Task Handle_records_a_successful_audit_event_once_credentials_validate()
    {
        var userId = UserId.New();
        SetUpValidCredentials(userId);
        _twoFactorCredentials.Setup(x => x.GetByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync((TwoFactorCredential?)null);
        _identity.Setup(x => x.GetTwoFactorPhoneStatusAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TwoFactorPhoneStatus(false, null));
        _jwt.Setup(x => x.GenerateTwoFactorChallengeToken(userId)).Returns(new AccessToken("challenge-value", Now.AddMinutes(10)));
        var handler = CreateHandler();

        await handler.Handle(new LoginCommand("user@example.com", "correct-password"), CancellationToken.None);

        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == userId && e.EventType == SecurityEventType.LoginPassword && e.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_records_a_failed_audit_event_when_credentials_are_invalid()
    {
        _identity.Setup(x => x.ValidateCredentialsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CredentialValidationOutcome.Failed);
        var handler = CreateHandler();

        var act = () => handler.Handle(new LoginCommand("user@example.com", "wrong-password"), CancellationToken.None);
        await act.Should().ThrowAsync<InvalidCredentialsException>();

        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == null && !e.Succeeded && e.EventType == SecurityEventType.LoginPassword),
            It.IsAny<CancellationToken>()), Times.Once);
    }
}
