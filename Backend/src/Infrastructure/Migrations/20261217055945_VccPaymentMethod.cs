using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PermissionApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class VccPaymentMethod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "LoanApplications",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Loan");

            migrationBuilder.CreateIndex(
                name: "IX_LoanApplications_PaymentMethod",
                table: "LoanApplications",
                column: "PaymentMethod");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LoanApplications_PaymentMethod",
                table: "LoanApplications");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "LoanApplications");
        }
    }
}
