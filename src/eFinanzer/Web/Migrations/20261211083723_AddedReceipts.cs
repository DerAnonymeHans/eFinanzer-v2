using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using eFinanzer.Common.Models;

#nullable disable

namespace eFinanzer.Migrations
{
    /// <inheritdoc />
    public partial class AddedReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Npgsql can't remove enum labels, so the renamed labels are migrated with raw SQL. The old annotation
            // already has the new labels, so Npgsql only creates the receipt_type enum.
            migrationBuilder.Sql("ALTER TYPE receipt_position_state RENAME VALUE 'spent' TO 'payable';");
            migrationBuilder.Sql("ALTER TYPE receipt_position_state RENAME VALUE 'disbursed' TO 'completed';");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:payment_type", "bank,cash")
                .Annotation("Npgsql:Enum:receipt_position_state", "completed,payable,planned")
                .Annotation("Npgsql:Enum:receipt_type", "budget_installment,carryover,standard")
                .Annotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed")
                .OldAnnotation("Npgsql:Enum:payment_type", "bank,cash")
                .OldAnnotation("Npgsql:Enum:receipt_position_state", "completed,payable,planned")
                .OldAnnotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed");

            migrationBuilder.AddColumn<int>(
                name: "BudgetPotId",
                table: "Receipts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "Receipts",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "CreatorId",
                table: "Receipts",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "Receipts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Number",
                table: "Receipts",
                type: "character varying(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<PaymentType>(
                name: "PaymentType",
                table: "Receipts",
                type: "payment_type",
                nullable: false,
                defaultValue: PaymentType.Bank);

            migrationBuilder.AddColumn<string>(
                name: "Receiver",
                table: "Receipts",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<ReceiptType>(
                name: "Type",
                table: "Receipts",
                type: "receipt_type",
                nullable: false,
                defaultValue: ReceiptType.Standard);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "Receipts",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.CreateTable(
                name: "BudgetGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BudgetId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BudgetGroups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BudgetGroups_Budgets_BudgetId",
                        column: x => x.BudgetId,
                        principalTable: "Budgets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReceiptPositions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReceiptId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric", nullable: false),
                    DepositAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Comment = table.Column<string>(type: "text", nullable: true),
                    State = table.Column<ReceiptPositionState>(type: "receipt_position_state", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceiptPositions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReceiptPositions_Receipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "Receipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "BudgetPots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Expenditure = table.Column<decimal>(type: "numeric", nullable: false),
                    BudgetGroupId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BudgetPots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BudgetPots_BudgetGroups_BudgetGroupId",
                        column: x => x.BudgetGroupId,
                        principalTable: "BudgetGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_BudgetPotId",
                table: "Receipts",
                column: "BudgetPotId");

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_Number_AccountingUnitKey_FiscalYearKey",
                table: "Receipts",
                columns: new[] { "Number", "AccountingUnitKey", "FiscalYearKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BudgetGroups_BudgetId",
                table: "BudgetGroups",
                column: "BudgetId");

            migrationBuilder.CreateIndex(
                name: "IX_BudgetPots_BudgetGroupId",
                table: "BudgetPots",
                column: "BudgetGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_ReceiptPositions_ReceiptId",
                table: "ReceiptPositions",
                column: "ReceiptId");

            migrationBuilder.AddForeignKey(
                name: "FK_Receipts_BudgetPots_BudgetPotId",
                table: "Receipts",
                column: "BudgetPotId",
                principalTable: "BudgetPots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Receipts_BudgetPots_BudgetPotId",
                table: "Receipts");

            migrationBuilder.DropTable(
                name: "BudgetPots");

            migrationBuilder.DropTable(
                name: "ReceiptPositions");

            migrationBuilder.DropTable(
                name: "BudgetGroups");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_BudgetPotId",
                table: "Receipts");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_Number_AccountingUnitKey_FiscalYearKey",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "BudgetPotId",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "CreatorId",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "Number",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "PaymentType",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "Receiver",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "Type",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Receipts");

            // Like in Up: Npgsql only drops the receipt_type enum, the labels are renamed back with raw SQL
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:payment_type", "bank,cash")
                .Annotation("Npgsql:Enum:receipt_position_state", "completed,payable,planned")
                .Annotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed")
                .OldAnnotation("Npgsql:Enum:payment_type", "bank,cash")
                .OldAnnotation("Npgsql:Enum:receipt_position_state", "completed,payable,planned")
                .OldAnnotation("Npgsql:Enum:receipt_type", "budget_installment,carryover,standard")
                .OldAnnotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed");

            migrationBuilder.Sql("ALTER TYPE receipt_position_state RENAME VALUE 'payable' TO 'spent';");
            migrationBuilder.Sql("ALTER TYPE receipt_position_state RENAME VALUE 'completed' TO 'disbursed';");
        }
    }
}
