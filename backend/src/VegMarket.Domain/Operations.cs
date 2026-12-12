namespace VegMarket.Domain;

/// <summary>
/// A branch operating expense such as rent, electricity, loading or salaries. Category is free text so a business can
/// use its own names; the app offers common ones. A mistaken expense is voided, never deleted, and drops out of totals.
/// </summary>
public sealed class Expense
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    public required int Number { get; init; }
    public required Guid ClientRequestId { get; init; }
    public required DateOnly BusinessDate { get; init; }
    public required string Category { get; init; }
    public required decimal Amount { get; init; }
    public required PaymentMode Mode { get; init; }
    public string? Note { get; init; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? VoidedAt { get; set; }
    public Guid? VoidedBy { get; set; }
}

/// <summary>
/// The cash count at the end of a business day. Expected cash is the opening cash plus every cash movement of the day;
/// the difference is what was counted less what was expected. TakenOut is cash removed from the drawer (to the bank or
/// the owner), so the next day opens with Counted − TakenOut.
/// </summary>
public sealed class DailyClosing
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    public required DateOnly BusinessDate { get; init; }
    public required decimal OpeningCash { get; init; }
    public required decimal CashSales { get; init; }
    public required decimal CashCollections { get; init; }
    public required decimal CashPurchaseRefunds { get; init; }
    public required decimal CashSaleRefunds { get; init; }
    public required decimal CashPurchases { get; init; }
    public required decimal CashSupplierPayments { get; init; }
    public required decimal CashExpenses { get; init; }
    public required decimal ExpectedCash { get; init; }
    public required decimal CountedCash { get; init; }
    public required decimal Difference { get; init; }
    public required decimal TakenOut { get; init; }
    public string? Note { get; init; }
    public Guid ClosedBy { get; init; }
    public DateTimeOffset ClosedAt { get; init; }
}

/// <summary>The cash movements of one branch day, in the order they appear on the closing screen.</summary>
public sealed record CashDay(decimal OpeningCash, decimal CashSales, decimal CashCollections, decimal CashPurchaseRefunds,
    decimal CashSaleRefunds, decimal CashPurchases, decimal CashSupplierPayments, decimal CashExpenses)
{
    public decimal Expected => OpeningCash + CashSales + CashCollections + CashPurchaseRefunds
        - CashSaleRefunds - CashPurchases - CashSupplierPayments - CashExpenses;
}
