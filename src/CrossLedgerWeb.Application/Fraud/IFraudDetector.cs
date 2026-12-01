namespace CrossLedgerWeb.Application.Fraud;

/// <summary>One independent, individually testable fraud/threat heuristic. Registered as
/// a collection (IEnumerable&lt;IFraudDetector&gt;) and run every tick by
/// RunFraudDetectionCycleCommandHandler - adding a new kind of signal later only means
/// adding a new implementation, never touching the orchestrating handler.</summary>
public interface IFraudDetector
{
    Task<IReadOnlyList<FraudSignal>> DetectAsync(DateTimeOffset since, DateTimeOffset now, CancellationToken cancellationToken);
}
