using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PermissionApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TimedLoginLockout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LockedUntil",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            // Accounts locked under the old rule get a fresh 15-minute lock rather than opening up at once.
            migrationBuilder.Sql(
                "UPDATE \"Users\" SET \"LockedUntil\" = now() + interval '15 minutes', \"FailedLoginAttempts\" = 0 WHERE \"IsLocked\";");

            migrationBuilder.DropColumn(
                name: "IsLocked",
                table: "Users");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LockedUntil",
                table: "Users");

            migrationBuilder.AddColumn<bool>(
                name: "IsLocked",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }
    }
}
