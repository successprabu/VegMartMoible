using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VegMarket.Api.Migrations
{
    /// <inheritdoc />
    public partial class PartySettlements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Settlements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Settlements", x => x.Id);
                    table.UniqueConstraint("AK_Settlements_OrganizationId_Id", x => new { x.OrganizationId, x.Id });
                    table.CheckConstraint("CK_Settlements_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_Settlements_Branches_OrganizationId_BranchId",
                        columns: x => new { x.OrganizationId, x.BranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Settlements_Parties_OrganizationId_PartyId",
                        columns: x => new { x.OrganizationId, x.PartyId },
                        principalTable: "Parties",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Settlements_Users_OrganizationId_CreatedBy",
                        columns: x => new { x.OrganizationId, x.CreatedBy },
                        principalTable: "Users",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SettlementAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: false),
                    SaleId = table.Column<Guid>(type: "uuid", nullable: true),
                    PurchaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementAllocations", x => x.Id);
                    table.CheckConstraint("CK_SettlementAllocations_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_SettlementAllocations_Bill", "(\"SaleId\" IS NOT NULL AND \"PurchaseId\" IS NULL) OR (\"PurchaseId\" IS NOT NULL AND \"SaleId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_SettlementAllocations_Purchases_OrganizationId_PurchaseId",
                        columns: x => new { x.OrganizationId, x.PurchaseId },
                        principalTable: "Purchases",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SettlementAllocations_Sales_OrganizationId_SaleId",
                        columns: x => new { x.OrganizationId, x.SaleId },
                        principalTable: "Sales",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SettlementAllocations_Settlements_OrganizationId_Settlement~",
                        columns: x => new { x.OrganizationId, x.SettlementId },
                        principalTable: "Settlements",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SettlementPayments",
                columns: table => new
                {
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: false),
                    Mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementPayments", x => new { x.SettlementId, x.Mode });
                    table.CheckConstraint("CK_SettlementPayments_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_SettlementPayments_Settlements_SettlementId",
                        column: x => x.SettlementId,
                        principalTable: "Settlements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SettlementAllocations_OrganizationId_PurchaseId",
                table: "SettlementAllocations",
                columns: new[] { "OrganizationId", "PurchaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_SettlementAllocations_OrganizationId_SaleId",
                table: "SettlementAllocations",
                columns: new[] { "OrganizationId", "SaleId" });

            migrationBuilder.CreateIndex(
                name: "IX_SettlementAllocations_OrganizationId_SettlementId",
                table: "SettlementAllocations",
                columns: new[] { "OrganizationId", "SettlementId" });

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_OrganizationId_BranchId_BusinessDate",
                table: "Settlements",
                columns: new[] { "OrganizationId", "BranchId", "BusinessDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_OrganizationId_BranchId_Kind_Number",
                table: "Settlements",
                columns: new[] { "OrganizationId", "BranchId", "Kind", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_OrganizationId_ClientRequestId",
                table: "Settlements",
                columns: new[] { "OrganizationId", "ClientRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_OrganizationId_CreatedBy",
                table: "Settlements",
                columns: new[] { "OrganizationId", "CreatedBy" });

            migrationBuilder.CreateIndex(
                name: "IX_Settlements_OrganizationId_PartyId",
                table: "Settlements",
                columns: new[] { "OrganizationId", "PartyId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SettlementAllocations");

            migrationBuilder.DropTable(
                name: "SettlementPayments");

            migrationBuilder.DropTable(
                name: "Settlements");
        }
    }
}
