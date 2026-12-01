using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Fraud;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.ValueObjects;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;

namespace CrossLedgerWeb.Application.Tests.Fraud;

public class VelocitySpikeDetectorTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Since = Now.AddMinutes(-10);
    private static readonly WalletId Wallet = WalletId.New();
    private static readonly UserId Owner = UserId.New();

    private readonly Mock<ILedgerEntryReader> _ledgerEntries = new();
    private readonly FraudDetectionOptions _options = new() { VelocitySpikeTransferCount = 5, VelocitySpikeAmount = 5000m, VelocitySpikeHighSeverityMultiplier = 2.0m };

    private VelocitySpikeDetector CreateDetector() => new(_ledgerEntries.Object, Options.Create(_options));

    private void SetUpActivity(params OutboundLedgerActivity[] activity) =>
        _ledgerEntries.Setup(x => x.ListOutboundActivitySinceAsync(Since, It.IsAny<CancellationToken>())).ReturnsAsync(activity);

    private static OutboundLedgerActivity Entry(decimal amount) => new(Wallet, Owner, amount, "USD", Now);

    [Fact]
    public async Task No_signal_below_both_thresholds()
    {
        SetUpActivity(Entry(100m), Entry(100m));
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().BeEmpty();
    }

    [Fact]
    public async Task Medium_signal_when_the_transfer_count_threshold_is_met_but_not_doubled()
    {
        SetUpActivity(Entry(10m), Entry(10m), Entry(10m), Entry(10m), Entry(10m)); // 5 transfers, well under the amount threshold
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().ContainSingle().Which.Should().Match<FraudSignal>(
            s => s.FlagType == FraudFlagType.VelocitySpike && s.Severity == FraudFlagSeverity.Medium && s.WalletId == Wallet && s.UserId == Owner);
    }

    [Fact]
    public async Task High_signal_when_the_transfer_count_threshold_is_exceeded_by_the_configured_multiplier()
    {
        var entries = Enumerable.Range(0, 10).Select(_ => Entry(10m)).ToArray(); // 10 transfers = 5 * 2.0
        SetUpActivity(entries);
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().ContainSingle().Which.Severity.Should().Be(FraudFlagSeverity.High);
    }

    [Fact]
    public async Task High_signal_when_the_amount_threshold_is_exceeded_by_the_configured_multiplier_even_with_few_transfers()
    {
        SetUpActivity(Entry(11_000m)); // one transfer, well over 5000 * 2.0
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().ContainSingle().Which.Severity.Should().Be(FraudFlagSeverity.High);
    }

    [Fact]
    public async Task Separate_wallets_are_evaluated_independently()
    {
        var otherWallet = WalletId.New();
        var entries = Enumerable.Range(0, 10).Select(_ => Entry(10m)).ToArray();
        var otherEntries = new[] { new OutboundLedgerActivity(otherWallet, UserId.New(), 10m, "USD", Now) };
        SetUpActivity([.. entries, .. otherEntries]);
        var detector = CreateDetector();

        var signals = await detector.DetectAsync(Since, Now, CancellationToken.None);

        signals.Should().ContainSingle().Which.WalletId.Should().Be(Wallet);
    }
}
