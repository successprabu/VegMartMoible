namespace VegMarket.Domain;

public enum SellingUnit { Kilogram, Gram, Piece, Bag, Box, Bunch }

public sealed class ProductCategory
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required string Name { get; set; }
    public required string NormalizedName { get; set; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

public sealed class Product
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required string Code { get; init; }
    public required string Name { get; set; }
    public required Guid CategoryId { get; set; }
    public required SellingUnit Unit { get; init; }
    public bool Active { get; set; } = true;
    /// <summary>Today's default retail rate per selling unit, used to prefill bills.</summary>
    public decimal? RetailPrice { get; set; }
    /// <summary>Today's default wholesale rate per selling unit.</summary>
    public decimal? WholesalePrice { get; set; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}
