namespace VegMarket.Domain;

/// <summary>Count is physical verification. Damaged, Spoiled and WeightLoss are wastage: stock written off at FIFO cost.</summary>
public enum AdjustmentReason { Count, Damaged, Other, Spoiled, WeightLoss }

/// <summary>
/// A sale return (goods back from a customer) or purchase return (goods back to a supplier), always linked to
/// the original bill. Total is what the returned lines were billed at. Refunded is paid back through the
/// payment modes; Credit reduces what is still owed on the original bill. Total = Refunded + Credit.
/// </summary>
public sealed class TradeReturn
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    /// <summary><see cref="DocumentKind.SaleReturn"/> or <see cref="DocumentKind.PurchaseReturn"/>.</summary>
    public required DocumentKind Kind { get; init; }
    public required int Number { get; init; }
    public required Guid ClientRequestId { get; init; }
    public Guid? SaleId { get; init; }
    public Guid? PurchaseId { get; init; }
    /// <summary>The original bill's customer or supplier, copied so party balances need no join.</summary>
    public Guid? PartyId { get; init; }
    public required DateOnly BusinessDate { get; init; }
    public required decimal Total { get; init; }
    public required decimal Refunded { get; init; }
    public required decimal Credit { get; init; }
    /// <summary>FIFO stock value the return moved: back into stock for a sale return, out for a purchase return.</summary>
    public required decimal Cost { get; init; }
    public string? Note { get; init; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<TradeReturnLine> Lines { get; init; } = [];
    public List<TradeReturnPayment> Payments { get; init; } = [];
}

public sealed class TradeReturnLine
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public Guid ReturnId { get; init; }
    public required int LineNumber { get; init; }
    /// <summary>The sale line or purchase line being returned.</summary>
    public required Guid SourceLineId { get; init; }
    public required Guid ProductId { get; init; }
    public required decimal Quantity { get; init; }
    public required decimal Rate { get; init; }
    public required decimal Amount { get; init; }
    public decimal Cost { get; set; }
}

public sealed class TradeReturnPayment
{
    public Guid ReturnId { get; init; }
    public required PaymentMode Mode { get; init; }
    public required decimal Amount { get; init; }
}

/// <summary>Physical verification: the counted quantity replaces the system quantity and the difference is posted.</summary>
public sealed class StockAdjustment
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    public required int Number { get; init; }
    public required Guid ClientRequestId { get; init; }
    public required AdjustmentReason Reason { get; init; }
    public required DateOnly BusinessDate { get; init; }
    /// <summary>Signed change in stock value: gains positive, losses negative.</summary>
    public required decimal Value { get; init; }
    public string? Note { get; init; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<StockAdjustmentLine> Lines { get; init; } = [];
}

public sealed class StockAdjustmentLine
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public Guid AdjustmentId { get; init; }
    public required int LineNumber { get; init; }
    public required Guid ProductId { get; init; }
    public required decimal SystemQuantity { get; init; }
    public required decimal CountedQuantity { get; init; }
    public required decimal Difference { get; init; }
    public required decimal Value { get; init; }
}

/// <summary>Branch overrides for a product: its own selling prices and the minimum stock that raises a low-stock alert.</summary>
public sealed class BranchProduct
{
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    public required Guid ProductId { get; init; }
    public decimal? RetailPrice { get; set; }
    public decimal? WholesalePrice { get; set; }
    public decimal? MinimumStock { get; set; }
    public Guid UpdatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public static class ReturnMath
{
    /// <summary>
    /// The share of a posted line figure (amount or cost) for a returned quantity. Shares are proportional and
    /// rounded to paise; the return that takes the last of the line takes whatever is left, so every return of a
    /// line adds up to exactly what the line was posted at.
    /// </summary>
    public static decimal Share(decimal posted, decimal lineQuantity, decimal alreadyReturnedQuantity,
        decimal alreadyReturned, decimal quantity)
    {
        var remaining = posted - alreadyReturned;
        if (alreadyReturnedQuantity + quantity == lineQuantity)
            return remaining;
        return Math.Min(remaining, Money.Round(posted * quantity / lineQuantity));
    }
}
