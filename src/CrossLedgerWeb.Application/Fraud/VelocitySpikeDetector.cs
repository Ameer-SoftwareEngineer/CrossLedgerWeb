using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.Fraud;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Fraud;

/// <summary>Flags a Customer-kind wallet with an unusually large burst of outbound
/// transfers/payouts/top-ups - the only detector that ever identifies a WalletId, and so
/// the only one whose High-severity signal can auto-freeze a wallet (the other three key
/// off UserId/IP and only ever revoke trusted devices).</summary>
public sealed class VelocitySpikeDetector : IFraudDetector
{
    private readonly ILedgerEntryReader _ledgerEntries;
    private readonly IOptions<FraudDetectionOptions> _options;

    public VelocitySpikeDetector(ILedgerEntryReader ledgerEntries, IOptions<FraudDetectionOptions> options)
    {
        _ledgerEntries = ledgerEntries;
        _options = options;
    }

    public async Task<IReadOnlyList<FraudSignal>> DetectAsync(DateTimeOffset since, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var activity = await _ledgerEntries.ListOutboundActivitySinceAsync(since, cancellationToken);
        if (activity.Count == 0)
            return [];

        var options = _options.Value;
        var signals = new List<FraudSignal>();

        foreach (var group in activity.GroupBy(a => a.WalletId))
        {
            var entries = group.ToList();
            var count = entries.Count;
            var sum = entries.Sum(e => e.Amount);
            if (count < options.VelocitySpikeTransferCount && sum < options.VelocitySpikeAmount)
                continue;

            var isHigh = count >= options.VelocitySpikeTransferCount * options.VelocitySpikeHighSeverityMultiplier
                || sum >= options.VelocitySpikeAmount * options.VelocitySpikeHighSeverityMultiplier;

            signals.Add(new FraudSignal(
                FraudFlagType.VelocitySpike, isHigh ? FraudFlagSeverity.High : FraudFlagSeverity.Medium,
                $"{count} outbound transfers totalling {sum:F2} {entries[0].CurrencyCode} in the last {(now - since).TotalMinutes:F0} minutes.",
                entries[0].OwnerId, group.Key, SourceIpAddress: null));
        }

        return signals;
    }
}
