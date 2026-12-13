using Microsoft.EntityFrameworkCore.Migrations;
using eFinanzer.Common.Models;

#nullable disable

namespace eFinanzer.Migrations
{
    /// <inheritdoc />
    public partial class AddedBudgetIncomePots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BudgetGroups_Key_BudgetId",
                table: "BudgetGroups");

            migrationBuilder.DropColumn(
                name: "ExpectedAmount",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "IsDefault",
                table: "BudgetPotVersions");

            migrationBuilder.RenameColumn(
                name: "ExpenditureAmount",
                table: "BudgetPotVersions",
                newName: "Amount");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:budget_pot_type", "expenditure,income")
                .Annotation("Npgsql:Enum:payment_type", "bank,cash")
                .Annotation("Npgsql:Enum:receipt_position_state", "completed,payable,planned")
                .Annotation("Npgsql:Enum:receipt_type", "budget_installment,carryover,standard")
                .Annotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed")
                .OldAnnotation("Npgsql:Enum:payment_type", "bank,cash")
                .OldAnnotation("Npgsql:Enum:receipt_position_state", "completed,payable,planned")
                .OldAnnotation("Npgsql:Enum:receipt_type", "budget_installment,carryover,standard")
                .OldAnnotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed");

            migrationBuilder.AlterColumn<string>(
                name: "BudgetPotKey",
                table: "Receipts",
                type: "character varying(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(5)",
                oldMaxLength: 5,
                oldNullable: true);

            migrationBuilder.AddColumn<BudgetPotType>(
                name: "Type",
                table: "BudgetPots",
                type: "budget_pot_type",
                nullable: false,
                defaultValue: BudgetPotType.Income);

            migrationBuilder.AddColumn<BudgetPotType>(
                name: "Type",
                table: "BudgetGroups",
                type: "budget_pot_type",
                nullable: false,
                defaultValue: BudgetPotType.Income);

            migrationBuilder.CreateIndex(
                name: "IX_BudgetGroups_Key_BudgetId_Type",
                table: "BudgetGroups",
                columns: new[] { "Key", "BudgetId", "Type" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BudgetGroups_Key_BudgetId_Type",
                table: "BudgetGroups");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "BudgetPots");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "BudgetGroups");

            migrationBuilder.RenameColumn(
                name: "Amount",
                table: "BudgetPotVersions",
                newName: "ExpenditureAmount");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:payment_type", "bank,cash")
                .Annotation("Npgsql:Enum:receipt_position_state", "completed,payable,planned")
                .Annotation("Npgsql:Enum:receipt_type", "budget_installment,carryover,standard")
                .Annotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed")
                .OldAnnotation("Npgsql:Enum:budget_pot_type", "expenditure,income")
                .OldAnnotation("Npgsql:Enum:payment_type", "bank,cash")
                .OldAnnotation("Npgsql:Enum:receipt_position_state", "completed,payable,planned")
                .OldAnnotation("Npgsql:Enum:receipt_type", "budget_installment,carryover,standard")
                .OldAnnotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed");

            migrationBuilder.AlterColumn<string>(
                name: "BudgetPotKey",
                table: "Receipts",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(5)",
                oldMaxLength: 5);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedAmount",
                table: "Budgets",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "IsDefault",
                table: "BudgetPotVersions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_BudgetGroups_Key_BudgetId",
                table: "BudgetGroups",
                columns: new[] { "Key", "BudgetId" },
                unique: true);
        }
    }
}
