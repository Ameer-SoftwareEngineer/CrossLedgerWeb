using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Fraud;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Fraud;

public class ImpossibleTravelDetectorTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Since = Now.AddMinutes(-10);
    private static readonly UserId User = UserId.New();

    private readonly Mock<ISecurityAuditLogRepository> _auditLog = new();
    private readonly Mock<IGeoIpLookupService> _geoIp = new();
    private readonly FraudDetectionOptions _options = new();

    private ImpossibleTravelDetector CreateDetector() => new(_auditLog.Object, _geoIp.Object, Options.Create(_options));

    private void SetUpLoginWindow(params SecurityAuditEventOrigin[] loginsInWindow) =>
        _auditLog.Setup(x => x.ListInWindowAsync(
                It.Is<IReadOnlyCollection<SecurityEventType>>(t => t.Contains(SecurityEventType.TwoFactorChallenge)),
                true, Since, It.IsAny<CancellationToken>()))
            .ReturnsAsync(loginsInWindow);

    private void SetUpRecentLogins(params SecurityAuditEventOrigin[] recentLogins) =>
        _auditLog.Setup(x => x.ListRecentForUserAsync(User, SecurityEventType.TwoFactorChallenge, true, 2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(recentLogins);

    private static SecurityAuditEventOrigin Login(UserId userId, string ip, DateTimeOffset occurredAt) =>
        new(userId, userId.ToString(), ip, "UA", SecurityEventType.TwoFactorChallenge, occurredAt);

    [Fact]
    public async Task No_signal_when_there_are_no_logins_in_the_window()
    {
        SetUpLoginWindow();
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().BeEmpty();
    }

    [Fact]
    public async Task No_signal_when_the_user_has_only_one_prior_login()
    {
        SetUpLoginWindow(Login(User, "203.0.113.1", Now));
        SetUpRecentLogins(Login(User, "203.0.113.1", Now));
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().BeEmpty();
        _geoIp.Verify(x => x.LookupCountryAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task No_signal_when_the_two_logins_are_from_the_same_country()
    {
        SetUpLoginWindow(Login(User, "203.0.113.1", Now));
        SetUpRecentLogins(Login(User, "203.0.113.1", Now), Login(User, "203.0.113.2", Now.AddMinutes(-30)));
        _geoIp.Setup(x => x.LookupCountryAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync("US");
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().BeEmpty();
    }

    [Fact]
    public async Task No_signal_when_the_two_logins_are_further_apart_than_the_configured_window()
    {
        _options.ImpossibleTravelWindowHours = 3;
        SetUpLoginWindow(Login(User, "203.0.113.1", Now));
        SetUpRecentLogins(Login(User, "203.0.113.1", Now), Login(User, "198.51.100.1", Now.AddHours(-4)));
        _geoIp.Setup(x => x.LookupCountryAsync("203.0.113.1", It.IsAny<CancellationToken>())).ReturnsAsync("PK");
        _geoIp.Setup(x => x.LookupCountryAsync("198.51.100.1", It.IsAny<CancellationToken>())).ReturnsAsync("US");
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().BeEmpty();
    }

    [Fact]
    public async Task High_severity_signal_when_countries_differ_within_the_configured_window()
    {
        _options.ImpossibleTravelWindowHours = 3;
        SetUpLoginWindow(Login(User, "203.0.113.1", Now));
        SetUpRecentLogins(Login(User, "203.0.113.1", Now), Login(User, "198.51.100.1", Now.AddHours(-1)));
        _geoIp.Setup(x => x.LookupCountryAsync("203.0.113.1", It.IsAny<CancellationToken>())).ReturnsAsync("PK");
        _geoIp.Setup(x => x.LookupCountryAsync("198.51.100.1", It.IsAny<CancellationToken>())).ReturnsAsync("US");
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().ContainSingle().Which.Should().Match<FraudSignal>(
            s => s.FlagType == FraudFlagType.ImpossibleTravel && s.Severity == FraudFlagSeverity.High && s.UserId == User);
    }

    [Fact]
    public async Task No_signal_when_a_geoip_lookup_fails()
    {
        SetUpLoginWindow(Login(User, "203.0.113.1", Now));
        SetUpRecentLogins(Login(User, "203.0.113.1", Now), Login(User, "198.51.100.1", Now.AddHours(-1)));
        _geoIp.Setup(x => x.LookupCountryAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string?)null);
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().BeEmpty();
    }
}
