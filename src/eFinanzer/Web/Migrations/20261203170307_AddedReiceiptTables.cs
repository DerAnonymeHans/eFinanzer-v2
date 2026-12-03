using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace eFinanzer.Migrations
{
    /// <inheritdoc />
    public partial class AddedReiceiptTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BudgetPotId",
                table: "Receipts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "CreatorEmail",
                table: "Receipts",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "Receipts",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateOnly>(
                name: "ReceiptCreated",
                table: "Receipts",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.AddColumn<string>(
                name: "Receiver",
                table: "Receipts",
                type: "jsonb",
                nullable: true);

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
                    Amount = table.Column<decimal>(type: "numeric", nullable: false),
                    DepositAmount = table.Column<decimal>(type: "numeric", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false)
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

            migrationBuilder.DropColumn(
                name: "BudgetPotId",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "CreatorEmail",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "ReceiptCreated",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "Receiver",
                table: "Receipts");
        }
    }
}
