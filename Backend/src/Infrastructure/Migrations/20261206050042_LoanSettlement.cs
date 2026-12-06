using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PermissionApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LoanSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DoiFileKey",
                table: "LoanApplications",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoiFileName",
                table: "LoanApplications",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SettledAt",
                table: "LoanApplications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SettledBy",
                table: "LoanApplications",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SettledByUserId",
                table: "LoanApplications",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VatBillFileKey",
                table: "LoanApplications",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VatBillFileName",
                table: "LoanApplications",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoanApplications_SettledByUserId",
                table: "LoanApplications",
                column: "SettledByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_LoanApplications_Users_SettledByUserId",
                table: "LoanApplications",
                column: "SettledByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LoanApplications_Users_SettledByUserId",
                table: "LoanApplications");

            migrationBuilder.DropIndex(
                name: "IX_LoanApplications_SettledByUserId",
                table: "LoanApplications");

            migrationBuilder.DropColumn(
                name: "DoiFileKey",
                table: "LoanApplications");

            migrationBuilder.DropColumn(
                name: "DoiFileName",
                table: "LoanApplications");

            migrationBuilder.DropColumn(
                name: "SettledAt",
                table: "LoanApplications");

            migrationBuilder.DropColumn(
                name: "SettledBy",
                table: "LoanApplications");

            migrationBuilder.DropColumn(
                name: "SettledByUserId",
                table: "LoanApplications");

            migrationBuilder.DropColumn(
                name: "VatBillFileKey",
                table: "LoanApplications");

            migrationBuilder.DropColumn(
                name: "VatBillFileName",
                table: "LoanApplications");
        }
    }
}
