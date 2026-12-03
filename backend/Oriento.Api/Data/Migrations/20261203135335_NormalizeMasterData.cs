using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Oriento.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class NormalizeMasterData : Migration
    {
        /// <inheritdoc />
        /// <remarks>
        /// Hand-ordered so no data is lost: (1) create the master-data tables, (2) fill them with the standard
        /// values plus every distinct name already in use, (3) add id columns and link every row by name,
        /// (4) stop with a clear error if anything is left unlinked, (5) only then drop the old text columns,
        /// the consignee field and the release-order feature. Runs in one transaction.
        /// </remarks>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ---------- 1. master-data tables ----------
            migrationBuilder.CreateTable(
                name: "BagSizes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Kg = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_BagSizes", x => x.Id));

            migrationBuilder.CreateTable(
                name: "Clients",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ContactPerson = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Phone = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Email = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    Address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    TaxNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_Clients", x => x.Id));

            migrationBuilder.CreateTable(
                name: "CostCategories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_CostCategories", x => x.Id));

            migrationBuilder.CreateTable(
                name: "DocumentTypes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_DocumentTypes", x => x.Id));

            migrationBuilder.CreateTable(
                name: "Products",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_Products", x => x.Id));

            migrationBuilder.CreateTable(
                name: "Vessels",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ImoNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_Vessels", x => x.Id));

            migrationBuilder.CreateIndex(name: "IX_BagSizes_Kg", table: "BagSizes", column: "Kg", unique: true);
            migrationBuilder.CreateIndex(name: "IX_BagSizes_Name", table: "BagSizes", column: "Name", unique: true);
            migrationBuilder.CreateIndex(name: "IX_Clients_Code", table: "Clients", column: "Code", unique: true);
            migrationBuilder.CreateIndex(name: "IX_Clients_Name", table: "Clients", column: "Name", unique: true);
            migrationBuilder.CreateIndex(name: "IX_CostCategories_Name", table: "CostCategories", column: "Name", unique: true);
            migrationBuilder.CreateIndex(name: "IX_DocumentTypes_Name", table: "DocumentTypes", column: "Name", unique: true);
            migrationBuilder.CreateIndex(name: "IX_Products_Name", table: "Products", column: "Name", unique: true);
            migrationBuilder.CreateIndex(name: "IX_Vessels_Name", table: "Vessels", column: "Name", unique: true);

            // ---------- 2. standard values + every name already in use ----------
            migrationBuilder.Sql("""
                INSERT INTO "Products" ("Name", "IsActive") VALUES ('Sulphur', true), ('Ammonium Nitrate', true)
                ON CONFLICT ("Name") DO NOTHING;
                INSERT INTO "Products" ("Name", "IsActive")
                SELECT DISTINCT btrim("Product"), true FROM "Files" WHERE btrim("Product") <> ''
                ON CONFLICT ("Name") DO NOTHING;

                INSERT INTO "Clients" ("Name", "IsActive")
                SELECT n, true FROM (
                    SELECT btrim("Client") AS n FROM "Files"
                    UNION SELECT btrim("Client") FROM "Invoices"
                    UNION SELECT btrim("ClientName") FROM "Users" WHERE "ClientName" IS NOT NULL
                ) s WHERE n <> ''
                ON CONFLICT ("Name") DO NOTHING;

                INSERT INTO "Vessels" ("Name", "IsActive")
                SELECT n, true FROM (
                    SELECT btrim("Vessel") AS n FROM "Files"
                    UNION SELECT btrim("Vessel") FROM "VesselCosts"
                ) s WHERE n <> ''
                ON CONFLICT ("Name") DO NOTHING;

                INSERT INTO "CostCategories" ("Name", "IsActive") VALUES
                    ('Equipment hire & fuel', true), ('Consumables', true), ('Tally & weighbridge clerks', true),
                    ('Security & yard', true), ('Stevedoring (subcontract)', true), ('Other direct costs', true)
                ON CONFLICT ("Name") DO NOTHING;
                INSERT INTO "CostCategories" ("Name", "IsActive")
                SELECT DISTINCT btrim("Category"), true FROM "VesselCosts" WHERE btrim("Category") <> ''
                ON CONFLICT ("Name") DO NOTHING;

                INSERT INTO "DocumentTypes" ("Name", "IsActive") VALUES
                    ('Bill of lading', true), ('Cargo manifest', true), ('Customs declaration', true),
                    ('Transit document (T1)', true), ('Release order', true), ('Delivery note', true), ('Invoice', true)
                ON CONFLICT ("Name") DO NOTHING;
                INSERT INTO "DocumentTypes" ("Name", "IsActive")
                SELECT DISTINCT btrim("Type"), true FROM "Documents" WHERE btrim("Type") <> ''
                ON CONFLICT ("Name") DO NOTHING;

                INSERT INTO "BagSizes" ("Name", "Kg", "IsActive") VALUES ('25 kg', 25, true), ('50 kg', 50, true), ('1 tonne', 1000, true)
                ON CONFLICT DO NOTHING;
                INSERT INTO "BagSizes" ("Name", "Kg", "IsActive")
                SELECT "BagKg" || ' kg', "BagKg", true FROM "Tariffs" WHERE "BagKg" > 0
                ON CONFLICT DO NOTHING;
                """);

            // ---------- 3. id columns, linked by name ----------
            migrationBuilder.AddColumn<int>(name: "ClientId", table: "Files", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "ProductId", table: "Files", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "VesselId", table: "Files", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "ClientId", table: "Invoices", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "ClientId", table: "Users", type: "integer", nullable: true);
            migrationBuilder.AddColumn<int>(name: "CostCategoryId", table: "VesselCosts", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "VesselId", table: "VesselCosts", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "DocumentTypeId", table: "Documents", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "BagSizeId", table: "Tickets", type: "integer", nullable: true);
            migrationBuilder.AddColumn<int>(name: "BagSizeId", table: "StockMovements", type: "integer", nullable: true);
            migrationBuilder.AddColumn<int>(name: "DefaultBagSizeId", table: "Tariffs", type: "integer", nullable: false, defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "FileTariffs",
                columns: table => new
                {
                    FileNo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    HandlingRate = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    AdvancePct = table.Column<int>(type: "integer", nullable: false),
                    AdvanceBasis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TrueUp = table.Column<bool>(type: "boolean", nullable: false),
                    StorageRate = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    FreeDays = table.Column<int>(type: "integer", nullable: false),
                    TolerancePct = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    DefaultBagSizeId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FileTariffs", x => x.FileNo);
                    table.ForeignKey(name: "FK_FileTariffs_BagSizes_DefaultBagSizeId", column: x => x.DefaultBagSizeId,
                        principalTable: "BagSizes", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(name: "FK_FileTariffs_Files_FileNo", column: x => x.FileNo,
                        principalTable: "Files", principalColumn: "FileNo", onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                UPDATE "Files" f SET "ClientId" = c."Id" FROM "Clients" c WHERE c."Name" = btrim(f."Client");
                UPDATE "Files" f SET "ProductId" = p."Id" FROM "Products" p WHERE p."Name" = btrim(f."Product");
                UPDATE "Files" f SET "VesselId" = v."Id" FROM "Vessels" v WHERE v."Name" = btrim(f."Vessel");

                UPDATE "Invoices" i SET "ClientId" = c."Id" FROM "Clients" c WHERE c."Name" = btrim(i."Client");
                UPDATE "Invoices" i SET "ClientId" = f."ClientId" FROM "Files" f WHERE i."ClientId" = 0 AND f."FileNo" = i."FileNo";

                UPDATE "Users" u SET "ClientId" = c."Id" FROM "Clients" c WHERE u."ClientName" IS NOT NULL AND c."Name" = btrim(u."ClientName");

                UPDATE "VesselCosts" x SET "VesselId" = v."Id" FROM "Vessels" v WHERE v."Name" = btrim(x."Vessel");
                UPDATE "VesselCosts" x SET "CostCategoryId" = c."Id" FROM "CostCategories" c WHERE c."Name" = btrim(x."Category");

                UPDATE "Documents" d SET "DocumentTypeId" = t."Id" FROM "DocumentTypes" t WHERE t."Name" = btrim(d."Type");

                -- Everything bagged so far used the single bag weight set in the old tariff (50 kg if none was saved).
                CREATE TEMP TABLE _bag ON COMMIT DROP AS
                SELECT "Id" FROM "BagSizes" WHERE "Kg" = COALESCE((SELECT "BagKg" FROM "Tariffs" ORDER BY "Id" LIMIT 1), 50);
                UPDATE "Tariffs" SET "DefaultBagSizeId" = (SELECT "Id" FROM _bag);
                UPDATE "Tickets" SET "BagSizeId" = (SELECT "Id" FROM _bag) WHERE "Direction" = 'Out';
                UPDATE "StockMovements" SET "BagSizeId" = (SELECT "Id" FROM _bag)
                WHERE "BagsMade" <> 0 OR "TornBags" <> 0 OR "RebaggedBags" <> 0 OR "BagsOut" <> 0;

                -- Each existing file keeps the rates it was billed under: copy the current tariff.
                INSERT INTO "FileTariffs" ("FileNo", "HandlingRate", "AdvancePct", "AdvanceBasis", "TrueUp", "StorageRate", "FreeDays", "TolerancePct", "DefaultBagSizeId")
                SELECT f."FileNo",
                       COALESCE(t."HandlingRate", 4.00), COALESCE(t."AdvancePct", 60), COALESCE(t."AdvanceBasis", 'Manifest'),
                       COALESCE(t."TrueUp", true), COALESCE(t."StorageRate", 0.10), COALESCE(t."FreeDays", 21),
                       COALESCE(t."TolerancePct", 0.5), (SELECT "Id" FROM _bag)
                FROM "Files" f LEFT JOIN "Tariffs" t ON t."Id" = 1;
                """);

            // ---------- 4. stop if anything is left unlinked (the whole migration rolls back) ----------
            migrationBuilder.Sql("""
                DO $$
                DECLARE n int;
                BEGIN
                    SELECT count(*) INTO n FROM "Files" WHERE "ClientId" = 0 OR "ProductId" = 0 OR "VesselId" = 0;
                    IF n > 0 THEN RAISE EXCEPTION 'NormalizeMasterData: % file(s) have a blank client, product or vessel', n; END IF;
                    SELECT count(*) INTO n FROM "Invoices" WHERE "ClientId" = 0;
                    IF n > 0 THEN RAISE EXCEPTION 'NormalizeMasterData: % invoice(s) could not be linked to a client', n; END IF;
                    SELECT count(*) INTO n FROM "VesselCosts" WHERE "VesselId" = 0 OR "CostCategoryId" = 0;
                    IF n > 0 THEN RAISE EXCEPTION 'NormalizeMasterData: % vessel cost(s) have a blank vessel or category', n; END IF;
                    SELECT count(*) INTO n FROM "Documents" WHERE "DocumentTypeId" = 0;
                    IF n > 0 THEN RAISE EXCEPTION 'NormalizeMasterData: % document(s) have a blank type', n; END IF;
                    SELECT count(*) INTO n FROM "Tariffs" WHERE "DefaultBagSizeId" = 0;
                    IF n > 0 THEN RAISE EXCEPTION 'NormalizeMasterData: tariff bag size could not be matched'; END IF;
                END $$;
                """);

            // ---------- 5. remove the old text columns, consignee and release orders ----------
            migrationBuilder.DropForeignKey(name: "FK_Tickets_ReleaseOrders_ReleaseOrderNo", table: "Tickets");
            migrationBuilder.DropIndex(name: "IX_Tickets_ReleaseOrderNo", table: "Tickets");
            migrationBuilder.DropColumn(name: "ReleaseOrderNo", table: "Tickets");
            migrationBuilder.DropColumn(name: "ReleaseOrderNo", table: "StockMovements");
            migrationBuilder.DropTable(name: "ReleaseOrders");
            migrationBuilder.DropSequence(name: "release_order_seq");

            migrationBuilder.DropIndex(name: "IX_Files_Client", table: "Files");
            migrationBuilder.DropIndex(name: "IX_Files_Vessel", table: "Files");
            migrationBuilder.DropColumn(name: "Client", table: "Files");
            migrationBuilder.DropColumn(name: "Product", table: "Files");
            migrationBuilder.DropColumn(name: "Vessel", table: "Files");
            migrationBuilder.DropColumn(name: "Client", table: "Invoices");
            migrationBuilder.DropColumn(name: "ClientName", table: "Users");
            migrationBuilder.DropIndex(name: "IX_VesselCosts_Vessel", table: "VesselCosts");
            migrationBuilder.DropColumn(name: "Category", table: "VesselCosts");
            migrationBuilder.DropColumn(name: "Vessel", table: "VesselCosts");
            migrationBuilder.DropColumn(name: "Type", table: "Documents");
            migrationBuilder.DropColumn(name: "Consignee", table: "BillsOfLading");
            migrationBuilder.DropColumn(name: "BagKg", table: "Tariffs");

            // ---------- 6. indexes and foreign keys ----------
            migrationBuilder.CreateIndex(name: "IX_VesselCosts_CostCategoryId", table: "VesselCosts", column: "CostCategoryId");
            migrationBuilder.CreateIndex(name: "IX_VesselCosts_VesselId", table: "VesselCosts", column: "VesselId");
            migrationBuilder.CreateIndex(name: "IX_Users_ClientId", table: "Users", column: "ClientId");
            migrationBuilder.CreateIndex(name: "IX_Tickets_BagSizeId", table: "Tickets", column: "BagSizeId");
            migrationBuilder.CreateIndex(name: "IX_Tariffs_DefaultBagSizeId", table: "Tariffs", column: "DefaultBagSizeId");
            migrationBuilder.CreateIndex(name: "IX_StockMovements_BagSizeId", table: "StockMovements", column: "BagSizeId");
            migrationBuilder.CreateIndex(name: "IX_Invoices_ClientId", table: "Invoices", column: "ClientId");
            migrationBuilder.CreateIndex(name: "IX_Files_ClientId", table: "Files", column: "ClientId");
            migrationBuilder.CreateIndex(name: "IX_Files_ProductId", table: "Files", column: "ProductId");
            migrationBuilder.CreateIndex(name: "IX_Files_VesselId", table: "Files", column: "VesselId");
            migrationBuilder.CreateIndex(name: "IX_Documents_DocumentTypeId", table: "Documents", column: "DocumentTypeId");
            migrationBuilder.CreateIndex(name: "IX_FileTariffs_DefaultBagSizeId", table: "FileTariffs", column: "DefaultBagSizeId");

            migrationBuilder.AddForeignKey(name: "FK_Documents_DocumentTypes_DocumentTypeId", table: "Documents", column: "DocumentTypeId",
                principalTable: "DocumentTypes", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_Files_Clients_ClientId", table: "Files", column: "ClientId",
                principalTable: "Clients", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_Files_Products_ProductId", table: "Files", column: "ProductId",
                principalTable: "Products", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_Files_Vessels_VesselId", table: "Files", column: "VesselId",
                principalTable: "Vessels", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_Invoices_Clients_ClientId", table: "Invoices", column: "ClientId",
                principalTable: "Clients", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_StockMovements_BagSizes_BagSizeId", table: "StockMovements", column: "BagSizeId",
                principalTable: "BagSizes", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_Tariffs_BagSizes_DefaultBagSizeId", table: "Tariffs", column: "DefaultBagSizeId",
                principalTable: "BagSizes", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_Tickets_BagSizes_BagSizeId", table: "Tickets", column: "BagSizeId",
                principalTable: "BagSizes", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_Users_Clients_ClientId", table: "Users", column: "ClientId",
                principalTable: "Clients", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_VesselCosts_CostCategories_CostCategoryId", table: "VesselCosts", column: "CostCategoryId",
                principalTable: "CostCategories", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            migrationBuilder.AddForeignKey(name: "FK_VesselCosts_Vessels_VesselId", table: "VesselCosts", column: "VesselId",
                principalTable: "Vessels", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Documents_DocumentTypes_DocumentTypeId",
                table: "Documents");

            migrationBuilder.DropForeignKey(
                name: "FK_Files_Clients_ClientId",
                table: "Files");

            migrationBuilder.DropForeignKey(
                name: "FK_Files_Products_ProductId",
                table: "Files");

            migrationBuilder.DropForeignKey(
                name: "FK_Files_Vessels_VesselId",
                table: "Files");

            migrationBuilder.DropForeignKey(
                name: "FK_Invoices_Clients_ClientId",
                table: "Invoices");

            migrationBuilder.DropForeignKey(
                name: "FK_StockMovements_BagSizes_BagSizeId",
                table: "StockMovements");

            migrationBuilder.DropForeignKey(
                name: "FK_Tariffs_BagSizes_DefaultBagSizeId",
                table: "Tariffs");

            migrationBuilder.DropForeignKey(
                name: "FK_Tickets_BagSizes_BagSizeId",
                table: "Tickets");

            migrationBuilder.DropForeignKey(
                name: "FK_Users_Clients_ClientId",
                table: "Users");

            migrationBuilder.DropForeignKey(
                name: "FK_VesselCosts_CostCategories_CostCategoryId",
                table: "VesselCosts");

            migrationBuilder.DropForeignKey(
                name: "FK_VesselCosts_Vessels_VesselId",
                table: "VesselCosts");

            migrationBuilder.DropTable(
                name: "Clients");

            migrationBuilder.DropTable(
                name: "CostCategories");

            migrationBuilder.DropTable(
                name: "DocumentTypes");

            migrationBuilder.DropTable(
                name: "FileTariffs");

            migrationBuilder.DropTable(
                name: "Products");

            migrationBuilder.DropTable(
                name: "Vessels");

            migrationBuilder.DropTable(
                name: "BagSizes");

            migrationBuilder.DropIndex(
                name: "IX_VesselCosts_CostCategoryId",
                table: "VesselCosts");

            migrationBuilder.DropIndex(
                name: "IX_VesselCosts_VesselId",
                table: "VesselCosts");

            migrationBuilder.DropIndex(
                name: "IX_Users_ClientId",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Tickets_BagSizeId",
                table: "Tickets");

            migrationBuilder.DropIndex(
                name: "IX_Tariffs_DefaultBagSizeId",
                table: "Tariffs");

            migrationBuilder.DropIndex(
                name: "IX_StockMovements_BagSizeId",
                table: "StockMovements");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_ClientId",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Files_ClientId",
                table: "Files");

            migrationBuilder.DropIndex(
                name: "IX_Files_ProductId",
                table: "Files");

            migrationBuilder.DropIndex(
                name: "IX_Files_VesselId",
                table: "Files");

            migrationBuilder.DropIndex(
                name: "IX_Documents_DocumentTypeId",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "CostCategoryId",
                table: "VesselCosts");

            migrationBuilder.DropColumn(
                name: "VesselId",
                table: "VesselCosts");

            migrationBuilder.DropColumn(
                name: "ClientId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "BagSizeId",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "BagSizeId",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "ClientId",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ClientId",
                table: "Files");

            migrationBuilder.DropColumn(
                name: "ProductId",
                table: "Files");

            migrationBuilder.DropColumn(
                name: "VesselId",
                table: "Files");

            migrationBuilder.DropColumn(
                name: "DocumentTypeId",
                table: "Documents");

            migrationBuilder.RenameColumn(
                name: "DefaultBagSizeId",
                table: "Tariffs",
                newName: "BagKg");

            migrationBuilder.CreateSequence(
                name: "release_order_seq",
                startValue: 100L);

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "VesselCosts",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Vessel",
                table: "VesselCosts",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ClientName",
                table: "Users",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReleaseOrderNo",
                table: "Tickets",
                type: "character varying(30)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReleaseOrderNo",
                table: "StockMovements",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Client",
                table: "Invoices",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Client",
                table: "Files",
                type: "character varying(160)",
                maxLength: 160,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Product",
                table: "Files",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Vessel",
                table: "Files",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "Documents",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Consignee",
                table: "BillsOfLading",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "ReleaseOrders",
                columns: table => new
                {
                    ReleaseOrderNo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    FileNo = table.Column<string>(type: "character varying(20)", nullable: false),
                    AuthorisedBags = table.Column<int>(type: "integer", nullable: false),
                    Destination = table.Column<string>(type: "text", nullable: true),
                    IssuedOn = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReleaseOrders", x => x.ReleaseOrderNo);
                    table.ForeignKey(
                        name: "FK_ReleaseOrders_Files_FileNo",
                        column: x => x.FileNo,
                        principalTable: "Files",
                        principalColumn: "FileNo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_VesselCosts_Vessel",
                table: "VesselCosts",
                column: "Vessel");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_ReleaseOrderNo",
                table: "Tickets",
                column: "ReleaseOrderNo");

            migrationBuilder.CreateIndex(
                name: "IX_Files_Client",
                table: "Files",
                column: "Client");

            migrationBuilder.CreateIndex(
                name: "IX_Files_Vessel",
                table: "Files",
                column: "Vessel");

            migrationBuilder.CreateIndex(
                name: "IX_ReleaseOrders_FileNo",
                table: "ReleaseOrders",
                column: "FileNo");

            migrationBuilder.AddForeignKey(
                name: "FK_Tickets_ReleaseOrders_ReleaseOrderNo",
                table: "Tickets",
                column: "ReleaseOrderNo",
                principalTable: "ReleaseOrders",
                principalColumn: "ReleaseOrderNo",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
