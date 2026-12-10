using System;
using Microsoft.EntityFrameworkCore.Migrations;
using eFinanzer.Common.Models;

#nullable disable

namespace eFinanzer.Migrations
{
    /// <inheritdoc />
    public partial class AddedReceiptNumberAndEnums : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReceiptCreated",
                table: "Receipts");

            migrationBuilder.RenameColumn(
                name: "CreatorEmail",
                table: "Receipts",
                newName: "Number");

            // Npgsql can't remove enum labels, so the renamed labels are migrated with raw SQL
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

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Receipts",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text");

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

            migrationBuilder.AddColumn<PaymentType>(
                name: "PaymentType",
                table: "Receipts",
                type: "payment_type",
                nullable: false,
                defaultValue: PaymentType.Bank);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "Receipts",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<string>(
                name: "Comment",
                table: "ReceiptPositions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "ReceiptPositions",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<ReceiptPositionState>(
                name: "State",
                table: "ReceiptPositions",
                type: "receipt_position_state",
                nullable: false,
                defaultValue: ReceiptPositionState.Planned);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "ReceiptPositions",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_Number_AccountingUnitKey_FiscalYearKey",
                table: "Receipts",
                columns: new[] { "Number", "AccountingUnitKey", "FiscalYearKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Receipts_Number_AccountingUnitKey_FiscalYearKey",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "CreatorId",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "PaymentType",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "Comment",
                table: "ReceiptPositions");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "ReceiptPositions");

            migrationBuilder.DropColumn(
                name: "State",
                table: "ReceiptPositions");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "ReceiptPositions");

            migrationBuilder.RenameColumn(
                name: "Number",
                table: "Receipts",
                newName: "CreatorEmail");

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

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Receipts",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ReceiptCreated",
                table: "Receipts",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));
        }
    }
}
