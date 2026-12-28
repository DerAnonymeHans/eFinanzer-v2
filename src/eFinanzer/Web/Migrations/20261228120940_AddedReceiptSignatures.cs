using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using eFinanzer.Common.Models;

#nullable disable

namespace eFinanzer.Migrations
{
    /// <inheritdoc />
    public partial class AddedReceiptSignatures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:budget_pot_type", "expenditure,income")
                .Annotation("Npgsql:Enum:payment_type", "bank,cash")
                .Annotation("Npgsql:Enum:receipt_document_type", "cash_payment_order,receipt")
                .Annotation("Npgsql:Enum:receipt_position_state", "booked,payable,planned")
                .Annotation("Npgsql:Enum:receipt_type", "budget_installment,carryover,standard")
                .Annotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed")
                .OldAnnotation("Npgsql:Enum:budget_pot_type", "expenditure,income")
                .OldAnnotation("Npgsql:Enum:payment_type", "bank,cash")
                .OldAnnotation("Npgsql:Enum:receipt_position_state", "booked,payable,planned")
                .OldAnnotation("Npgsql:Enum:receipt_type", "budget_installment,carryover,standard")
                .OldAnnotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed");

            // Without default on purpose: files without a hash must fail the migration
            migrationBuilder.AddColumn<string>(
                name: "Sha256",
                table: "ReceiptPositionFiles",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "Sha256",
                table: "ReceiptFiles",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false);

            migrationBuilder.CreateTable(
                name: "ReceiptSignatures",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReceiptId = table.Column<int>(type: "integer", nullable: false),
                    DocumentType = table.Column<ReceiptDocumentType>(type: "receipt_document_type", nullable: false),
                    SignatureType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    UserName = table.Column<string>(type: "text", nullable: false),
                    UserRoles = table.Column<string[]>(type: "text[]", nullable: false),
                    SignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DataHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    HashVersion = table.Column<int>(type: "integer", nullable: false),
                    Signature = table.Column<byte[]>(type: "bytea", nullable: false),
                    KeyId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceiptSignatures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReceiptSignatures_Receipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "Receipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReceiptSignatures_ReceiptId_DocumentType_SignatureType",
                table: "ReceiptSignatures",
                columns: new[] { "ReceiptId", "DocumentType", "SignatureType" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ReceiptSignatures_ReceiptId_DocumentType_UserId",
                table: "ReceiptSignatures",
                columns: new[] { "ReceiptId", "DocumentType", "UserId" },
                unique: true,
                filter: "\"RevokedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReceiptSignatures");

            migrationBuilder.DropColumn(
                name: "Sha256",
                table: "ReceiptPositionFiles");

            migrationBuilder.DropColumn(
                name: "Sha256",
                table: "ReceiptFiles");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:budget_pot_type", "expenditure,income")
                .Annotation("Npgsql:Enum:payment_type", "bank,cash")
                .Annotation("Npgsql:Enum:receipt_position_state", "booked,payable,planned")
                .Annotation("Npgsql:Enum:receipt_type", "budget_installment,carryover,standard")
                .Annotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed")
                .OldAnnotation("Npgsql:Enum:budget_pot_type", "expenditure,income")
                .OldAnnotation("Npgsql:Enum:payment_type", "bank,cash")
                .OldAnnotation("Npgsql:Enum:receipt_document_type", "cash_payment_order,receipt")
                .OldAnnotation("Npgsql:Enum:receipt_position_state", "booked,payable,planned")
                .OldAnnotation("Npgsql:Enum:receipt_type", "budget_installment,carryover,standard")
                .OldAnnotation("Npgsql:Enum:role_change_request_resolution", "approved,dismissed");
        }
    }
}
