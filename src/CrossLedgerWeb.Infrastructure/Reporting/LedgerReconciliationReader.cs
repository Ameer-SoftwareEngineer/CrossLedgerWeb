using System.Data;
using CrossLedgerWeb.Application.Abstractions;
using CrossLedgerWeb.Application.Admin;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace CrossLedgerWeb.Infrastructure.Reporting;

/// <summary>Calls dbo.usp_ReconcileLedger (source in
/// db/procedures/usp_ReconcileLedger.sql) through Dapper, same as the other readers in this
/// folder.</summary>
public sealed class LedgerReconciliationReader : ILedgerReconciliationReader
{
    private readonly string _connectionString;

    public LedgerReconciliationReader(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Missing 'Default' connection string.");
    }

    public async Task<IReadOnlyList<LedgerImbalance>> ReconcileAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);

        try
        {
            using var multi = await connection.QueryMultipleAsync(new CommandDefinition(
                "dbo.usp_ReconcileLedger", commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));

            var currencyRows = (await multi.ReadAsync<LedgerImbalanceRow>()).ToList();
            var transferRows = (await multi.ReadAsync<TransferImbalanceRow>()).ToList();

            return Combine(currencyRows, transferRows);
        }
        catch (SqlException ex) when (ex.Number == 50004)
        {
            // usp_ReconcileLedger both returns the offending rows AND throws 50004 once
            // it finds any, so a scheduled caller can both log the detail and treat a
            // non-zero exit as an incident. If the driver surfaces that THROW before
            // Dapper finishes materializing the result sets, re-read the same aggregation
            // directly so this still reports which currencies and transfers are
            // unbalanced rather than just the fact that something is wrong.
            var currencyRows = (await connection.QueryAsync<LedgerImbalanceRow>(new CommandDefinition(
                """
                SELECT CurrencyCode, SUM(CASE Direction WHEN 'Credit' THEN Amount WHEN 'Debit' THEN -Amount END) AS NetAmount
                FROM dbo.LedgerEntries
                GROUP BY CurrencyCode
                HAVING SUM(CASE Direction WHEN 'Credit' THEN Amount WHEN 'Debit' THEN -Amount END) <> 0
                """,
                cancellationToken: cancellationToken))).ToList();

            var offendingCurrencies = currencyRows.Select(r => r.CurrencyCode).ToList();

            var transferRows = offendingCurrencies.Count == 0
                ? new List<TransferImbalanceRow>()
                : (await connection.QueryAsync<TransferImbalanceRow>(new CommandDefinition(
                    """
                    SELECT TransferId, CurrencyCode, SUM(CASE Direction WHEN 'Credit' THEN Amount WHEN 'Debit' THEN -Amount END) AS NetAmount
                    FROM dbo.LedgerEntries
                    WHERE CurrencyCode IN @OffendingCurrencies
                    GROUP BY TransferId, CurrencyCode
                    HAVING SUM(CASE Direction WHEN 'Credit' THEN Amount WHEN 'Debit' THEN -Amount END) <> 0
                    """,
                    new { OffendingCurrencies = offendingCurrencies },
                    cancellationToken: cancellationToken))).ToList();

            return Combine(currencyRows, transferRows);
        }
    }

    private static List<LedgerImbalance> Combine(List<LedgerImbalanceRow> currencyRows, List<TransferImbalanceRow> transferRows)
    {
        var transfersByCurrency = transferRows
            .GroupBy(t => t.CurrencyCode)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<TransferImbalance>)g.Select(t => new TransferImbalance(t.TransferId, t.NetAmount)).ToList());

        return currencyRows
            .Select(r => new LedgerImbalance(
                r.CurrencyCode, r.NetAmount, transfersByCurrency.GetValueOrDefault(r.CurrencyCode, Array.Empty<TransferImbalance>())))
            .ToList();
    }

    private sealed record LedgerImbalanceRow(string CurrencyCode, decimal NetAmount);
    private sealed record TransferImbalanceRow(Guid TransferId, string CurrencyCode, decimal NetAmount);
}
