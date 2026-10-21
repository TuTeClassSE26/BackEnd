using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuteClass.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTuitionSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TuitionPayments_InvoiceId",
                table: "TuitionPayments");

            migrationBuilder.AddColumn<string>(
                name: "BankAccountHolderName",
                table: "TuitionPayments",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankAccountNumber",
                table: "TuitionPayments",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BankBin",
                table: "TuitionPayments",
                type: "character varying(6)",
                maxLength: 6,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReportedByUserId",
                table: "TuitionPayments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAt",
                table: "TuitionPayments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewedByUserId",
                table: "TuitionPayments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "TuitionPayments",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TransferContent",
                table: "TuitionPayments",
                type: "character varying(25)",
                maxLength: 25,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FeeType",
                table: "TuitionInvoices",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "PeriodMonths",
                table: "TuitionInvoices",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitAmount",
                table: "TuitionInvoices",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "Units",
                table: "TuitionInvoices",
                type: "integer",
                nullable: false,
                defaultValue: 0);

migrationBuilder.AddColumn<int>(
                name: "TuitionCycleMonths",
                table: "ClassSettings",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "TuitionStartMonth",
                table: "ClassSettings",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "IX_TuitionPayments_InvoiceId",
                table: "TuitionPayments",
                column: "InvoiceId",
                unique: true,
                filter: "\"IsDeleted\" = false AND \"Status\" IN ('Pending', 'Confirmed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TuitionPayments_InvoiceId",
                table: "TuitionPayments");

            migrationBuilder.DropColumn(
                name: "BankAccountHolderName",
                table: "TuitionPayments");

            migrationBuilder.DropColumn(
                name: "BankAccountNumber",
                table: "TuitionPayments");

            migrationBuilder.DropColumn(
                name: "BankBin",
                table: "TuitionPayments");

            migrationBuilder.DropColumn(
                name: "ReportedByUserId",
                table: "TuitionPayments");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "TuitionPayments");

            migrationBuilder.DropColumn(
                name: "ReviewedByUserId",
                table: "TuitionPayments");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "TuitionPayments");

            migrationBuilder.DropColumn(
                name: "TransferContent",
                table: "TuitionPayments");

            migrationBuilder.DropColumn(
                name: "FeeType",
                table: "TuitionInvoices");

            migrationBuilder.DropColumn(
                name: "PeriodMonths",
                table: "TuitionInvoices");

            migrationBuilder.DropColumn(
                name: "UnitAmount",
                table: "TuitionInvoices");

            migrationBuilder.DropColumn(
                name: "Units",
                table: "TuitionInvoices");

migrationBuilder.DropColumn(
                name: "TuitionCycleMonths",
                table: "ClassSettings");

            migrationBuilder.DropColumn(
                name: "TuitionStartMonth",
                table: "ClassSettings");

            migrationBuilder.CreateIndex(
                name: "IX_TuitionPayments_InvoiceId",
                table: "TuitionPayments",
                column: "InvoiceId");
        }
    }
}
