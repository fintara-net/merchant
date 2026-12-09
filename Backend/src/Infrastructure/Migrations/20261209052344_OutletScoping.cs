using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PermissionApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OutletScoping : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Level",
                table: "Roles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "OutletId",
                table: "LoanApplications",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoanApplications_OutletId_CreatedAt",
                table: "LoanApplications",
                columns: new[] { "OutletId", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_LoanApplications_Branches_OutletId",
                table: "LoanApplications",
                column: "OutletId",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LoanApplications_Branches_OutletId",
                table: "LoanApplications");

            migrationBuilder.DropIndex(
                name: "IX_LoanApplications_OutletId_CreatedAt",
                table: "LoanApplications");

            migrationBuilder.DropColumn(
                name: "Level",
                table: "Roles");

            migrationBuilder.DropColumn(
                name: "OutletId",
                table: "LoanApplications");
        }
    }
}
