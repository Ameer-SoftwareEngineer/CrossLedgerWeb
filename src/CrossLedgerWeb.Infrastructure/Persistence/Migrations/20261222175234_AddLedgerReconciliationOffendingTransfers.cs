using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrossLedgerWeb.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// usp_ReconcileLedger previously only told an admin a currency, somewhere, was off by
    /// some amount - no lead on which wallet or transfer to actually investigate. Every
    /// legitimate transfer's own entries sum to zero per currency
    /// (LedgerInvariants.AssertZeroSumPerCurrency, enforced at posting time), so a
    /// currency-wide imbalance is always traceable to specific transfers whose own entries
    /// don't net to zero - this adds a second result set listing exactly those, computed
    /// only once a currency is already known to be imbalanced.
    /// </summary>
    public partial class AddLedgerReconciliationOffendingTransfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE OR ALTER PROCEDURE dbo.usp_ReconcileLedger
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Imbalances TABLE (CurrencyCode NVARCHAR(3) PRIMARY KEY, NetAmount DECIMAL(19, 4));
    DECLARE @TransferImbalances TABLE (TransferId UNIQUEIDENTIFIER, CurrencyCode NVARCHAR(3), NetAmount DECIMAL(19, 4));

    INSERT INTO @Imbalances (CurrencyCode, NetAmount)
    SELECT
        CurrencyCode,
        SUM(CASE Direction WHEN 'Credit' THEN Amount WHEN 'Debit' THEN -Amount END) AS NetAmount
    FROM dbo.LedgerEntries
    GROUP BY CurrencyCode
    HAVING SUM(CASE Direction WHEN 'Credit' THEN Amount WHEN 'Debit' THEN -Amount END) <> 0;

    IF EXISTS (SELECT 1 FROM @Imbalances)
    BEGIN
        INSERT INTO @TransferImbalances (TransferId, CurrencyCode, NetAmount)
        SELECT
            TransferId,
            CurrencyCode,
            SUM(CASE Direction WHEN 'Credit' THEN Amount WHEN 'Debit' THEN -Amount END) AS NetAmount
        FROM dbo.LedgerEntries
        WHERE CurrencyCode IN (SELECT CurrencyCode FROM @Imbalances)
        GROUP BY TransferId, CurrencyCode
        HAVING SUM(CASE Direction WHEN 'Credit' THEN Amount WHEN 'Debit' THEN -Amount END) <> 0;
    END

    SELECT CurrencyCode, NetAmount FROM @Imbalances;
    SELECT TransferId, CurrencyCode, NetAmount FROM @TransferImbalances;

    IF EXISTS (SELECT 1 FROM @Imbalances)
        THROW 50004, 'LEDGER_IMBALANCE', 1;
END");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
CREATE OR ALTER PROCEDURE dbo.usp_ReconcileLedger
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Imbalances TABLE (CurrencyCode NVARCHAR(3) PRIMARY KEY, NetAmount DECIMAL(19, 4));

    INSERT INTO @Imbalances (CurrencyCode, NetAmount)
    SELECT
        CurrencyCode,
        SUM(CASE Direction WHEN 'Credit' THEN Amount WHEN 'Debit' THEN -Amount END) AS NetAmount
    FROM dbo.LedgerEntries
    GROUP BY CurrencyCode
    HAVING SUM(CASE Direction WHEN 'Credit' THEN Amount WHEN 'Debit' THEN -Amount END) <> 0;

    SELECT CurrencyCode, NetAmount FROM @Imbalances;

    IF EXISTS (SELECT 1 FROM @Imbalances)
        THROW 50004, 'LEDGER_IMBALANCE', 1;
END");
        }
    }
}
