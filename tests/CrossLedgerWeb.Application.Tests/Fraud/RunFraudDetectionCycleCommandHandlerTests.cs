using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Fraud;
using CrossLedgerWeb.Domain.Auth;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Fraud;

public class RunFraudDetectionCycleCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId User = UserId.New();
    private static readonly WalletId Wallet = WalletId.New();

    private readonly Mock<IFraudDetector> _detector = new();
    private readonly Mock<IFraudFlagRepository> _fraudFlags = new();
    private readonly Mock<ITrustedDeviceRepository> _trustedDevices = new();
    private readonly Mock<IWalletRepository> _wallets = new();
    private readonly Mock<ISecurityAuditLogRepository> _auditLog = new();
    private readonly Mock<IFraudAlertBroadcaster> _broadcaster = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly Mock<IClock> _clock = new();
    private readonly Mock<IEmailSender> _emailSender = new();
    private readonly Mock<IUserAdminService> _userAdmin = new();
    private readonly FraudDetectionOptions _options = new();

    public RunFraudDetectionCycleCommandHandlerTests()
    {
        _clock.Setup(x => x.UtcNow).Returns(Now);
        _fraudFlags
            .Setup(x => x.HasOpenFlagAsync(
                It.IsAny<FraudFlagType>(), It.IsAny<UserId?>(), It.IsAny<WalletId?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _trustedDevices.Setup(x => x.GetByUserIdAsync(It.IsAny<UserId>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<TrustedDevice>());
        _userAdmin.Setup(x => x.GetAdminEmailsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<string>());
    }

    private RunFraudDetectionCycleCommandHandler CreateHandler() => new(
        new[] { _detector.Object }, _fraudFlags.Object, _trustedDevices.Object, _wallets.Object, _auditLog.Object,
        _broadcaster.Object, _unitOfWork.Object, _clock.Object, Options.Create(_options), _emailSender.Object, _userAdmin.Object,
        NullLogger<RunFraudDetectionCycleCommandHandler>.Instance);

    private void SetUpSignals(params FraudSignal[] signals) =>
        _detector.Setup(x => x.DetectAsync(It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(signals);

    [Fact]
    public async Task A_signal_with_no_open_flag_yet_is_raised_and_broadcast()
    {
        SetUpSignals(new FraudSignal(FraudFlagType.CredentialStuffing, FraudFlagSeverity.Medium, "reason", null, null, "203.0.113.1"));
        var handler = CreateHandler();

        var result = await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        result.SignalCount.Should().Be(1);
        result.RaisedFlagCount.Should().Be(1);
        _fraudFlags.Verify(x => x.Add(It.Is<FraudFlag>(f => f.FlagType == FraudFlagType.CredentialStuffing)), Times.Once);
        _broadcaster.Verify(x => x.BroadcastAsync(It.IsAny<FraudFlagRaisedNotification>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_signal_that_already_has_an_open_flag_is_skipped()
    {
        _fraudFlags
            .Setup(x => x.HasOpenFlagAsync(
                It.IsAny<FraudFlagType>(), It.IsAny<UserId?>(), It.IsAny<WalletId?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        SetUpSignals(new FraudSignal(FraudFlagType.CredentialStuffing, FraudFlagSeverity.Medium, "reason", null, null, "203.0.113.1"));
        var handler = CreateHandler();

        var result = await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        result.SignalCount.Should().Be(1);
        result.RaisedFlagCount.Should().Be(0);
        _fraudFlags.Verify(x => x.Add(It.IsAny<FraudFlag>()), Times.Never);
        _broadcaster.Verify(x => x.BroadcastAsync(It.IsAny<FraudFlagRaisedNotification>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Medium_severity_takes_no_auto_action()
    {
        SetUpSignals(new FraudSignal(FraudFlagType.AdminAnomaly, FraudFlagSeverity.Medium, "reason", User, null, null));
        var handler = CreateHandler();

        await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        _trustedDevices.Verify(x => x.GetByUserIdAsync(It.IsAny<UserId>(), It.IsAny<CancellationToken>()), Times.Never);
        _wallets.Verify(x => x.GetByIdAsync(It.IsAny<WalletId>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task High_severity_revokes_only_active_trusted_devices_and_writes_one_audit_row_per_device()
    {
        var active1 = new TrustedDevice(TrustedDeviceId.New(), User, "hash1", "Chrome on Windows", Now.AddDays(-1), TimeSpan.FromDays(30));
        var active2 = new TrustedDevice(TrustedDeviceId.New(), User, "hash2", "Safari on macOS", Now.AddDays(-1), TimeSpan.FromDays(30));
        var expired = new TrustedDevice(TrustedDeviceId.New(), User, "hash3", "Old phone", Now.AddDays(-40), TimeSpan.FromDays(30));
        var alreadyRevoked = new TrustedDevice(TrustedDeviceId.New(), User, "hash4", "Stolen laptop", Now.AddDays(-1), TimeSpan.FromDays(30));
        alreadyRevoked.Revoke(Now.AddHours(-1));
        _trustedDevices.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { active1, active2, expired, alreadyRevoked });
        SetUpSignals(new FraudSignal(FraudFlagType.ImpossibleTravel, FraudFlagSeverity.High, "reason", User, null, null));
        var handler = CreateHandler();

        await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        active1.IsRevoked.Should().BeTrue();
        active2.IsRevoked.Should().BeTrue();
        expired.IsRevoked.Should().BeFalse();
        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.EventType == SecurityEventType.TrustedDeviceRevoked),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
        _fraudFlags.Verify(x => x.Add(It.Is<FraudFlag>(f => f.AutoActionTaken == "TrustedDevicesRevoked")), Times.Once);
    }

    [Fact]
    public async Task High_severity_with_no_active_trusted_devices_records_no_auto_action_for_that_part()
    {
        _trustedDevices.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<TrustedDevice>());
        SetUpSignals(new FraudSignal(FraudFlagType.ImpossibleTravel, FraudFlagSeverity.High, "reason", User, null, null));
        var handler = CreateHandler();

        await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        _fraudFlags.Verify(x => x.Add(It.Is<FraudFlag>(f => f.AutoActionTaken == null)), Times.Once);
    }

    [Fact]
    public async Task High_severity_with_a_wallet_id_freezes_the_wallet_and_writes_an_audit_row()
    {
        var wallet = new Wallet(Wallet, User, Currency.From("USD"), WalletKind.Customer);
        _wallets.Setup(x => x.GetByIdAsync(Wallet, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        SetUpSignals(new FraudSignal(FraudFlagType.VelocitySpike, FraudFlagSeverity.High, "reason", User, Wallet, null));
        var handler = CreateHandler();

        await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        wallet.Status.Should().Be(WalletStatus.Frozen);
        _auditLog.Verify(x => x.RecordAsync(
            It.Is<SecurityAuditEvent>(e => e.EventType == SecurityEventType.WalletAutoFrozen),
            It.IsAny<CancellationToken>()), Times.Once);
        _fraudFlags.Verify(x => x.Add(It.Is<FraudFlag>(f => f.AutoActionTaken == "WalletFrozen")), Times.Once);
    }

    [Fact]
    public async Task High_severity_with_both_a_user_and_a_wallet_id_takes_both_actions_in_one_combined_description()
    {
        var active = new TrustedDevice(TrustedDeviceId.New(), User, "hash1", "Chrome on Windows", Now.AddDays(-1), TimeSpan.FromDays(30));
        _trustedDevices.Setup(x => x.GetByUserIdAsync(User, It.IsAny<CancellationToken>())).ReturnsAsync(new[] { active });
        var wallet = new Wallet(Wallet, User, Currency.From("USD"), WalletKind.Customer);
        _wallets.Setup(x => x.GetByIdAsync(Wallet, It.IsAny<CancellationToken>())).ReturnsAsync(wallet);
        SetUpSignals(new FraudSignal(FraudFlagType.VelocitySpike, FraudFlagSeverity.High, "reason", User, Wallet, null));
        var handler = CreateHandler();

        await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        _fraudFlags.Verify(x => x.Add(It.Is<FraudFlag>(f => f.AutoActionTaken == "TrustedDevicesRevoked+WalletFrozen")), Times.Once);
    }

    [Fact]
    public async Task High_severity_sends_one_email_per_admin()
    {
        _userAdmin.Setup(x => x.GetAdminEmailsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { "admin1@example.com", "admin2@example.com" });
        SetUpSignals(new FraudSignal(FraudFlagType.ImpossibleTravel, FraudFlagSeverity.High, "reason", User, null, null));
        var handler = CreateHandler();

        await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        _emailSender.Verify(x => x.SendAsync("admin1@example.com", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        _emailSender.Verify(x => x.SendAsync("admin2@example.com", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Medium_and_low_severity_send_no_email()
    {
        _userAdmin.Setup(x => x.GetAdminEmailsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new[] { "admin@example.com" });
        SetUpSignals(
            new FraudSignal(FraudFlagType.CredentialStuffing, FraudFlagSeverity.Medium, "reason 1", null, null, "203.0.113.1"),
            new FraudSignal(FraudFlagType.VelocitySpike, FraudFlagSeverity.Low, "reason 2", User, Wallet, null));
        var handler = CreateHandler();

        await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        _emailSender.Verify(x => x.SendAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_failed_send_to_one_admin_does_not_block_the_others_or_the_already_committed_flag()
    {
        _userAdmin.Setup(x => x.GetAdminEmailsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { "broken@example.com", "fine@example.com" });
        _emailSender.Setup(x => x.SendAsync("broken@example.com", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("provider outage"));
        SetUpSignals(new FraudSignal(FraudFlagType.ImpossibleTravel, FraudFlagSeverity.High, "reason", User, null, null));
        var handler = CreateHandler();

        var result = await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        result.RaisedFlagCount.Should().Be(1);
        _fraudFlags.Verify(x => x.Add(It.IsAny<FraudFlag>()), Times.Once);
        _emailSender.Verify(x => x.SendAsync("fine@example.com", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_failure_fetching_admin_emails_does_not_affect_the_already_committed_flag()
    {
        _userAdmin.Setup(x => x.GetAdminEmailsAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("directory unavailable"));
        SetUpSignals(new FraudSignal(FraudFlagType.ImpossibleTravel, FraudFlagSeverity.High, "reason", User, null, null));
        var handler = CreateHandler();

        var result = await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        result.RaisedFlagCount.Should().Be(1);
        _fraudFlags.Verify(x => x.Add(It.IsAny<FraudFlag>()), Times.Once);
    }

    [Fact]
    public async Task SaveChangesAsync_is_called_once_per_raised_signal_not_once_for_the_whole_cycle()
    {
        SetUpSignals(
            new FraudSignal(FraudFlagType.CredentialStuffing, FraudFlagSeverity.Medium, "reason 1", null, null, "203.0.113.1"),
            new FraudSignal(FraudFlagType.AdminAnomaly, FraudFlagSeverity.Medium, "reason 2", User, null, null));
        var handler = CreateHandler();

        await handler.Handle(new RunFraudDetectionCycleCommand(), CancellationToken.None);

        _unitOfWork.Verify(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }
}
