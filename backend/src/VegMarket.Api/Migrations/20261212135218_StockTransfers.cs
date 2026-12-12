using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VegMarket.Api.Migrations
{
    /// <inheritdoc />
    public partial class StockTransfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StockTransfers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromBranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    ToBranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ReceiptNote = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DispatchedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DispatchedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DispatchDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ReceivedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReceiptDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CancelledBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CancelledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockTransfers", x => x.Id);
                    table.UniqueConstraint("AK_StockTransfers_OrganizationId_Id", x => new { x.OrganizationId, x.Id });
                    table.CheckConstraint("CK_StockTransfers_Branches", "\"FromBranchId\" <> \"ToBranchId\"");
                    table.ForeignKey(
                        name: "FK_StockTransfers_Branches_OrganizationId_FromBranchId",
                        columns: x => new { x.OrganizationId, x.FromBranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockTransfers_Branches_OrganizationId_ToBranchId",
                        columns: x => new { x.OrganizationId, x.ToBranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockTransfers_Users_OrganizationId_RequestedBy",
                        columns: x => new { x.OrganizationId, x.RequestedBy },
                        principalTable: "Users",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockTransferLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    TransferId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNumber = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Requested = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    Dispatched = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    Cost = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false),
                    Received = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    ReceivedValue = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockTransferLines", x => x.Id);
                    table.CheckConstraint("CK_StockTransferLines_Quantities", "\"Requested\" > 0 AND (\"Dispatched\" IS NULL OR \"Dispatched\" >= 0) AND (\"Received\" IS NULL OR (\"Received\" >= 0 AND \"Received\" <= \"Dispatched\")) AND \"Cost\" >= 0 AND \"ReceivedValue\" >= 0 AND \"ReceivedValue\" <= \"Cost\"");
                    table.ForeignKey(
                        name: "FK_StockTransferLines_Products_OrganizationId_ProductId",
                        columns: x => new { x.OrganizationId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockTransferLines_StockTransfers_OrganizationId_TransferId",
                        columns: x => new { x.OrganizationId, x.TransferId },
                        principalTable: "StockTransfers",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StockTransferLines_OrganizationId_ProductId",
                table: "StockTransferLines",
                columns: new[] { "OrganizationId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockTransferLines_OrganizationId_TransferId_LineNumber",
                table: "StockTransferLines",
                columns: new[] { "OrganizationId", "TransferId", "LineNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_OrganizationId_ClientRequestId",
                table: "StockTransfers",
                columns: new[] { "OrganizationId", "ClientRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_OrganizationId_FromBranchId_Id",
                table: "StockTransfers",
                columns: new[] { "OrganizationId", "FromBranchId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_OrganizationId_FromBranchId_Number",
                table: "StockTransfers",
                columns: new[] { "OrganizationId", "FromBranchId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_OrganizationId_RequestedBy",
                table: "StockTransfers",
                columns: new[] { "OrganizationId", "RequestedBy" });

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_OrganizationId_ToBranchId_Id",
                table: "StockTransfers",
                columns: new[] { "OrganizationId", "ToBranchId", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StockTransferLines");

            migrationBuilder.DropTable(
                name: "StockTransfers");
        }
    }
}
