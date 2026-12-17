using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eFinanzer.Migrations
{
    /// <inheritdoc />
    public partial class AddedBudgetPotCappingAndApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CappedByBudgetPotKey",
                table: "BudgetPotVersions",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DoReceiptsRequireApproval",
                table: "BudgetPotVersions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_BudgetPotVersions_AccountingUnitKey_FiscalYearKey_CappedByB~",
                table: "BudgetPotVersions",
                columns: new[] { "AccountingUnitKey", "FiscalYearKey", "CappedByBudgetPotKey" });

            migrationBuilder.AddForeignKey(
                name: "FK_BudgetPotVersions_BudgetPots_AccountingUnitKey_FiscalYearK~1",
                table: "BudgetPotVersions",
                columns: new[] { "AccountingUnitKey", "FiscalYearKey", "CappedByBudgetPotKey" },
                principalTable: "BudgetPots",
                principalColumns: new[] { "AccountingUnitKey", "FiscalYearKey", "Key" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BudgetPotVersions_BudgetPots_AccountingUnitKey_FiscalYearK~1",
                table: "BudgetPotVersions");

            migrationBuilder.DropIndex(
                name: "IX_BudgetPotVersions_AccountingUnitKey_FiscalYearKey_CappedByB~",
                table: "BudgetPotVersions");

            migrationBuilder.DropColumn(
                name: "CappedByBudgetPotKey",
                table: "BudgetPotVersions");

            migrationBuilder.DropColumn(
                name: "DoReceiptsRequireApproval",
                table: "BudgetPotVersions");
        }
    }
}
