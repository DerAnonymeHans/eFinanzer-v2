using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace eFinanzer.Migrations
{
    /// <inheritdoc />
    public partial class ExpanedBudgets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BudgetPots_BudgetGroups_BudgetGroupId",
                table: "BudgetPots");

            migrationBuilder.DropForeignKey(
                name: "FK_Receipts_BudgetPots_BudgetPotId",
                table: "Receipts");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_AccountingUnitKey_FiscalYearKey",
                table: "Receipts");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_BudgetPotId",
                table: "Receipts");

            migrationBuilder.DropPrimaryKey(
                name: "PK_BudgetPots",
                table: "BudgetPots");

            migrationBuilder.DropIndex(
                name: "IX_BudgetPots_BudgetGroupId",
                table: "BudgetPots");

            migrationBuilder.DropColumn(
                name: "BudgetPotId",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "Id",
                table: "BudgetPots");

            migrationBuilder.DropColumn(
                name: "BudgetGroupId",
                table: "BudgetPots");

            migrationBuilder.DropColumn(
                name: "Expenditure",
                table: "BudgetPots");

            migrationBuilder.AddColumn<string>(
                name: "BudgetPotKey",
                table: "Receipts",
                type: "character varying(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ApprovalComment",
                table: "Budgets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApprovedAt",
                table: "Budgets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "Budgets",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "CreatorId",
                table: "Budgets",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "Budgets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedAmount",
                table: "Budgets",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Key",
                table: "Budgets",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SetApprovedBy",
                table: "Budgets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Title",
                table: "Budgets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ValidFrom",
                table: "Budgets",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AccountingUnitKey",
                table: "BudgetPots",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "FiscalYearKey",
                table: "BudgetPots",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Key",
                table: "BudgetPots",
                type: "character varying(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "BudgetGroups",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Key",
                table: "BudgetGroups",
                type: "character varying(5)",
                maxLength: 5,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "BudgetGroups",
                type: "text",
                nullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_BudgetPots",
                table: "BudgetPots",
                columns: new[] { "AccountingUnitKey", "FiscalYearKey", "Key" });

            migrationBuilder.CreateTable(
                name: "BudgetPotVersions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BudgetPotKey = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    FiscalYearKey = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    AccountingUnitKey = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    ExpenditureAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    BudgetGroupId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BudgetPotVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BudgetPotVersions_AccountingUnits_AccountingUnitKey",
                        column: x => x.AccountingUnitKey,
                        principalTable: "AccountingUnits",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BudgetPotVersions_BudgetGroups_BudgetGroupId",
                        column: x => x.BudgetGroupId,
                        principalTable: "BudgetGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_BudgetPotVersions_BudgetPots_AccountingUnitKey_FiscalYearKe~",
                        columns: x => new { x.AccountingUnitKey, x.FiscalYearKey, x.BudgetPotKey },
                        principalTable: "BudgetPots",
                        principalColumns: new[] { "AccountingUnitKey", "FiscalYearKey", "Key" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BudgetPotVersions_FiscalYears_AccountingUnitKey_FiscalYearK~",
                        columns: x => new { x.AccountingUnitKey, x.FiscalYearKey },
                        principalTable: "FiscalYears",
                        principalColumns: new[] { "AccountingUnitKey", "Key" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_AccountingUnitKey_FiscalYearKey_BudgetPotKey",
                table: "Receipts",
                columns: new[] { "AccountingUnitKey", "FiscalYearKey", "BudgetPotKey" });

            migrationBuilder.CreateIndex(
                name: "IX_Budgets_Key_AccountingUnitKey_FiscalYearKey",
                table: "Budgets",
                columns: new[] { "Key", "AccountingUnitKey", "FiscalYearKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BudgetGroups_Key_BudgetId",
                table: "BudgetGroups",
                columns: new[] { "Key", "BudgetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BudgetPotVersions_AccountingUnitKey_FiscalYearKey_BudgetPot~",
                table: "BudgetPotVersions",
                columns: new[] { "AccountingUnitKey", "FiscalYearKey", "BudgetPotKey" });

            migrationBuilder.CreateIndex(
                name: "IX_BudgetPotVersions_BudgetGroupId",
                table: "BudgetPotVersions",
                column: "BudgetGroupId");

            migrationBuilder.AddForeignKey(
                name: "FK_BudgetPots_AccountingUnits_AccountingUnitKey",
                table: "BudgetPots",
                column: "AccountingUnitKey",
                principalTable: "AccountingUnits",
                principalColumn: "Key",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_BudgetPots_FiscalYears_AccountingUnitKey_FiscalYearKey",
                table: "BudgetPots",
                columns: new[] { "AccountingUnitKey", "FiscalYearKey" },
                principalTable: "FiscalYears",
                principalColumns: new[] { "AccountingUnitKey", "Key" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Receipts_BudgetPots_AccountingUnitKey_FiscalYearKey_BudgetP~",
                table: "Receipts",
                columns: new[] { "AccountingUnitKey", "FiscalYearKey", "BudgetPotKey" },
                principalTable: "BudgetPots",
                principalColumns: new[] { "AccountingUnitKey", "FiscalYearKey", "Key" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BudgetPots_AccountingUnits_AccountingUnitKey",
                table: "BudgetPots");

            migrationBuilder.DropForeignKey(
                name: "FK_BudgetPots_FiscalYears_AccountingUnitKey_FiscalYearKey",
                table: "BudgetPots");

            migrationBuilder.DropForeignKey(
                name: "FK_Receipts_BudgetPots_AccountingUnitKey_FiscalYearKey_BudgetP~",
                table: "Receipts");

            migrationBuilder.DropTable(
                name: "BudgetPotVersions");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_AccountingUnitKey_FiscalYearKey_BudgetPotKey",
                table: "Receipts");

            migrationBuilder.DropIndex(
                name: "IX_Budgets_Key_AccountingUnitKey_FiscalYearKey",
                table: "Budgets");

            migrationBuilder.DropPrimaryKey(
                name: "PK_BudgetPots",
                table: "BudgetPots");

            migrationBuilder.DropIndex(
                name: "IX_BudgetGroups_Key_BudgetId",
                table: "BudgetGroups");

            migrationBuilder.DropColumn(
                name: "BudgetPotKey",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "ApprovalComment",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "CreatorId",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "ExpectedAmount",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "Key",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "SetApprovedBy",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "Title",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "ValidFrom",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "AccountingUnitKey",
                table: "BudgetPots");

            migrationBuilder.DropColumn(
                name: "FiscalYearKey",
                table: "BudgetPots");

            migrationBuilder.DropColumn(
                name: "Key",
                table: "BudgetPots");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "BudgetGroups");

            migrationBuilder.DropColumn(
                name: "Key",
                table: "BudgetGroups");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "BudgetGroups");

            migrationBuilder.AddColumn<int>(
                name: "BudgetPotId",
                table: "Receipts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Id",
                table: "BudgetPots",
                type: "integer",
                nullable: false,
                defaultValue: 0)
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

            migrationBuilder.AddColumn<int>(
                name: "BudgetGroupId",
                table: "BudgetPots",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "Expenditure",
                table: "BudgetPots",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddPrimaryKey(
                name: "PK_BudgetPots",
                table: "BudgetPots",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_AccountingUnitKey_FiscalYearKey",
                table: "Receipts",
                columns: new[] { "AccountingUnitKey", "FiscalYearKey" });

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_BudgetPotId",
                table: "Receipts",
                column: "BudgetPotId");

            migrationBuilder.CreateIndex(
                name: "IX_BudgetPots_BudgetGroupId",
                table: "BudgetPots",
                column: "BudgetGroupId");

            migrationBuilder.AddForeignKey(
                name: "FK_BudgetPots_BudgetGroups_BudgetGroupId",
                table: "BudgetPots",
                column: "BudgetGroupId",
                principalTable: "BudgetGroups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Receipts_BudgetPots_BudgetPotId",
                table: "Receipts",
                column: "BudgetPotId",
                principalTable: "BudgetPots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
