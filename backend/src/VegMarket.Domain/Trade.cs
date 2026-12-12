namespace VegMarket.Domain;

public enum PartyKind { Customer, Supplier }

public enum PaymentMode { Cash, Upi, Card, Bank }

public enum DocumentKind { Purchase, Sale, SaleReturn, PurchaseReturn, Adjustment, Collection, SupplierPayment, Expense, Transfer }

public enum MovementKind { Purchase, Sale, SaleReturn, PurchaseReturn, Adjustment, TransferOut, TransferIn }

/// <summary>A customer or a supplier/farmer of the organization.</summary>
public sealed class Party
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required PartyKind Kind { get; init; }
    public required string Name { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public bool Active { get; set; } = true;
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

/// <summary>Next document number per branch and document kind.</summary>
public sealed class DocumentCounter
{
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    public required DocumentKind Kind { get; init; }
    public int Last { get; set; }
}

public sealed class Purchase
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    public required int Number { get; init; }
    public required Guid ClientRequestId { get; init; }
    public Guid? SupplierId { get; init; }
    public required DateOnly BusinessDate { get; init; }
    public required decimal Total { get; init; }
    public required decimal Paid { get; init; }
    public required decimal Balance { get; init; }
    /// <summary>Transport and loading paid for this purchase: an operating expense, never inventory cost.</summary>
    public required decimal TransportCharges { get; init; }
    public string? Note { get; init; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<PurchaseLine> Lines { get; init; } = [];
    public List<PurchasePayment> Payments { get; init; } = [];
}

public sealed class PurchaseLine
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public Guid PurchaseId { get; init; }
    public required int LineNumber { get; init; }
    public required Guid ProductId { get; init; }
    public required decimal Quantity { get; init; }
    public required decimal Rate { get; init; }
    public required decimal Discount { get; init; }
    public required decimal Amount { get; init; }
}

public sealed class PurchasePayment
{
    public Guid PurchaseId { get; init; }
    public required PaymentMode Mode { get; init; }
    public required decimal Amount { get; init; }
}

public sealed class Sale
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    public required int Number { get; init; }
    public required Guid ClientRequestId { get; init; }
    public Guid? CustomerId { get; init; }
    public required DateOnly BusinessDate { get; init; }
    public required decimal Total { get; init; }
    public required decimal Paid { get; init; }
    public required decimal Balance { get; init; }
    public required decimal CostOfGoods { get; init; }
    public string? Note { get; init; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<SaleLine> Lines { get; init; } = [];
    public List<SalePayment> Payments { get; init; } = [];
}

public sealed class SaleLine
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public Guid SaleId { get; init; }
    public required int LineNumber { get; init; }
    public required Guid ProductId { get; init; }
    public required decimal Quantity { get; init; }
    public required decimal Rate { get; init; }
    public required decimal Discount { get; init; }
    public required decimal Amount { get; init; }
    /// <summary>FIFO cost of the quantity sold, kept for returns and profit.</summary>
    public decimal Cost { get; set; }
}

public sealed class SalePayment
{
    public Guid SaleId { get; init; }
    public required PaymentMode Mode { get; init; }
    public required decimal Amount { get; init; }
}

/// <summary>Quantity and FIFO value on hand for one product in one branch. Locked while posting.</summary>
public sealed class StockBalance
{
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    public required Guid ProductId { get; init; }
    public decimal Quantity { get; set; }
    public decimal Value { get; set; }
}

/// <summary>A FIFO cost layer created by a receipt such as a purchase line.</summary>
public sealed class StockLayer
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    public required Guid ProductId { get; init; }
    public required Guid SourceLineId { get; init; }
    public required decimal Quantity { get; init; }
    public required decimal RemainingQuantity { get; set; }
    public required decimal RemainingValue { get; set; }
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Takes up to <paramref name="quantity"/> from this layer and returns the quantity and cost taken.
    /// Cost is proportional to the remaining value and rounded to paise; the last unit takes whatever
    /// value remains, so a layer always releases exactly the amount it was received at.
    /// </summary>
    public (decimal Quantity, decimal Cost) Take(decimal quantity)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity));
        var taken = Math.Min(quantity, RemainingQuantity);
        var cost = taken == RemainingQuantity
            ? RemainingValue
            : Money.Round(RemainingValue * taken / RemainingQuantity);
        RemainingQuantity -= taken;
        RemainingValue -= cost;
        return (taken, cost);
    }
}

/// <summary>Immutable stock ledger entry. Quantity and value are signed: receipts positive, issues negative.</summary>
public sealed class StockMovement
{
    public long Id { get; init; }
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    public required Guid ProductId { get; init; }
    public required MovementKind Kind { get; init; }
    public required Guid DocumentId { get; init; }
    public required int DocumentNumber { get; init; }
    public required decimal Quantity { get; init; }
    public required decimal Value { get; init; }
    public required decimal QuantityAfter { get; init; }
    public required DateOnly BusinessDate { get; init; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public static class Money
{
    /// <summary>Rounds to the nearest paise, halves away from zero.</summary>
    public static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>A line's posted amount: quantity × rate rounded to paise, less the line discount.</summary>
    public static decimal Line(decimal quantity, decimal rate, decimal discount) => Round(quantity * rate) - discount;
}
