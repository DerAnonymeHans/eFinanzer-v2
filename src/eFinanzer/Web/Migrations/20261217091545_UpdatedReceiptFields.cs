using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eFinanzer.Migrations
{
    /// <inheritdoc />
    public partial class UpdatedReceiptFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Receiver",
                table: "Receipts",
                newName: "Correspondent");

            // Edited by hand: EF took the description for the new comment. The description becomes the purpose, which
            // is required now, so receipts without a description get an empty one (the default value fills them).
            migrationBuilder.RenameColumn(
                name: "Description",
                table: "Receipts",
                newName: "Purpose");

            migrationBuilder.AlterColumn<string>(
                name: "Purpose",
                table: "Receipts",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Comment",
                table: "Receipts",
                type: "text",
                nullable: true);

            // Edited by hand: Npgsql can not rename enum labels, it would try to remove 'completed'. Renaming keeps
            // the state of the existing positions.
            migrationBuilder.Sql("ALTER TYPE receipt_position_state RENAME VALUE 'completed' TO 'booked';");

            migrationBuilder.AddColumn<string>(
                name: "ApprovalComment",
                table: "Receipts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "BookedAt",
                table: "Receipts",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApprovalComment",
                table: "Receipts");

            migrationBuilder.DropColumn(
                name: "BookedAt",
                table: "Receipts");

            migrationBuilder.Sql("ALTER TYPE receipt_position_state RENAME VALUE 'booked' TO 'completed';");

            migrationBuilder.DropColumn(
                name: "Comment",
                table: "Receipts");

            migrationBuilder.AlterColumn<string>(
                name: "Purpose",
                table: "Receipts",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldDefaultValue: "");

            migrationBuilder.RenameColumn(
                name: "Purpose",
                table: "Receipts",
                newName: "Description");

            migrationBuilder.RenameColumn(
                name: "Correspondent",
                table: "Receipts",
                newName: "Receiver");
        }
    }
}
