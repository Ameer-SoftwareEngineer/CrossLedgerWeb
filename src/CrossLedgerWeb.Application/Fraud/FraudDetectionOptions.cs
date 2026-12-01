namespace CrossLedgerWeb.Application.Fraud;

/// <summary>Lives in Application, not Infrastructure, for the same reason
/// CardIssuingOptions does (see its own doc comment) - the four detectors and the
/// orchestrating handler are all Application-layer and need these values directly;
/// Infrastructure still binds this exact type via services.Configure.</summary>
public sealed class FraudDetectionOptions
{
    public const string SectionName = "Fraud";

    /// <summary>How often FraudMonitoringBackgroundService ticks.</summary>
    public int DetectionIntervalMinutes { get; set; } = 2;

    /// <summary>Deliberately wider than DetectionIntervalMinutes so a slow or failed tick
    /// never opens a gap - the resulting overlap is safe, not wasteful, because
    /// IFraudFlagRepository.HasOpenFlagAsync dedups before any signal becomes a second
    /// FraudFlag row for the same underlying activity.</summary>
    public int LookbackWindowMinutes { get; set; } = 10;

    /// <summary>ImpossibleTravelDetector: two successful logins from different countries
    /// closer together than this are flagged. A coarse country-level heuristic, not real
    /// distance/speed physics (see IGeoIpLookupService's own doc comment).</summary>
    public int ImpossibleTravelWindowHours { get; set; } = 3;

    public int VelocitySpikeTransferCount { get; set; } = 5;
    public decimal VelocitySpikeAmount { get; set; } = 5000m;

    /// <summary>A wallet whose count or sum exceeds its threshold by this multiple is
    /// High severity (auto-freeze); otherwise Medium (visibility only).</summary>
    public decimal VelocitySpikeHighSeverityMultiplier { get; set; } = 2.0m;

    public int CredentialStuffingDistinctAccounts { get; set; } = 5;
    public int AdminAnomalyActionCount { get; set; } = 20;
}
