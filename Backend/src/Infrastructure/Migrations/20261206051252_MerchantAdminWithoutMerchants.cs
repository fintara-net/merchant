using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PermissionApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MerchantAdminWithoutMerchants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Once: the built-in Merchant Admin no longer creates merchants. From now on Fintara
            // changes it on the Roles page (startup no longer resets it). Only this one grant goes.
            migrationBuilder.Sql("""
                DELETE FROM "RolePermissions" rp
                USING "Roles" r, "Permissions" p
                WHERE rp."RoleId" = r."Id"
                  AND rp."PermissionId" = p."Id"
                  AND r."Code" = 'merchant'
                  AND r."TenantId" IS NULL
                  AND p."Code" = 'merchants';
                """);

            // The description, only where nobody has changed it
            migrationBuilder.Sql("""
                UPDATE "Roles"
                SET "Description" = 'Sees and exports transactions, runs Digital Lending, and manages this merchant''s products and users.'
                WHERE "Code" = 'merchant'
                  AND "TenantId" IS NULL
                  AND "Description" = 'Sees and exports transactions, runs Digital Lending, manages this merchant''s products and users, and onboards its own merchants.';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo automatically: give the grant back on the Roles page if needed
        }
    }
}
