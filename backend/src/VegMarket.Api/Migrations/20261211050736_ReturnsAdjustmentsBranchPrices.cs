using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace VegMarket.Api.Migrations
{
    /// <inheritdoc />
    public partial class ReturnsAdjustmentsBranchPrices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BranchProducts",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    RetailPrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    WholesalePrice = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    MinimumStock = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BranchProducts", x => new { x.OrganizationId, x.BranchId, x.ProductId });
                    table.CheckConstraint("CK_BranchProducts_Values", "(\"RetailPrice\" IS NULL OR \"RetailPrice\" >= 0) AND (\"WholesalePrice\" IS NULL OR \"WholesalePrice\" >= 0) AND (\"MinimumStock\" IS NULL OR \"MinimumStock\" > 0)");
                    table.ForeignKey(
                        name: "FK_BranchProducts_Branches_OrganizationId_BranchId",
                        columns: x => new { x.OrganizationId, x.BranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BranchProducts_Products_OrganizationId_ProductId",
                        columns: x => new { x.OrganizationId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BranchProducts_Users_OrganizationId_UpdatedBy",
                        columns: x => new { x.OrganizationId, x.UpdatedBy },
                        principalTable: "Users",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Returns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    SaleId = table.Column<Guid>(type: "uuid", nullable: true),
                    PurchaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: true),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Total = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Refunded = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Credit = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Cost = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Returns", x => x.Id);
                    table.UniqueConstraint("AK_Returns_OrganizationId_Id", x => new { x.OrganizationId, x.Id });
                    table.CheckConstraint("CK_Returns_Amounts", "\"Total\" >= 0 AND \"Refunded\" >= 0 AND \"Credit\" >= 0 AND \"Cost\" >= 0 AND \"Total\" = \"Refunded\" + \"Credit\"");
                    table.CheckConstraint("CK_Returns_Source", "(\"Kind\" = 'SaleReturn' AND \"SaleId\" IS NOT NULL AND \"PurchaseId\" IS NULL) OR (\"Kind\" = 'PurchaseReturn' AND \"PurchaseId\" IS NOT NULL AND \"SaleId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_Returns_Branches_OrganizationId_BranchId",
                        columns: x => new { x.OrganizationId, x.BranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Returns_Parties_OrganizationId_PartyId",
                        columns: x => new { x.OrganizationId, x.PartyId },
                        principalTable: "Parties",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Returns_Purchases_OrganizationId_PurchaseId",
                        columns: x => new { x.OrganizationId, x.PurchaseId },
                        principalTable: "Purchases",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Returns_Sales_OrganizationId_SaleId",
                        columns: x => new { x.OrganizationId, x.SaleId },
                        principalTable: "Sales",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Returns_Users_OrganizationId_CreatedBy",
                        columns: x => new { x.OrganizationId, x.CreatedBy },
                        principalTable: "Users",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockAdjustments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Value = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockAdjustments", x => x.Id);
                    table.UniqueConstraint("AK_StockAdjustments_OrganizationId_Id", x => new { x.OrganizationId, x.Id });
                    table.ForeignKey(
                        name: "FK_StockAdjustments_Branches_OrganizationId_BranchId",
                        columns: x => new { x.OrganizationId, x.BranchId },
                        principalTable: "Branches",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockAdjustments_Users_OrganizationId_CreatedBy",
                        columns: x => new { x.OrganizationId, x.CreatedBy },
                        principalTable: "Users",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReturnLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReturnId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNumber = table.Column<int>(type: "integer", nullable: false),
                    SourceLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    Cost = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReturnLines", x => x.Id);
                    table.CheckConstraint("CK_ReturnLines_Amounts", "\"Quantity\" > 0 AND \"Rate\" >= 0 AND \"Amount\" >= 0 AND \"Cost\" >= 0");
                    table.ForeignKey(
                        name: "FK_ReturnLines_Products_OrganizationId_ProductId",
                        columns: x => new { x.OrganizationId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnLines_Returns_OrganizationId_ReturnId",
                        columns: x => new { x.OrganizationId, x.ReturnId },
                        principalTable: "Returns",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReturnPayments",
                columns: table => new
                {
                    ReturnId = table.Column<Guid>(type: "uuid", nullable: false),
                    Mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReturnPayments", x => new { x.ReturnId, x.Mode });
                    table.CheckConstraint("CK_ReturnPayments_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_ReturnPayments_Returns_ReturnId",
                        column: x => x.ReturnId,
                        principalTable: "Returns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockAdjustmentLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdjustmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNumber = table.Column<int>(type: "integer", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    SystemQuantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    CountedQuantity = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    Difference = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    Value = table.Column<decimal>(type: "numeric(16,2)", precision: 16, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockAdjustmentLines", x => x.Id);
                    table.CheckConstraint("CK_StockAdjustmentLines_Counted", "\"CountedQuantity\" >= 0 AND \"Difference\" = \"CountedQuantity\" - \"SystemQuantity\"");
                    table.ForeignKey(
                        name: "FK_StockAdjustmentLines_Products_OrganizationId_ProductId",
                        columns: x => new { x.OrganizationId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockAdjustmentLines_StockAdjustments_OrganizationId_Adjust~",
                        columns: x => new { x.OrganizationId, x.AdjustmentId },
                        principalTable: "StockAdjustments",
                        principalColumns: new[] { "OrganizationId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BranchProducts_OrganizationId_ProductId",
                table: "BranchProducts",
                columns: new[] { "OrganizationId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_BranchProducts_OrganizationId_UpdatedBy",
                table: "BranchProducts",
                columns: new[] { "OrganizationId", "UpdatedBy" });

            migrationBuilder.CreateIndex(
                name: "IX_ReturnLines_OrganizationId_ProductId",
                table: "ReturnLines",
                columns: new[] { "OrganizationId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReturnLines_OrganizationId_ReturnId_LineNumber",
                table: "ReturnLines",
                columns: new[] { "OrganizationId", "ReturnId", "LineNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReturnLines_OrganizationId_SourceLineId",
                table: "ReturnLines",
                columns: new[] { "OrganizationId", "SourceLineId" });

            migrationBuilder.CreateIndex(
                name: "IX_Returns_OrganizationId_BranchId_BusinessDate",
                table: "Returns",
                columns: new[] { "OrganizationId", "BranchId", "BusinessDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Returns_OrganizationId_BranchId_Kind_Number",
                table: "Returns",
                columns: new[] { "OrganizationId", "BranchId", "Kind", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Returns_OrganizationId_ClientRequestId",
                table: "Returns",
                columns: new[] { "OrganizationId", "ClientRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Returns_OrganizationId_CreatedBy",
                table: "Returns",
                columns: new[] { "OrganizationId", "CreatedBy" });

            migrationBuilder.CreateIndex(
                name: "IX_Returns_OrganizationId_PartyId",
                table: "Returns",
                columns: new[] { "OrganizationId", "PartyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Returns_OrganizationId_PurchaseId",
                table: "Returns",
                columns: new[] { "OrganizationId", "PurchaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_Returns_OrganizationId_SaleId",
                table: "Returns",
                columns: new[] { "OrganizationId", "SaleId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockAdjustmentLines_OrganizationId_AdjustmentId_LineNumber",
                table: "StockAdjustmentLines",
                columns: new[] { "OrganizationId", "AdjustmentId", "LineNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockAdjustmentLines_OrganizationId_ProductId",
                table: "StockAdjustmentLines",
                columns: new[] { "OrganizationId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockAdjustments_OrganizationId_BranchId_Number",
                table: "StockAdjustments",
                columns: new[] { "OrganizationId", "BranchId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockAdjustments_OrganizationId_ClientRequestId",
                table: "StockAdjustments",
                columns: new[] { "OrganizationId", "ClientRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockAdjustments_OrganizationId_CreatedBy",
                table: "StockAdjustments",
                columns: new[] { "OrganizationId", "CreatedBy" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BranchProducts");

            migrationBuilder.DropTable(
                name: "ReturnLines");

            migrationBuilder.DropTable(
                name: "ReturnPayments");

            migrationBuilder.DropTable(
                name: "StockAdjustmentLines");

            migrationBuilder.DropTable(
                name: "Returns");

            migrationBuilder.DropTable(
                name: "StockAdjustments");
        }
    }
}
