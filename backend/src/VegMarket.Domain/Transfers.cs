namespace VegMarket.Domain;

/// <summary>Requested → Dispatched (in transit) → Received. Only a request that has not left can be cancelled.</summary>
public enum TransferStatus { Requested, Dispatched, Received, Cancelled }

/// <summary>
/// Stock moved from one branch to another. Dispatch takes the goods out of the source branch at FIFO cost; receipt
/// adds what arrived to the destination at that cost. Anything dispatched but not received is a transit shortage,
/// written off at its share of the cost on the day of receipt.
/// </summary>
public sealed class StockTransfer
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required Guid FromBranchId { get; init; }
    public required Guid ToBranchId { get; init; }
    /// <summary>Numbered per source branch.</summary>
    public required int Number { get; init; }
    public required Guid ClientRequestId { get; init; }
    public TransferStatus Status { get; set; }
    public string? Note { get; init; }
    public string? ReceiptNote { get; set; }
    public Guid RequestedBy { get; init; }
    public DateTimeOffset RequestedAt { get; init; }
    public Guid? DispatchedBy { get; set; }
    public DateTimeOffset? DispatchedAt { get; set; }
    public DateOnly? DispatchDate { get; set; }
    public Guid? ReceivedBy { get; set; }
    public DateTimeOffset? ReceivedAt { get; set; }
    public DateOnly? ReceiptDate { get; set; }
    public Guid? CancelledBy { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public List<StockTransferLine> Lines { get; init; } = [];
}

public sealed class StockTransferLine
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public Guid TransferId { get; init; }
    public required int LineNumber { get; init; }
    public required Guid ProductId { get; init; }
    public required decimal Requested { get; init; }
    public decimal? Dispatched { get; set; }
    /// <summary>FIFO cost of the dispatched quantity.</summary>
    public decimal Cost { get; set; }
    public decimal? Received { get; set; }
    /// <summary>Cost of what arrived; Cost − ReceivedValue is the transit shortage.</summary>
    public decimal ReceivedValue { get; set; }
}
