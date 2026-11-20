using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PermissionApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MerchantOnboarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OnboardingStatus",
                table: "Tenants",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RegistrationDate",
                table: "Tenants",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationNumber",
                table: "Tenants",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            // Merchants added before onboarding existed stay usable as they are
            migrationBuilder.Sql("UPDATE \"Tenants\" SET \"OnboardingStatus\" = 'Active' WHERE \"Type\" = 'Merchant';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OnboardingStatus",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "RegistrationDate",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "RegistrationNumber",
                table: "Tenants");
        }
    }
}
