using VegMarket.Application;
using VegMarket.Domain;
using Xunit;

namespace VegMarket.UnitTests;

public sealed class TradeRulesTests
{
    [Theory]
    [InlineData(0.250, 42.50, 0, 10.63)]
    [InlineData(1.750, 33.33, 0, 58.33)]
    [InlineData(2, 50, 5, 95)]
    public void LineAmountRoundsToPaiseBeforeDiscount(decimal quantity, decimal rate, decimal discount, decimal expected) =>
        Assert.Equal(expected, Money.Line(quantity, rate, discount));

    [Fact]
    public void LayerReleasesExactlyItsReceivedValue()
    {
        var layer = new StockLayer
        {
            OrganizationId = Guid.NewGuid(), BranchId = Guid.NewGuid(), ProductId = Guid.NewGuid(),
            SourceLineId = Guid.NewGuid(), Quantity = 3m, RemainingQuantity = 3m, RemainingValue = 10m
        };
        Assert.Equal((1m, 3.33m), layer.Take(1m));
        Assert.Equal((1m, 3.34m), layer.Take(1m));
        Assert.Equal((1m, 3.33m), layer.Take(5m));
        Assert.Equal(0m, layer.RemainingValue);
    }

    [Fact]
    public void SaleValidationGuardsQuantitiesPaymentsAndCredit()
    {
        var product = Guid.NewGuid();
        var validator = new PostSaleValidator();
        var sale = new PostSale(Guid.NewGuid(), null, [new(product, 1.5m, 40m)], [new(PaymentMode.Cash, 60m)]);
        Assert.True(validator.Validate(sale).IsValid);
        Assert.False(validator.Validate(sale with { Lines = [new(product, 1.0005m, 40m)] }).IsValid);
        Assert.False(validator.Validate(sale with { Lines = [new(product, 1m, 40m, 41m)] }).IsValid);
        Assert.False(validator.Validate(sale with { Payments = [new(PaymentMode.Cash, 61m)] }).IsValid);
        Assert.False(validator.Validate(sale with { Payments = [new(PaymentMode.Cash, 30m), new(PaymentMode.Cash, 30m)] }).IsValid);
        Assert.False(validator.Validate(sale with { Payments = [new(PaymentMode.Cash, 50m)] }).IsValid);
        Assert.True(validator.Validate(sale with { Payments = [new(PaymentMode.Cash, 50m)], CustomerId = Guid.NewGuid() }).IsValid);
        Assert.False(validator.Validate(sale with { Lines = [] }).IsValid);
        Assert.False(validator.Validate(sale with { ClientRequestId = Guid.Empty }).IsValid);
    }
}
