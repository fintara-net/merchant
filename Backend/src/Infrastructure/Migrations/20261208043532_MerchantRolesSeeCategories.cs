using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PermissionApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MerchantRolesSeeCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Once: the built-in merchant roles start with View on Categories (2 = PermissionAction.Read),
            // as new databases are seeded. Only adds a row where the role has none, so a grant the
            // super admin already chose on the Roles page is never changed.
            migrationBuilder.Sql("""
                INSERT INTO "RolePermissions" ("Id", "RoleId", "PermissionId", "AllowedActions", "CreatedAt", "UpdatedAt")
                SELECT md5(random()::text || clock_timestamp()::text)::uuid, r."Id", p."Id", 2, now(), now()
                FROM "Roles" r
                CROSS JOIN "Permissions" p
                WHERE r."Code" IN ('merchant', 'merchant-manager', 'merchant-viewer')
                  AND r."TenantId" IS NULL
                  AND p."Code" = 'product_categories'
                  AND NOT EXISTS (
                      SELECT 1 FROM "RolePermissions" rp
                      WHERE rp."RoleId" = r."Id" AND rp."PermissionId" = p."Id");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo automatically: take the grant away on the Roles page if needed
        }
    }
}
