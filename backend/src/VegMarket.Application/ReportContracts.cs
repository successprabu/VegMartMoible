namespace VegMarket.Application;

/// <summary>
/// Totals for a period over one branch or every branch the account can use. Cost-based figures (cost of goods, gross
/// and net profit, wastage, stock value) are null for staff. Net sales are billed sales less sale returns; expenses
/// include purchase transport; wastage includes stock count differences and transit shortages.
/// </summary>
public sealed record ReportTotals(int Bills, decimal Sales, decimal SalesReturns, decimal NetSales, decimal? CostOfGoods,
    decimal? GrossProfit, decimal Expenses, decimal? Wastage, decimal? NetProfit, decimal Purchases,
    decimal PurchaseReturns, decimal Collections, decimal SupplierPayments);
public sealed record ReportDay(DateOnly Date, decimal NetSales, decimal? GrossProfit, decimal Expenses);
public sealed record ReportBranch(Guid BranchId, string Name, decimal NetSales, decimal? GrossProfit, decimal? NetProfit,
    decimal Receivable, decimal? StockValue);
public sealed record ReportProduct(Guid ProductId, string Name, string Unit, decimal Quantity, decimal Amount);
/// <summary>Receivable and Payable are what is still owed on the branches' bills now, whatever the period.</summary>
public sealed record BusinessReport(DateOnly From, DateOnly To, Guid? BranchId, ReportTotals Totals,
    decimal Receivable, decimal Payable, decimal? StockValue, IReadOnlyList<ReportDay> Days,
    IReadOnlyList<ReportBranch> Branches, IReadOnlyList<ReportProduct> TopProducts);
