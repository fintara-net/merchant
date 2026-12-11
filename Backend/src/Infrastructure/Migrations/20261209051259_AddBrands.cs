using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PermissionApp.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBrands : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "SampleImageApplied",
                table: "Products",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "Brands",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Slug = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ArchivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Brands", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Brands_Name",
                table: "Brands",
                column: "Name",
                unique: true,
                filter: "\"ArchivedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Brands_Slug",
                table: "Brands",
                column: "Slug",
                unique: true);

            // The brand list starts from the brands products already use (one per spelling, ignoring
            // case), and products take the list's spelling. Slugs as BrandService makes them.
            migrationBuilder.Sql("""
                WITH names AS (
                    SELECT min(btrim("Brand")) AS name FROM "Products"
                    WHERE btrim("Brand") <> '' GROUP BY lower(btrim("Brand"))),
                slugs AS (
                    SELECT name, coalesce(nullif(left(btrim(regexp_replace(lower(name), '[^a-z0-9]+', '-', 'g'), '-'), 50), ''), 'brand') AS base
                    FROM names),
                numbered AS (
                    SELECT name, base, row_number() OVER (PARTITION BY base ORDER BY name) AS n FROM slugs)
                INSERT INTO "Brands" ("Id", "Slug", "Name", "CreatedAt", "UpdatedAt")
                SELECT md5(random()::text || clock_timestamp()::text)::uuid, CASE WHEN n = 1 THEN base ELSE base || '-' || n END, name, now(), now()
                FROM numbered;

                UPDATE "Products" p SET "Brand" = b."Name"
                FROM "Brands" b
                WHERE lower(btrim(p."Brand")) = lower(b."Name") AND p."Brand" <> b."Name";
                """);

            // The Brands permission (startup adds it too, but the grants below need it now)
            migrationBuilder.Sql("""
                INSERT INTO "Permissions" ("Id", "Code", "Name", "Module", "Description", "IsSystemPermission", "IsActive", "CreatedAt", "UpdatedAt")
                SELECT md5(random()::text || clock_timestamp()::text)::uuid, 'product_brands', 'Brands', 'Brands', NULL, true, true, now(), now()
                WHERE NOT EXISTS (SELECT 1 FROM "Permissions" WHERE "Code" = 'product_brands');
                """);

            // Once, as new databases are seeded: the super admin role holds Brands (-1 = everything),
            // the built-in merchant roles see Brands (2 = View). Only where the role has no row yet.
            migrationBuilder.Sql("""
                INSERT INTO "RolePermissions" ("Id", "RoleId", "PermissionId", "AllowedActions", "CreatedAt", "UpdatedAt")
                SELECT md5(random()::text || clock_timestamp()::text)::uuid, r."Id", p."Id",
                       CASE WHEN r."Code" = 'super-admin' THEN -1 ELSE 2 END, now(), now()
                FROM "Roles" r
                CROSS JOIN "Permissions" p
                WHERE r."Code" IN ('super-admin', 'merchant', 'merchant-manager', 'merchant-viewer')
                  AND r."TenantId" IS NULL
                  AND p."Code" = 'product_brands'
                  AND NOT EXISTS (
                      SELECT 1 FROM "RolePermissions" rp
                      WHERE rp."RoleId" = r."Id" AND rp."PermissionId" = p."Id");
                """);

            // The catalogue is shared, so merchant roles start with View on Products too. Lowered only
            // where the role still has its old seeded grant (Merchant Admin 15 = View+Add+Edit+Delete,
            // Manager 7 = View+Add+Edit), so a grant the super admin chose stays. Descriptions follow
            // only where they're still the old seeded text.
            migrationBuilder.Sql("""
                UPDATE "RolePermissions" rp SET "AllowedActions" = 2, "UpdatedAt" = now()
                FROM "Roles" r, "Permissions" p
                WHERE rp."RoleId" = r."Id" AND rp."PermissionId" = p."Id"
                  AND r."TenantId" IS NULL AND p."Code" = 'products'
                  AND ((r."Code" = 'merchant' AND rp."AllowedActions" = 15)
                    OR (r."Code" = 'merchant-manager' AND rp."AllowedActions" = 7));

                UPDATE "Roles" SET "Description" = 'Sees and exports transactions, runs Digital Lending, sees the product catalogue, and manages this merchant''s users.'
                WHERE "Code" = 'merchant' AND "TenantId" IS NULL
                  AND "Description" = 'Sees and exports transactions, runs Digital Lending, and manages this merchant''s products and users.';

                UPDATE "Roles" SET "Description" = 'Sees and exports transactions, runs Digital Lending, sees the product catalogue and this merchant''s users.'
                WHERE "Code" = 'merchant-manager' AND "TenantId" IS NULL
                  AND "Description" = 'Sees and exports transactions, runs Digital Lending, adds and edits this merchant''s products, and sees its users.';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Grants and descriptions stay as they are: change them on the Roles page if needed
            migrationBuilder.DropTable(
                name: "Brands");

            migrationBuilder.DropColumn(
                name: "SampleImageApplied",
                table: "Products");
        }
    }
}
