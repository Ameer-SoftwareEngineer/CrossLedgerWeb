using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrossLedgerWeb.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFraudMonitoringAndWalletFreeze : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SecurityAuditEvents_UserId",
                table: "SecurityAuditEvents");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FrozenAt",
                table: "Wallets",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FrozenReason",
                table: "Wallets",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "Wallets",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.CreateTable(
                name: "FraudFlags",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    WalletId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SourceIpAddress = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    FlagType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Severity = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    RaisedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ResolvedByAdminId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResolutionNotes = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    AutoActionTaken = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FraudFlags", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SecurityAuditEvents_UserId_OccurredAt",
                table: "SecurityAuditEvents",
                columns: new[] { "UserId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FraudFlags_RaisedAt",
                table: "FraudFlags",
                column: "RaisedAt");

            migrationBuilder.CreateIndex(
                name: "IX_FraudFlags_Status",
                table: "FraudFlags",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_FraudFlags_UserId",
                table: "FraudFlags",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_FraudFlags_WalletId",
                table: "FraudFlags",
                column: "WalletId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FraudFlags");

            migrationBuilder.DropIndex(
                name: "IX_SecurityAuditEvents_UserId_OccurredAt",
                table: "SecurityAuditEvents");

            migrationBuilder.DropColumn(
                name: "FrozenAt",
                table: "Wallets");

            migrationBuilder.DropColumn(
                name: "FrozenReason",
                table: "Wallets");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "Wallets");

            migrationBuilder.CreateIndex(
                name: "IX_SecurityAuditEvents_UserId",
                table: "SecurityAuditEvents",
                column: "UserId");
        }
    }
}
