namespace CrossLedgerWeb.Integration.Tests.TestSupport;

/// <summary>A [Fact] that skips (rather than fails) when LocalDbAvailability.IsAvailable
/// is false - evaluated once, at discovery/construction time, which is when xUnit reads
/// the Skip property.</summary>
public sealed class CrossLedgerApiFactoryFactAttribute : FactAttribute
{
    public CrossLedgerApiFactoryFactAttribute()
    {
        if (!LocalDbAvailability.IsAvailable)
            Skip = "SQL Server LocalDB is not reachable in this environment.";
    }
}
