using MediatR;

namespace CrossLedgerWeb.Application.Fraud;

public sealed record RunFraudDetectionCycleCommand : IRequest<RunFraudDetectionCycleResult>;

public sealed record RunFraudDetectionCycleResult(int SignalCount, int RaisedFlagCount);
