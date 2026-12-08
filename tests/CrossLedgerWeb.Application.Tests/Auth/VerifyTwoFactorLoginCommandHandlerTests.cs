using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Auth;
using CrossLedgerWeb.Application.Exceptions;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Auth;

public class VerifyTwoFactorLoginCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId User = UserId.New();

    private readonly Mock<ITwoFactorChallengeTokenValidator> _challengeValidator = new();
    private readonly Mock<IIdentityService> _identity = new();
    private readonly Mock<ITwoFactorCredentialRepository> _credentials = new();
    private readonly Mock<IUsedTotpCodeRepository> _usedCodes = new();
    private readonly Mock<IRecoveryCodeRepository> _recoveryCodes = new();
    private readonly Mock<ITotpProvider> _totp = new();
    private readonly Mock<ILoginTokenIssuer> _tokenIssuer = new();
    private readonly Mock<ITrustedDeviceRepository> _trustedDevices = new();
    private readonly Mock<IWebAuthnCredentialRepository> _webAuthnCredentials = new();
    private readonly Mock<IWebAuthnService> _webAuthnService = new();
    private readonly Mock<IWebAuthnCeremonyTokenValidator> _webAuthnCeremonyValidator = new();
    private readonly Mock<ISecurityAuditLogRepository> _auditLog = new();
    private readonly Mock<IRequestContextAccessor> _requestContext = new();
    private readonly Mock<IClock> _clock = new();

    public VerifyTwoFactorLoginCommandHandlerTests()
    {
        _clock.Setup(x => x.UtcNow).Returns(Now);
        _challengeValidator.Setup(x => x.Validate("valid-challenge")).Returns(TwoFactorChallengeValidationResult.Valid(User));
        _identity.Setup(x => x.GetProfileAsync(User, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProfile(User, "user@example.com", ["Customer"], RegistrationStatus.Approved));
        _tokenIssuer.Setup(x => x.IssueTokens(User, "user@example.com", It.Is<IReadOnlyList<string>>(r => r.Contains("Customer"))))
            .Returns(new LoginResult("jwt", Now.AddMinutes(15), "refresh", Now.AddDays(30)));
        _auditLog
            .Setup(x => x.ListRecentForUserAsync(It.IsAny<UserId>(), It.IsAny<SecurityEventType>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SecurityAuditEventOrigin>());
        _auditLog
            .Setup(x => x.CountFailuresSinceAsync(It.IsAny<UserId>(), It.IsAny<SecurityEventType>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(0);
    }

    private VerifyTwoFactorLoginCommandHandler CreateHandler() => new(
        _challengeValidator.Object, _identity.Object, _credentials.Object, _usedCodes.Object, _recoveryCodes.Object, _totp.Object,
        _tokenIssuer.Object, _trustedDevices.Object, _webAuthnCredentials.Object, _webAuthnService.Object,
        _webAuthnCeremonyValidator.Object, _auditLog.Object, _requestContext.Object, _clock.Object);

    [Fact]
    public async Task Handle_issues_tokens_when_the_totp_code_verifies()
    {
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "123456", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "123456")).Returns(true);
        var handler = CreateHandler();

        var result = await handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        result.AccessToken.Should().Be("jwt");
        _usedCodes.Verify(x => x.Add(It.Is<UsedTotpCode>(c => c.UserId == User && c.Code == "123456")), Times.Once);
    }

    [Fact]
    public async Task Handle_throws_when_the_totp_code_is_wrong()
    {
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "000000", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "000000")).Returns(false);
        var handler = CreateHandler();

        var act = () => handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "000000"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidTwoFactorCodeException>();
    }

    [Fact]
    public async Task Handle_throws_when_the_totp_code_was_already_used()
    {
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "123456", Now, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var handler = CreateHandler();

        var act = () => handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidTwoFactorCodeException>();
        _totp.Verify(x => x.VerifyCode(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Handle_throws_when_no_totp_credential_is_enrolled()
    {
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync((TwoFactorCredential?)null);
        var handler = CreateHandler();

        var act = () => handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        await act.Should().ThrowAsync<TwoFactorNotEnabledException>();
    }

    [Fact]
    public async Task Handle_issues_tokens_when_the_sms_code_verifies()
    {
        _identity.Setup(x => x.VerifyTwoFactorSmsCodeAsync(User, "654321", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var handler = CreateHandler();

        var result = await handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Sms, "654321"), CancellationToken.None);

        result.AccessToken.Should().Be("jwt");
    }

    [Fact]
    public async Task Handle_throws_when_the_sms_code_is_wrong()
    {
        _identity.Setup(x => x.VerifyTwoFactorSmsCodeAsync(User, "000000", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var handler = CreateHandler();

        var act = () => handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Sms, "000000"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidTwoFactorCodeException>();
    }

    [Fact]
    public async Task Handle_throws_when_the_challenge_token_is_invalid()
    {
        _challengeValidator.Setup(x => x.Validate("bad-token")).Returns(TwoFactorChallengeValidationResult.Invalid);
        var handler = CreateHandler();

        var act = () => handler.Handle(new VerifyTwoFactorLoginCommand("bad-token", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidTwoFactorChallengeException>();
    }

    [Fact]
    public async Task Handle_records_a_successful_audit_event_when_the_totp_code_verifies()
    {
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "123456", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "123456")).Returns(true);
        var handler = CreateHandler();

        await handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == User && e.EventType == SecurityEventType.TwoFactorChallenge && e.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_records_a_failed_audit_event_when_the_totp_code_is_wrong()
    {
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "000000", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "000000")).Returns(false);
        var handler = CreateHandler();

        var act = () => handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "000000"), CancellationToken.None);
        await act.Should().ThrowAsync<InvalidTwoFactorCodeException>();

        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == User && e.EventType == SecurityEventType.TwoFactorChallenge && !e.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_issues_tokens_when_a_trusted_device_token_is_active_and_belongs_to_the_user()
    {
        var device = new TrustedDevice(TrustedDeviceId.New(), User, RefreshTokenGenerator.Hash("raw-device-token"), "Chrome on Windows", Now.AddDays(-1), TimeSpan.FromDays(30));
        _trustedDevices.Setup(x => x.GetByTokenHashAsync(RefreshTokenGenerator.Hash("raw-device-token"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(device);
        var handler = CreateHandler();

        var result = await handler.Handle(
            new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.TrustedDevice, "raw-device-token"), CancellationToken.None);

        result.AccessToken.Should().Be("jwt");
        device.LastUsedAt.Should().Be(Now);
    }

    [Fact]
    public async Task Handle_throws_when_the_trusted_device_token_is_unknown_expired_or_belongs_to_another_user()
    {
        _trustedDevices.Setup(x => x.GetByTokenHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((TrustedDevice?)null);
        var handler = CreateHandler();

        var act = () => handler.Handle(
            new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.TrustedDevice, "stale-token"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidTwoFactorCodeException>();
    }

    [Fact]
    public async Task Handle_issues_a_trusted_device_grant_when_remember_device_is_set_on_a_totp_verification()
    {
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "123456", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "123456")).Returns(true);
        var handler = CreateHandler();

        var result = await handler.Handle(
            new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456", RememberDevice: true), CancellationToken.None);

        result.TrustedDeviceToken.Should().NotBeNullOrEmpty();
        _trustedDevices.Verify(x => x.Add(It.Is<TrustedDevice>(d => d.UserId == User)), Times.Once);
        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == User && e.EventType == SecurityEventType.TrustedDeviceGranted && e.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_does_not_issue_a_trusted_device_grant_when_remember_device_is_not_set()
    {
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "123456", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "123456")).Returns(true);
        var handler = CreateHandler();

        var result = await handler.Handle(
            new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        result.TrustedDeviceToken.Should().BeNull();
        _trustedDevices.Verify(x => x.Add(It.IsAny<TrustedDevice>()), Times.Never);
    }

    [Fact]
    public async Task Handle_writes_a_new_device_login_event_when_the_ip_and_user_agent_combination_has_never_been_seen()
    {
        _requestContext.SetupGet(x => x.IpAddress).Returns("203.0.113.5");
        _requestContext.SetupGet(x => x.UserAgent).Returns("Mozilla/5.0 Chrome");
        _auditLog
            .Setup(x => x.ListRecentForUserAsync(User, SecurityEventType.TwoFactorChallenge, true, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<SecurityAuditEventOrigin>());
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "123456", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "123456")).Returns(true);
        var handler = CreateHandler();

        await handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == User && e.EventType == SecurityEventType.NewDeviceLoginDetected),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_does_not_write_a_new_device_login_event_when_the_ip_and_user_agent_combination_was_seen_before()
    {
        _requestContext.SetupGet(x => x.IpAddress).Returns("203.0.113.5");
        _requestContext.SetupGet(x => x.UserAgent).Returns("Mozilla/5.0 Chrome");
        _auditLog
            .Setup(x => x.ListRecentForUserAsync(User, SecurityEventType.TwoFactorChallenge, true, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SecurityAuditEventOrigin(User, User.ToString(), "203.0.113.5", "Mozilla/5.0 Chrome", SecurityEventType.TwoFactorChallenge, Now.AddDays(-1))]);
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "123456", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "123456")).Returns(true);
        var handler = CreateHandler();

        await handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.EventType == SecurityEventType.NewDeviceLoginDetected),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_still_records_the_existing_two_factor_challenge_event_unchanged_alongside_the_new_device_event()
    {
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "123456", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "123456")).Returns(true);
        var handler = CreateHandler();

        await handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == User && e.EventType == SecurityEventType.TwoFactorChallenge && e.Succeeded),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_issues_tokens_and_consumes_the_code_when_a_recovery_code_matches()
    {
        var recoveryCode = new RecoveryCode(RecoveryCodeId.New(), User, RecoveryCodeGenerator.Hash("ABCDE-12345"), Now.AddDays(-1));
        _recoveryCodes.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync([recoveryCode]);
        var handler = CreateHandler();

        var result = await handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.RecoveryCode, "ABCDE-12345"), CancellationToken.None);

        result.AccessToken.Should().Be("jwt");
        recoveryCode.IsUsed.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_throws_when_the_recovery_code_is_unknown()
    {
        _recoveryCodes.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var handler = CreateHandler();

        var act = () => handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.RecoveryCode, "WRONG-CODE1"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidTwoFactorCodeException>();
    }

    [Fact]
    public async Task Handle_throws_when_the_same_recovery_code_is_presented_a_second_time()
    {
        var recoveryCode = new RecoveryCode(RecoveryCodeId.New(), User, RecoveryCodeGenerator.Hash("ABCDE-12345"), Now.AddDays(-1));
        recoveryCode.Consume(Now.AddMinutes(-5));
        _recoveryCodes.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync([recoveryCode]);
        var handler = CreateHandler();

        var act = () => handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.RecoveryCode, "ABCDE-12345"), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidTwoFactorCodeException>();
    }

    [Fact]
    public async Task Handle_does_not_offer_remember_device_for_a_recovery_code_login()
    {
        var recoveryCode = new RecoveryCode(RecoveryCodeId.New(), User, RecoveryCodeGenerator.Hash("ABCDE-12345"), Now.AddDays(-1));
        _recoveryCodes.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync([recoveryCode]);
        var handler = CreateHandler();

        var result = await handler.Handle(
            new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.RecoveryCode, "ABCDE-12345", RememberDevice: true), CancellationToken.None);

        result.TrustedDeviceToken.Should().BeNull();
        _trustedDevices.Verify(x => x.Add(It.IsAny<TrustedDevice>()), Times.Never);
    }

    [Fact]
    public async Task Handle_records_the_recovery_code_login_distinctly_in_the_audit_trail()
    {
        var recoveryCode = new RecoveryCode(RecoveryCodeId.New(), User, RecoveryCodeGenerator.Hash("ABCDE-12345"), Now.AddDays(-1));
        _recoveryCodes.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync([recoveryCode]);
        var handler = CreateHandler();

        await handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.RecoveryCode, "ABCDE-12345"), CancellationToken.None);

        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.UserId == User && e.Succeeded && e.FailureReason == "RecoveryCodeUsed"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_throws_locked_out_even_with_a_correct_code_once_the_failure_threshold_is_hit()
    {
        _auditLog
            .Setup(x => x.CountFailuresSinceAsync(User, SecurityEventType.TwoFactorChallenge, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(5);
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "123456", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "123456")).Returns(true);
        var handler = CreateHandler();

        var act = () => handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        await act.Should().ThrowAsync<TwoFactorLockedOutException>();
        _totp.Verify(x => x.VerifyCode(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Handle_succeeds_when_failures_are_below_the_lockout_threshold()
    {
        _auditLog
            .Setup(x => x.CountFailuresSinceAsync(User, SecurityEventType.TwoFactorChallenge, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(4);
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "123456", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "123456")).Returns(true);
        var handler = CreateHandler();

        var result = await handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        result.AccessToken.Should().Be("jwt");
    }

    [Fact]
    public async Task Handle_rejects_a_non_webauthn_method_for_an_admin_role_account_even_with_a_correct_totp_code()
    {
        _identity.Setup(x => x.GetProfileAsync(User, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProfile(User, "user@example.com", ["Customer", "Admin"], RegistrationStatus.Approved));
        var credential = new TwoFactorCredential(TwoFactorCredentialId.New(), User, "SECRET", Now);
        _credentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(credential);
        _usedCodes.Setup(x => x.IsActiveAsync(User, "123456", Now, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _totp.Setup(x => x.VerifyCode("SECRET", "123456")).Returns(true);
        var handler = CreateHandler();

        var act = () => handler.Handle(new VerifyTwoFactorLoginCommand("valid-challenge", TwoFactorMethods.Totp, "123456"), CancellationToken.None);

        await act.Should().ThrowAsync<TwoFactorMethodNotAllowedException>();
        _totp.Verify(x => x.VerifyCode(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Handle_issues_tokens_and_updates_the_signature_counter_when_a_webauthn_assertion_verifies()
    {
        var credential = new WebAuthnCredential(
            WebAuthnCredentialId.New(), User, [1, 2, 3], [4, 5, 6], 7, null, "public-key", "My key", Now.AddDays(-1));
        _webAuthnCredentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync([credential]);
        _webAuthnCeremonyValidator.Setup(x => x.Validate("ceremony-token"))
            .Returns(WebAuthnCeremonyValidationResult.Valid(User, "options-json"));
        _webAuthnService
            .Setup(x => x.CompleteAssertionAsync(User, "assertion-json", "options-json", It.IsAny<IReadOnlyList<WebAuthnCredentialDescriptor>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WebAuthnAssertionOutcome(true, credential.CredentialId, 8, null));
        var handler = CreateHandler();

        var result = await handler.Handle(
            new VerifyTwoFactorLoginCommand(
                "valid-challenge", TwoFactorMethods.WebAuthn, Code: "", WebAuthnCeremonyToken: "ceremony-token", WebAuthnAssertionResponseJson: "assertion-json"),
            CancellationToken.None);

        result.AccessToken.Should().Be("jwt");
        credential.SignatureCounter.Should().Be(8u);
    }

    [Fact]
    public async Task Handle_throws_when_the_webauthn_ceremony_token_is_invalid()
    {
        _webAuthnCeremonyValidator.Setup(x => x.Validate("bad-ceremony")).Returns(WebAuthnCeremonyValidationResult.Invalid);
        var handler = CreateHandler();

        var act = () => handler.Handle(
            new VerifyTwoFactorLoginCommand(
                "valid-challenge", TwoFactorMethods.WebAuthn, Code: "", WebAuthnCeremonyToken: "bad-ceremony", WebAuthnAssertionResponseJson: "assertion-json"),
            CancellationToken.None);

        await act.Should().ThrowAsync<InvalidWebAuthnCeremonyException>();
    }

    [Fact]
    public async Task Handle_never_grants_a_trusted_device_for_an_admin_webauthn_login_even_when_remember_device_is_set()
    {
        _identity.Setup(x => x.GetProfileAsync(User, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserProfile(User, "user@example.com", ["Admin"], RegistrationStatus.Approved));
        _tokenIssuer.Setup(x => x.IssueTokens(User, "user@example.com", It.Is<IReadOnlyList<string>>(r => r.Contains("Admin"))))
            .Returns(new LoginResult("jwt", Now.AddMinutes(15), "refresh", Now.AddDays(30)));
        var credential = new WebAuthnCredential(
            WebAuthnCredentialId.New(), User, [1, 2, 3], [4, 5, 6], 7, null, "public-key", "My key", Now.AddDays(-1));
        _webAuthnCredentials.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync([credential]);
        _webAuthnCeremonyValidator.Setup(x => x.Validate("ceremony-token"))
            .Returns(WebAuthnCeremonyValidationResult.Valid(User, "options-json"));
        _webAuthnService
            .Setup(x => x.CompleteAssertionAsync(User, "assertion-json", "options-json", It.IsAny<IReadOnlyList<WebAuthnCredentialDescriptor>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WebAuthnAssertionOutcome(true, credential.CredentialId, 8, null));
        var handler = CreateHandler();

        var result = await handler.Handle(
            new VerifyTwoFactorLoginCommand(
                "valid-challenge", TwoFactorMethods.WebAuthn, Code: "", RememberDevice: true,
                WebAuthnCeremonyToken: "ceremony-token", WebAuthnAssertionResponseJson: "assertion-json"),
            CancellationToken.None);

        result.TrustedDeviceToken.Should().BeNull();
        _trustedDevices.Verify(x => x.Add(It.IsAny<TrustedDevice>()), Times.Never);
    }
}
