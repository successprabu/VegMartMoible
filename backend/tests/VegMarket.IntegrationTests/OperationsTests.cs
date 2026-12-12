using System.Net;
using System.Net.Http.Json;
using VegMarket.Application;
using VegMarket.Domain;
using Xunit;

namespace VegMarket.IntegrationTests;

public sealed partial class TradeWorkflowTests
{
    [Fact]
    public async Task WastageWritesOffAtFifoCostAndComesOffNetProfit()
    {
        var branch = await NewBranch();
        var spinach = await NewProduct();
        await Purchase(branch, [new(spinach, 10m, 10m)], [new(PaymentMode.Cash, 100m)]);
        await Purchase(branch, [new(spinach, 10m, 20m)], [new(PaymentMode.Cash, 200m)], transport: 30m);
        await Sale(branch, [new(spinach, 5m, 30m)], [new(PaymentMode.Cash, 150m)]);

        // 5 kg left of the ₹10 layer, then 3 kg of the ₹20 layer: ₹50 + ₹60.
        var request = new PostWastage(Guid.NewGuid(), AdjustmentReason.Spoiled, [new(spinach, 8m)], "Rain");
        var wasted = await Post<AdjustmentDocument>(owner, $"/branches/{branch}/wastage", request);
        Assert.Equal(-110m, wasted.Value);
        Assert.Equal(-8m, Assert.Single(wasted.Lines).Difference);
        using (var retried = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/wastage", request, JsonOptions))
            Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
        using (var tooMuch = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/wastage",
            new PostWastage(Guid.NewGuid(), AdjustmentReason.Damaged, [new(spinach, 7.001m)]), JsonOptions))
            Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);
        var stock = await Stock(branch, spinach);
        Assert.Equal(7m, stock.Quantity);
        Assert.Equal(140m, stock.Value);

        var expense = await Post<ExpenseInfo>(owner, $"/branches/{branch}/expenses",
            new PostExpense(Guid.NewGuid(), "Electricity", 25m, PaymentMode.Upi));
        Assert.Equal("E-00001", expense.Number);
        var mistake = await Post<ExpenseInfo>(owner, $"/branches/{branch}/expenses",
            new PostExpense(Guid.NewGuid(), "Tea and snacks", 999m, PaymentMode.Cash));
        Assert.True((await Post<ExpenseInfo>(owner, $"/branches/{branch}/expenses/{mistake.Id}/void", new { })).Voided);

        // Sales ₹150 − FIFO cost ₹50 = ₹100 gross; less ₹25 expenses, ₹30 transport and ₹110 wastage.
        var today = (await owner.GetFromJsonAsync<DaySummary>($"/api/v1/branches/{branch}/today", JsonOptions))!;
        Assert.Equal(100m, today.GrossProfit);
        Assert.Equal(25m, today.Expenses);
        Assert.Equal(110m, today.Wastage);
        Assert.Equal(-65m, today.NetProfit);
        var adjustments = (await owner.GetFromJsonAsync<AdjustmentPage>($"/api/v1/branches/{branch}/adjustments", JsonOptions))!;
        Assert.Equal(AdjustmentReason.Spoiled, Assert.Single(adjustments.Items).Reason);
        var categories = (await owner.GetFromJsonAsync<string[]>("/api/v1/expense-categories", JsonOptions))!;
        Assert.Equal("Transport", categories[0]);
    }

    [Fact]
    public async Task DailyClosingCountsEveryCashMovementAndCarriesTheDrawerForward()
    {
        var branch = await NewBranch();
        var carrot = await NewProduct();
        var customer = await Post<PartyInfo>(owner, "/parties", new CreateParty(PartyKind.Customer, "Night Canteen", null, null));
        var supplier = await Post<PartyInfo>(owner, "/parties", new CreateParty(PartyKind.Supplier, "Hosur Carrots", null, null));
        var purchase = await Purchase(branch, [new(carrot, 20m, 30m)], [new(PaymentMode.Cash, 400m)], supplier.Id, 20m);
        var sale = await Sale(branch, [new(carrot, 10m, 50m)], [new(PaymentMode.Cash, 300m), new(PaymentMode.Upi, 100m)], customer.Id);
        await Post<SettlementDocument>(owner, $"/branches/{branch}/settlements",
            new PostSettlement(Guid.NewGuid(), customer.Id, [new(PaymentMode.Cash, 60m)]));
        await Post<SettlementDocument>(owner, $"/branches/{branch}/settlements",
            new PostSettlement(Guid.NewGuid(), supplier.Id, [new(PaymentMode.Cash, 50m)]));
        await Post<ReturnDocument>(owner, $"/branches/{branch}/sales/{sale.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 1m)], [new(PaymentMode.Cash, 10m)]));
        await Post<ReturnDocument>(owner, $"/branches/{branch}/purchases/{purchase.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 1m)], [new(PaymentMode.Cash, 30m)]));
        await Post<ExpenseInfo>(owner, $"/branches/{branch}/expenses", new PostExpense(Guid.NewGuid(), "Loading", 15m, PaymentMode.Cash));
        await Post<ExpenseInfo>(owner, $"/branches/{branch}/expenses", new PostExpense(Guid.NewGuid(), "Rent", 500m, PaymentMode.Bank));

        var day = (await owner.GetFromJsonAsync<ClosingInfo>($"/api/v1/branches/{branch}/closing", JsonOptions))!;
        Assert.Equal(0m, day.OpeningCash);
        Assert.Equal(300m, day.CashSales);
        Assert.Equal(60m, day.CashCollections);
        Assert.Equal(30m, day.CashPurchaseRefunds);
        Assert.Equal(10m, day.CashSaleRefunds);
        Assert.Equal(400m, day.CashPurchases);
        Assert.Equal(50m, day.CashSupplierPayments);
        Assert.Equal(35m, day.CashExpenses);
        // 300 + 60 + 30 − 10 − 400 − 50 − 35
        Assert.Equal(-105m, day.ExpectedCash);
        Assert.Null(day.Closing);

        var closed = await Post<ClosingInfo>(owner, $"/branches/{branch}/closing", new PostClosing(0m, 0m, "Owner topped up later"));
        Assert.Equal(105m, closed.Closing!.Difference);
        Assert.False(closed.Changed);
        using (var again = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/closing", new PostClosing(0m), JsonOptions))
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        using (var tooMuch = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/closing", new PostClosing(10m, 20m), JsonOptions))
            Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);

        // Cash after the count shows the closing is out of date.
        await Sale(branch, [new(carrot, 1m, 50m)], [new(PaymentMode.Cash, 50m)]);
        var after = (await owner.GetFromJsonAsync<ClosingInfo>($"/api/v1/branches/{branch}/closing", JsonOptions))!;
        Assert.True(after.Changed);
        Assert.True((await owner.GetFromJsonAsync<DaySummary>($"/api/v1/branches/{branch}/today", JsonOptions))!.Closed);
    }
}
