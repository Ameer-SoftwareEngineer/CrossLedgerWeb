using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Fraud;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.Security;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Fraud;

public class CredentialStuffingDetectorTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Since = Now.AddMinutes(-10);
    private const string AttackerIp = "203.0.113.9";

    private readonly Mock<ISecurityAuditLogRepository> _auditLog = new();
    private readonly FraudDetectionOptions _options = new() { CredentialStuffingDistinctAccounts = 5 };

    private CredentialStuffingDetector CreateDetector() => new(_auditLog.Object, Options.Create(_options));

    private void SetUpFailures(params SecurityAuditEventOrigin[] failures) =>
        _auditLog.Setup(x => x.ListInWindowAsync(
                It.Is<IReadOnlyCollection<SecurityEventType>>(t => t.Contains(SecurityEventType.LoginPassword)),
                false, Since, It.IsAny<CancellationToken>()))
            .ReturnsAsync(failures);

    private static SecurityAuditEventOrigin Failure(string email, string ip) =>
        new(null, email, ip, "UA", SecurityEventType.LoginPassword, Now);

    [Fact]
    public async Task No_signal_below_the_distinct_account_threshold()
    {
        SetUpFailures(Failure("a@x.com", AttackerIp), Failure("b@x.com", AttackerIp));
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().BeEmpty();
    }

    [Fact]
    public async Task Medium_signal_at_the_distinct_account_threshold()
    {
        SetUpFailures(
            Failure("a@x.com", AttackerIp), Failure("b@x.com", AttackerIp), Failure("c@x.com", AttackerIp),
            Failure("d@x.com", AttackerIp), Failure("e@x.com", AttackerIp));
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().ContainSingle().Which.Should().Match<FraudSignal>(
            s => s.FlagType == FraudFlagType.CredentialStuffing && s.Severity == FraudFlagSeverity.Medium
                && s.SourceIpAddress == AttackerIp && s.UserId == null);
    }

    [Fact]
    public async Task Repeated_attempts_against_the_same_account_from_one_ip_do_not_count_multiple_times()
    {
        SetUpFailures(Failure("a@x.com", AttackerIp), Failure("a@x.com", AttackerIp), Failure("a@x.com", AttackerIp));
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().BeEmpty();
    }

    [Fact]
    public async Task Distinct_ips_are_evaluated_independently()
    {
        var accounts = Enumerable.Range(0, 5).Select(i => Failure($"user{i}@x.com", AttackerIp)).ToArray();
        var otherIpAccounts = new[] { Failure("other@x.com", "198.51.100.5") };
        SetUpFailures([.. accounts, .. otherIpAccounts]);
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().ContainSingle().Which.SourceIpAddress.Should().Be(AttackerIp);
    }
}
