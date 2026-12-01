using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Domain.Fraud;
using CrossLedgerWeb.Domain.Security;
using CrossLedgerWeb.Domain.ValueObjects;
using CrossLedgerWeb.Domain.Wallets;
using MediatR;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Application.Fraud;

/// <summary>Runs every detector once, raises a FraudFlag for each signal that isn't
/// already open (IFraudFlagRepository.HasOpenFlagAsync is the dedup/checkpoint
/// substitute - see the type's own doc comment), and for a High-severity signal, acts:
/// revokes the implicated user's active trusted devices (forces full 2FA on their next
/// login - this IS "forcing step-up on a risky login": RequireStepUpFilter already fails
/// closed on a missing/invalid token, so there is no new enforcement to build, only a way
/// to revoke existing trust) and, only when the signal identifies a WalletId (only
/// VelocitySpikeDetector ever does, and only ever for a Customer-kind wallet - see
/// ILedgerEntryReader.ListOutboundActivitySinceAsync's own doc comment for why that
/// matters), freezes it.
///
/// SaveChangesAsync is called once per signal, not once for the whole cycle:
/// ISecurityAuditLogRepository.RecordAsync already saves immediately (by design), so
/// without this, a crash partway through a multi-signal cycle could leave an audit row
/// claiming an action (e.g. "wallet frozen") that the rest of that signal's changes never
/// actually committed.</summary>
public sealed class RunFraudDetectionCycleCommandHandler : IRequestHandler<RunFraudDetectionCycleCommand, RunFraudDetectionCycleResult>
{
    private static readonly IReadOnlyDictionary<FraudFlagType, SecurityEventType> FlaggedEventTypes = new Dictionary<FraudFlagType, SecurityEventType>
    {
        [FraudFlagType.ImpossibleTravel] = SecurityEventType.ImpossibleTravelFlagged,
        [FraudFlagType.VelocitySpike] = SecurityEventType.VelocitySpikeFlagged,
        [FraudFlagType.CredentialStuffing] = SecurityEventType.CredentialStuffingFlagged,
        [FraudFlagType.AdminAnomaly] = SecurityEventType.AdminActionAnomalyFlagged,
    };

    private readonly IEnumerable<IFraudDetector> _detectors;
    private readonly IFraudFlagRepository _fraudFlags;
    private readonly ITrustedDeviceRepository _trustedDevices;
    private readonly IWalletRepository _wallets;
    private readonly ISecurityAuditLogRepository _auditLog;
    private readonly IFraudAlertBroadcaster _broadcaster;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly IOptions<FraudDetectionOptions> _options;

    public RunFraudDetectionCycleCommandHandler(
        IEnumerable<IFraudDetector> detectors,
        IFraudFlagRepository fraudFlags,
        ITrustedDeviceRepository trustedDevices,
        IWalletRepository wallets,
        ISecurityAuditLogRepository auditLog,
        IFraudAlertBroadcaster broadcaster,
        IUnitOfWork unitOfWork,
        IClock clock,
        IOptions<FraudDetectionOptions> options)
    {
        _detectors = detectors;
        _fraudFlags = fraudFlags;
        _trustedDevices = trustedDevices;
        _wallets = wallets;
        _auditLog = auditLog;
        _broadcaster = broadcaster;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _options = options;
    }

    public async Task<RunFraudDetectionCycleResult> Handle(RunFraudDetectionCycleCommand request, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var since = now - TimeSpan.FromMinutes(_options.Value.LookbackWindowMinutes);

        var signals = new List<FraudSignal>();
        foreach (var detector in _detectors)
            signals.AddRange(await detector.DetectAsync(since, now, cancellationToken));

        var raisedCount = 0;
        foreach (var signal in signals)
        {
            var alreadyOpen = await _fraudFlags.HasOpenFlagAsync(
                signal.FlagType, signal.UserId, signal.WalletId, signal.SourceIpAddress, cancellationToken);
            if (alreadyOpen)
                continue;

            var flag = new FraudFlag(
                FraudFlagId.New(), signal.FlagType, signal.Severity, signal.Reason, now, signal.UserId, signal.WalletId, signal.SourceIpAddress);
            _fraudFlags.Add(flag);

            await _auditLog.RecordAsync(
                new SecurityAuditEvent(
                    SecurityAuditEventId.New(), signal.UserId, signal.Reason, FlaggedEventTypes[signal.FlagType],
                    succeeded: true, failureReason: null, ipAddress: signal.SourceIpAddress, userAgent: null, occurredAt: now),
                cancellationToken);

            if (signal.Severity == FraudFlagSeverity.High)
            {
                if (signal.UserId is { } userId && await RevokeActiveTrustedDevicesAsync(userId, now, cancellationToken))
                    flag.RecordAutoAction("TrustedDevicesRevoked");

                if (signal.WalletId is { } walletId && await FreezeWalletAsync(walletId, signal.Reason, now, cancellationToken))
                    flag.RecordAutoAction("WalletFrozen");
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);

            await _broadcaster.BroadcastAsync(
                new FraudFlagRaisedNotification(
                    flag.Id.Value, flag.FlagType.ToString(), flag.Severity.ToString(), flag.Reason,
                    flag.UserId?.Value, flag.WalletId?.Value, flag.RaisedAt),
                cancellationToken);

            raisedCount++;
        }

        return new RunFraudDetectionCycleResult(signals.Count, raisedCount);
    }

    private async Task<bool> RevokeActiveTrustedDevicesAsync(UserId userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var devices = await _trustedDevices.GetByUserIdAsync(userId, cancellationToken);
        var activeDevices = devices.Where(d => d.IsActive(now)).ToList();
        if (activeDevices.Count == 0)
            return false;

        foreach (var device in activeDevices)
        {
            device.Revoke(now);
            await _auditLog.RecordAsync(
                new SecurityAuditEvent(
                    SecurityAuditEventId.New(), userId, device.DeviceLabel, SecurityEventType.TrustedDeviceRevoked,
                    succeeded: true, failureReason: "FraudFlagAutoAction", ipAddress: null, userAgent: null, occurredAt: now),
                cancellationToken);
        }

        return true;
    }

    private async Task<bool> FreezeWalletAsync(WalletId walletId, string reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var wallet = await _wallets.GetByIdAsync(walletId, cancellationToken);
        if (wallet is null || wallet.Status == WalletStatus.Frozen)
            return false;

        wallet.Freeze(reason, now);
        await _auditLog.RecordAsync(
            new SecurityAuditEvent(
                SecurityAuditEventId.New(), wallet.OwnerId, walletId.ToString(), SecurityEventType.WalletAutoFrozen,
                succeeded: true, failureReason: null, ipAddress: null, userAgent: null, occurredAt: now),
            cancellationToken);

        return true;
    }
}
