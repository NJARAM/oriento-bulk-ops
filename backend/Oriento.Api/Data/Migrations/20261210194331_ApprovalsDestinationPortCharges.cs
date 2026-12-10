using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Oriento.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class ApprovalsDestinationPortCharges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PortChargeId",
                table: "Reimbursables",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Destination",
                table: "Files",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BaggingEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FileNo = table.Column<string>(type: "character varying(20)", nullable: false),
                    OccurredOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Shift = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    BagSizeId = table.Column<int>(type: "integer", nullable: false),
                    BulkMt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Bags = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RequestedById = table.Column<int>(type: "integer", nullable: false),
                    RequestedBy = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedById = table.Column<int>(type: "integer", nullable: true),
                    DecidedBy = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RejectReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    MovementId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BaggingEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BaggingEntries_BagSizes_BagSizeId",
                        column: x => x.BagSizeId,
                        principalTable: "BagSizes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BaggingEntries_Files_FileNo",
                        column: x => x.FileNo,
                        principalTable: "Files",
                        principalColumn: "FileNo",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BaggingEntries_StockMovements_MovementId",
                        column: x => x.MovementId,
                        principalTable: "StockMovements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InvoiceRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FileNo = table.Column<string>(type: "character varying(20)", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReimbursableId = table.Column<int>(type: "integer", nullable: true),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RequestedById = table.Column<int>(type: "integer", nullable: false),
                    RequestedBy = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedById = table.Column<int>(type: "integer", nullable: true),
                    DecidedBy = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RejectReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    InvoiceNo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvoiceRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InvoiceRequests_Files_FileNo",
                        column: x => x.FileNo,
                        principalTable: "Files",
                        principalColumn: "FileNo",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_InvoiceRequests_Reimbursables_ReimbursableId",
                        column: x => x.ReimbursableId,
                        principalTable: "Reimbursables",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PortCharges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PortCharges", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Reimbursables_PortChargeId",
                table: "Reimbursables",
                column: "PortChargeId");

            migrationBuilder.CreateIndex(
                name: "IX_BaggingEntries_BagSizeId",
                table: "BaggingEntries",
                column: "BagSizeId");

            migrationBuilder.CreateIndex(
                name: "IX_BaggingEntries_FileNo_Status",
                table: "BaggingEntries",
                columns: new[] { "FileNo", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_BaggingEntries_MovementId",
                table: "BaggingEntries",
                column: "MovementId");

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceRequests_FileNo_Kind_ReimbursableId",
                table: "InvoiceRequests",
                columns: new[] { "FileNo", "Kind", "ReimbursableId" },
                unique: true,
                filter: "\"Status\" = 'Pending'")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceRequests_ReimbursableId",
                table: "InvoiceRequests",
                column: "ReimbursableId");

            migrationBuilder.CreateIndex(
                name: "IX_PortCharges_Name",
                table: "PortCharges",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Reimbursables_PortCharges_PortChargeId",
                table: "Reimbursables",
                column: "PortChargeId",
                principalTable: "PortCharges",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Billing is active once the manifest is in: files opened without a tariff get one at the default rates.
            migrationBuilder.Sql("""
                INSERT INTO "FileTariffs" ("FileNo", "HandlingRate", "AdvancePct", "AdvanceBasis", "TrueUp", "StorageRate", "FreeDays",
                                           "TolerancePct", "DefaultBagSizeId", "IsActive", "CreatedAt", "CreatedBy")
                SELECT f."FileNo", t."HandlingRate", t."AdvancePct", t."AdvanceBasis", t."TrueUp", t."StorageRate", t."FreeDays",
                       t."TolerancePct", t."DefaultBagSizeId", TRUE, now(), 'Default tariff (automatic)'
                FROM "Files" f CROSS JOIN "Tariffs" t
                WHERE t."Id" = 1 AND NOT EXISTS (SELECT 1 FROM "FileTariffs" x WHERE x."FileNo" = f."FileNo");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reimbursables_PortCharges_PortChargeId",
                table: "Reimbursables");

            migrationBuilder.DropTable(
                name: "BaggingEntries");

            migrationBuilder.DropTable(
                name: "InvoiceRequests");

            migrationBuilder.DropTable(
                name: "PortCharges");

            migrationBuilder.DropIndex(
                name: "IX_Reimbursables_PortChargeId",
                table: "Reimbursables");

            migrationBuilder.DropColumn(
                name: "PortChargeId",
                table: "Reimbursables");

            migrationBuilder.DropColumn(
                name: "Destination",
                table: "Files");
        }
    }
}
