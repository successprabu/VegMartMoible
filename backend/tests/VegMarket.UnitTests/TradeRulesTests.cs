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
    public void SettlementsFillTheBillsInOrderAndNeverOverpay()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var shares = SettlementMath.Allocate(350m, [(a, 300m), (b, 0m), (c, 200m)]);
        Assert.Equal([(a, 300m), (c, 50m)], shares);
        Assert.Throws<InvalidOperationException>(() => SettlementMath.Allocate(600m, [(a, 300m), (c, 200m)]));
    }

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

    [Fact]
    public void ReturnSharesAddUpToTheLine()
    {
        // ₹10.00 for 3 kg returned a kilogram at a time: 3.33 + 3.33 + 3.34.
        decimal returnedQuantity = 0, returned = 0;
        var shares = new List<decimal>();
        foreach (var quantity in new[] { 1m, 1m, 1m })
        {
            var share = ReturnMath.Share(10m, 3m, returnedQuantity, returned, quantity);
            shares.Add(share);
            returnedQuantity += quantity;
            returned += share;
        }
        Assert.Equal([3.33m, 3.33m, 3.34m], shares);
        // A share never takes more than is left, even when rounding up.
        Assert.Equal(0m, ReturnMath.Share(0.01m, 1m, 0.5m, 0.01m, 0.25m));
    }

    [Fact]
    public void ReturnsAndCountsAreValidated()
    {
        var returns = new PostReturnValidator();
        var input = new PostReturn(Guid.NewGuid(), [new(1, 2m)], []);
        Assert.True(returns.Validate(input).IsValid);
        Assert.False(returns.Validate(input with { Lines = [new(1, 1m), new(1, 1m)] }).IsValid);
        Assert.False(returns.Validate(input with { Lines = [new(1, 0.0005m)] }).IsValid);
        Assert.False(returns.Validate(input with { Payments = [new(PaymentMode.Cash, 1m), new(PaymentMode.Cash, 2m)] }).IsValid);

        var counts = new PostAdjustmentValidator();
        var count = new PostAdjustment(Guid.NewGuid(), AdjustmentReason.Count, [new(Guid.NewGuid(), 0m)]);
        Assert.True(counts.Validate(count).IsValid);
        Assert.False(counts.Validate(count with { Reason = AdjustmentReason.Other }).IsValid);
        Assert.True(counts.Validate(count with { Reason = AdjustmentReason.Other, Note = "Found in cold room" }).IsValid);

        var settings = new SaveBranchProductValidator();
        Assert.True(settings.Validate(new SaveBranchProduct(null, null, null)).IsValid);
        Assert.False(settings.Validate(new SaveBranchProduct(1.005m, null, null)).IsValid);
        Assert.False(settings.Validate(new SaveBranchProduct(null, null, 0m)).IsValid);
    }
}
