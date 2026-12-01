using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Fraud;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Fraud;

public class AdminAnomalyDetectorTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Since = Now.AddMinutes(-10);
    private static readonly UserId Admin = UserId.New();

    private readonly Mock<ISecurityAuditLogRepository> _auditLog = new();
    private readonly FraudDetectionOptions _options = new() { AdminAnomalyActionCount = 20 };

    private AdminAnomalyDetector CreateDetector() => new(_auditLog.Object, Options.Create(_options));

    private void SetUpActions(params SecurityAuditEventOrigin[] actions) =>
        _auditLog.Setup(x => x.ListInWindowAsync(
                It.Is<IReadOnlyCollection<SecurityEventType>>(t => t.Contains(SecurityEventType.RoleChanged)),
                null, Since, It.IsAny<CancellationToken>()))
            .ReturnsAsync(actions);

    private static SecurityAuditEventOrigin Action(UserId adminId) =>
        new(adminId, "did something", IpAddress: null, UserAgent: null, SecurityEventType.RoleChanged, Now);

    [Fact]
    public async Task No_signal_below_the_action_count_threshold()
    {
        SetUpActions(Enumerable.Range(0, 19).Select(_ => Action(Admin)).ToArray());
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().BeEmpty();
    }

    [Fact]
    public async Task Medium_signal_at_the_action_count_threshold()
    {
        SetUpActions(Enumerable.Range(0, 20).Select(_ => Action(Admin)).ToArray());
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().ContainSingle().Which.Should().Match<FraudSignal>(
            s => s.FlagType == FraudFlagType.AdminAnomaly && s.Severity == FraudFlagSeverity.Medium && s.UserId == Admin);
    }

    [Fact]
    public async Task Distinct_admins_are_evaluated_independently()
    {
        var otherAdmin = UserId.New();
        var actions = Enumerable.Range(0, 20).Select(_ => Action(Admin)).ToArray();
        var otherActions = new[] { Action(otherAdmin) };
        SetUpActions([.. actions, .. otherActions]);
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().ContainSingle().Which.UserId.Should().Be(Admin);
    }
}
