namespace VegMarket.Domain;

/// <summary>
/// Money received from a customer (a collection) or paid to a supplier against bills left on credit.
/// Kind follows the party: <see cref="PartyKind.Customer"/> is a collection, <see cref="PartyKind.Supplier"/> a payment.
/// Amount is the sum of the payments and is fully allocated to open bills, oldest first, so a party balance never
/// goes below zero and each bill knows what is still owed on it.
/// </summary>
public sealed class Settlement
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    /// <summary>The branch whose cash drawer or account took or paid the money.</summary>
    public required Guid BranchId { get; init; }
    public required PartyKind Kind { get; init; }
    public required int Number { get; init; }
    public required Guid ClientRequestId { get; init; }
    public required Guid PartyId { get; init; }
    public required DateOnly BusinessDate { get; init; }
    public required decimal Amount { get; init; }
    public string? Note { get; init; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<SettlementPayment> Payments { get; init; } = [];
    public List<SettlementAllocation> Allocations { get; init; } = [];
}

public sealed class SettlementPayment
{
    public Guid SettlementId { get; init; }
    public required PaymentMode Mode { get; init; }
    public required decimal Amount { get; init; }
}

/// <summary>The part of a settlement that clears one sale (collection) or one purchase (supplier payment).</summary>
public sealed class SettlementAllocation
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public Guid SettlementId { get; init; }
    public Guid? SaleId { get; init; }
    public Guid? PurchaseId { get; init; }
    public required decimal Amount { get; init; }
}

public static class SettlementMath
{
    /// <summary>
    /// Spreads an amount over open bills in the order given and returns how much goes to each.
    /// The caller has checked that the bills owe at least the amount.
    /// </summary>
    public static List<(Guid BillId, decimal Amount)> Allocate(decimal amount, IEnumerable<(Guid BillId, decimal Owed)> bills)
    {
        var result = new List<(Guid, decimal)>();
        foreach (var (billId, owed) in bills)
        {
            if (amount <= 0)
                break;
            if (owed <= 0)
                continue;
            var share = Math.Min(owed, amount);
            result.Add((billId, share));
            amount -= share;
        }
        if (amount != 0)
            throw new InvalidOperationException("The open bills do not cover the amount.");
        return result;
    }
}
