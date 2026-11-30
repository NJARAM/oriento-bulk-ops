using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Oriento.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "api_ref_seq",
                startValue: 8337954L);

            migrationBuilder.CreateSequence(
                name: "file_no_seq",
                startValue: 439L);

            migrationBuilder.CreateSequence(
                name: "invoice_no_seq",
                startValue: 1002L);

            migrationBuilder.CreateSequence(
                name: "release_order_seq",
                startValue: 100L);

            migrationBuilder.CreateSequence(
                name: "ticket_in_seq",
                startValue: 18817L);

            migrationBuilder.CreateSequence(
                name: "ticket_out_seq",
                startValue: 9459L);

            migrationBuilder.CreateTable(
                name: "Files",
                columns: table => new
                {
                    FileNo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Vessel = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Voyage = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Eta = table.Column<DateOnly>(type: "date", nullable: false),
                    Client = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Product = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ManifestMt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    DischargedMt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    DischargeDone = table.Column<bool>(type: "boolean", nullable: false),
                    BaggingClosed = table.Column<bool>(type: "boolean", nullable: false),
                    BaggingClosedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    FirstReceiptOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Files", x => x.FileNo);
                });

            migrationBuilder.CreateTable(
                name: "Journals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PostedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "text", nullable: false),
                    Narration = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Journals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Tariffs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    HandlingRate = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    AdvancePct = table.Column<int>(type: "integer", nullable: false),
                    AdvanceBasis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TrueUp = table.Column<bool>(type: "boolean", nullable: false),
                    StorageRate = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    FreeDays = table.Column<int>(type: "integer", nullable: false),
                    BagKg = table.Column<int>(type: "integer", nullable: false),
                    TolerancePct = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    DischargeLabourPerMt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    BaggingLabourPerBag = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    RebaggingLabourPerBag = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tariffs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "VesselCosts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Vessel = table.Column<string>(type: "text", nullable: false),
                    Category = table.Column<string>(type: "text", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    PostedOn = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VesselCosts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BillsOfLading",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    BlNo = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Consignee = table.Column<string>(type: "text", nullable: false),
                    QuantityMt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    FileNo = table.Column<string>(type: "character varying(20)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillsOfLading", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BillsOfLading_Files_FileNo",
                        column: x => x.FileNo,
                        principalTable: "Files",
                        principalColumn: "FileNo",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Documents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FileNo = table.Column<string>(type: "character varying(20)", nullable: false),
                    BlNo = table.Column<string>(type: "text", nullable: true),
                    Type = table.Column<string>(type: "text", nullable: false),
                    FileName = table.Column<string>(type: "text", nullable: false),
                    StoredName = table.Column<string>(type: "text", nullable: true),
                    ContentType = table.Column<string>(type: "text", nullable: true),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Documents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Documents_Files_FileNo",
                        column: x => x.FileNo,
                        principalTable: "Files",
                        principalColumn: "FileNo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Invoices",
                columns: table => new
                {
                    InvoiceNo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    FileNo = table.Column<string>(type: "character varying(20)", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    BasisMt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    IssuedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Client = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Invoices", x => x.InvoiceNo);
                    table.ForeignKey(
                        name: "FK_Invoices_Files_FileNo",
                        column: x => x.FileNo,
                        principalTable: "Files",
                        principalColumn: "FileNo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Reimbursables",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FileNo = table.Column<string>(type: "character varying(20)", nullable: false),
                    Description = table.Column<string>(type: "text", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                    InvoiceNo = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reimbursables", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Reimbursables_Files_FileNo",
                        column: x => x.FileNo,
                        principalTable: "Files",
                        principalColumn: "FileNo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReleaseOrders",
                columns: table => new
                {
                    ReleaseOrderNo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    FileNo = table.Column<string>(type: "character varying(20)", nullable: false),
                    AuthorisedBags = table.Column<int>(type: "integer", nullable: false),
                    IssuedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Destination = table.Column<string>(type: "text", nullable: true)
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

            migrationBuilder.CreateTable(
                name: "StockMovements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FileNo = table.Column<string>(type: "character varying(20)", nullable: false),
                    OccurredOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reference = table.Column<string>(type: "text", nullable: false),
                    ReleaseOrderNo = table.Column<string>(type: "text", nullable: true),
                    ReceivedMt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    BulkToBagMt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    BagsMade = table.Column<int>(type: "integer", nullable: false),
                    LossMt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    TornBags = table.Column<int>(type: "integer", nullable: false),
                    RebaggedBags = table.Column<int>(type: "integer", nullable: false),
                    BulkOutMt = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    BagsOut = table.Column<int>(type: "integer", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RecordedBy = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockMovements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockMovements_Files_FileNo",
                        column: x => x.FileNo,
                        principalTable: "Files",
                        principalColumn: "FileNo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JournalLine",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    JournalEntryId = table.Column<int>(type: "integer", nullable: false),
                    Side = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    Account = table.Column<string>(type: "text", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JournalLine", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JournalLine_Journals_JournalEntryId",
                        column: x => x.JournalEntryId,
                        principalTable: "Journals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Tickets",
                columns: table => new
                {
                    TicketNo = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ApiRef = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Direction = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Truck = table.Column<string>(type: "text", nullable: false),
                    Driver = table.Column<string>(type: "text", nullable: false),
                    FileNo = table.Column<string>(type: "character varying(20)", nullable: false),
                    ReleaseOrderNo = table.Column<string>(type: "character varying(30)", nullable: true),
                    Bags = table.Column<int>(type: "integer", nullable: true),
                    GrossT = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    TareT = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    WeighedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ConfirmedBy = table.Column<string>(type: "text", nullable: true),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RejectReason = table.Column<string>(type: "text", nullable: true),
                    VarianceApproved = table.Column<bool>(type: "boolean", nullable: false),
                    VarianceApprovedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tickets", x => x.TicketNo);
                    table.ForeignKey(
                        name: "FK_Tickets_Files_FileNo",
                        column: x => x.FileNo,
                        principalTable: "Files",
                        principalColumn: "FileNo",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Tickets_ReleaseOrders_ReleaseOrderNo",
                        column: x => x.ReleaseOrderNo,
                        principalTable: "ReleaseOrders",
                        principalColumn: "ReleaseOrderNo",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BillsOfLading_BlNo",
                table: "BillsOfLading",
                column: "BlNo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BillsOfLading_FileNo",
                table: "BillsOfLading",
                column: "FileNo");

            migrationBuilder.CreateIndex(
                name: "IX_Documents_FileNo",
                table: "Documents",
                column: "FileNo");

            migrationBuilder.CreateIndex(
                name: "IX_Files_Client",
                table: "Files",
                column: "Client");

            migrationBuilder.CreateIndex(
                name: "IX_Files_Vessel",
                table: "Files",
                column: "Vessel");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_FileNo",
                table: "Invoices",
                column: "FileNo");

            migrationBuilder.CreateIndex(
                name: "IX_JournalLine_JournalEntryId",
                table: "JournalLine",
                column: "JournalEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_Journals_Reference",
                table: "Journals",
                column: "Reference");

            migrationBuilder.CreateIndex(
                name: "IX_Reimbursables_FileNo",
                table: "Reimbursables",
                column: "FileNo");

            migrationBuilder.CreateIndex(
                name: "IX_ReleaseOrders_FileNo",
                table: "ReleaseOrders",
                column: "FileNo");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_FileNo_OccurredOn",
                table: "StockMovements",
                columns: new[] { "FileNo", "OccurredOn" });

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_ApiRef",
                table: "Tickets",
                column: "ApiRef",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_Direction_Status",
                table: "Tickets",
                columns: new[] { "Direction", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_FileNo",
                table: "Tickets",
                column: "FileNo");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_ReleaseOrderNo",
                table: "Tickets",
                column: "ReleaseOrderNo");

            migrationBuilder.CreateIndex(
                name: "IX_VesselCosts_Vessel",
                table: "VesselCosts",
                column: "Vessel");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BillsOfLading");

            migrationBuilder.DropTable(
                name: "Documents");

            migrationBuilder.DropTable(
                name: "Invoices");

            migrationBuilder.DropTable(
                name: "JournalLine");

            migrationBuilder.DropTable(
                name: "Reimbursables");

            migrationBuilder.DropTable(
                name: "StockMovements");

            migrationBuilder.DropTable(
                name: "Tariffs");

            migrationBuilder.DropTable(
                name: "Tickets");

            migrationBuilder.DropTable(
                name: "VesselCosts");

            migrationBuilder.DropTable(
                name: "Journals");

            migrationBuilder.DropTable(
                name: "ReleaseOrders");

            migrationBuilder.DropTable(
                name: "Files");

            migrationBuilder.DropSequence(
                name: "api_ref_seq");

            migrationBuilder.DropSequence(
                name: "file_no_seq");

            migrationBuilder.DropSequence(
                name: "invoice_no_seq");

            migrationBuilder.DropSequence(
                name: "release_order_seq");

            migrationBuilder.DropSequence(
                name: "ticket_in_seq");

            migrationBuilder.DropSequence(
                name: "ticket_out_seq");
        }
    }
}
