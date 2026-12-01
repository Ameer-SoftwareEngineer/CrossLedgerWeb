using CrossLedgerWeb.Application.Fraud;
using MediatR;
using Microsoft.Extensions.Options;

namespace CrossLedgerWeb.Api.BackgroundJobs;

/// <summary>The fraud/threat-monitoring agent's clock - same PeriodicTimer + per-tick DI
/// scope shape as LedgerReconciliationBackgroundService, interval read from
/// FraudDetectionOptions rather than a hardcoded constant since every other threshold
/// this feature uses is already config-driven.</summary>
public sealed class FraudMonitoringBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<FraudDetectionOptions> _options;
    private readonly ILogger<FraudMonitoringBackgroundService> _logger;

    public FraudMonitoringBackgroundService(
        IServiceScopeFactory scopeFactory, IOptions<FraudDetectionOptions> options, ILogger<FraudMonitoringBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(_options.Value.DetectionIntervalMinutes));
        do
        {
            await RunOnceAsync(stoppingToken);
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            var result = await mediator.Send(new RunFraudDetectionCycleCommand(), cancellationToken);

            if (result.RaisedFlagCount > 0)
            {
                _logger.LogWarning(
                    "Fraud detection cycle raised {RaisedFlagCount} new flag(s) out of {SignalCount} signal(s).",
                    result.RaisedFlagCount, result.SignalCount);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A failed cycle (DB hiccup, GeoIP outage, etc.) never stops future cycles -
            // it just sits out this tick and tries again on the next one, same as
            // LedgerReconciliationBackgroundService and FxRateBroadcastService.
            _logger.LogWarning(ex, "Fraud detection cycle failed.");
        }
    }
}
