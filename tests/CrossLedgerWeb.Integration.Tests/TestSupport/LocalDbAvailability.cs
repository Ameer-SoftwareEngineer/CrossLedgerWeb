using Microsoft.Data.SqlClient;

namespace CrossLedgerWeb.Integration.Tests.TestSupport;

/// <summary>A handful of tests need a real SQL Server to exercise behavior nothing else
/// in this codebase can stand in for: stored procedures (usp_CheckTransferLimits and
/// friends, read via a raw SqlConnection that bypasses EF Core entirely - see
/// LedgerEntryReader/TransferLimitsReader) and real RowVersion optimistic-concurrency
/// conflicts under genuinely concurrent writers. SQLite (this project's usual
/// integration-test stand-in) can do neither. LocalDB is present and used here on a
/// Windows dev machine; CI runs on ubuntu-latest, where it is not - rather than fail
/// there, CrossLedgerApiFactoryFact skips, same spirit as this codebase's own documented
/// choice to leave the Dapper-based raw-SQL readers with no SQLite coverage rather than
/// force a translation that doesn't exist.</summary>
public static class LocalDbAvailability
{
    public static bool IsAvailable { get; } = Check();

    private static bool Check()
    {
        try
        {
            using var connection = new SqlConnection("Server=(localdb)\\mssqllocaldb;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=3");
            connection.Open();
            return true;
        }
        catch
        {
            return false;
        }
    }
}
