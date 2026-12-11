using System.Net;
using System.Net.Http.Json;
using VegMarket.Application;
using VegMarket.Domain;
using Xunit;

namespace VegMarket.IntegrationTests;

public sealed partial class TradeWorkflowTests
{
    [Fact]
    public async Task SaleReturnsRestoreStockAtTheirCostAndComeOffTheCredit()
    {
        var branch = await NewBranch();
        var tomato = await NewProduct();
        var customer = await Post<PartyInfo>(owner, "/parties", new CreateParty(PartyKind.Customer, "Hotel Annapoorna", null, null));
        await Purchase(branch, [new(tomato, 10m, 20m)], [new(PaymentMode.Cash, 200m)]);
        await Purchase(branch, [new(tomato, 10m, 30m)], [new(PaymentMode.Cash, 300m)]);
        // 15 kg for ₹600, ₹100 paid and ₹500 on credit. FIFO cost ₹200 + ₹150 = ₹350.
        var sale = await Sale(branch, [new(tomato, 15m, 40m)], [new(PaymentMode.Cash, 100m)], customer.Id);
        Assert.Equal(350m, sale.CostOfGoods);

        var request = new PostReturn(Guid.NewGuid(), [new(1, 5m)], []);
        var first = await Post<ReturnDocument>(owner, $"/branches/{branch}/sales/{sale.Id}/returns", request);
        Assert.Equal("SR-00001", first.Number);
        Assert.Equal(sale.Number, first.SourceNumber);
        Assert.Equal(200m, first.Total);
        Assert.Equal(200m, first.Credit);
        Assert.Equal(116.67m, first.Cost);
        using (var retried = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales/{sale.Id}/returns", request, JsonOptions))
        {
            Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
            Assert.Equal(first.Id, (await retried.Content.ReadFromJsonAsync<ReturnDocument>(JsonOptions))!.Id);
        }
        var stock = await Stock(branch, tomato);
        Assert.Equal(10m, stock.Quantity);
        Assert.Equal(266.67m, stock.Value);
        var bill = (await owner.GetFromJsonAsync<TradeDocument>($"/api/v1/branches/{branch}/sales/{sale.Id}", JsonOptions))!;
        Assert.Equal(300m, bill.Outstanding);
        Assert.Equal(5m, Assert.Single(bill.Lines).Returned);
        Assert.Equal(200m, bill.Lines[0].ReturnedAmount);
        Assert.Equal("SR-00001", Assert.Single(bill.Returns).Number);

        // Only ₹300 is still owed, so returning the last ₹400 needs at least ₹100 paid back.
        using (var tooMuchCredit = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales/{sale.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 10m)], []), JsonOptions))
            Assert.Equal(HttpStatusCode.BadRequest, tooMuchCredit.StatusCode);
        var rest = await Post<ReturnDocument>(owner, $"/branches/{branch}/sales/{sale.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 10m)], [new(PaymentMode.Cash, 100m)]));
        // The last return takes exactly what is left of the line's amount and cost.
        Assert.Equal(400m, rest.Total);
        Assert.Equal(300m, rest.Credit);
        Assert.Equal(233.33m, rest.Cost);
        using (var nothingLeft = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales/{sale.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 0.001m)], [new(PaymentMode.Cash, 0.01m)]), JsonOptions))
            Assert.Equal(HttpStatusCode.Conflict, nothingLeft.StatusCode);

        stock = await Stock(branch, tomato);
        Assert.Equal(20m, stock.Quantity);
        Assert.Equal(500m, stock.Value);
        var customers = (await owner.GetFromJsonAsync<PartyInfo[]>("/api/v1/parties?kind=Customer&search=annapoorna", JsonOptions))!;
        Assert.Equal(0m, Assert.Single(customers).Balance);
        var today = (await owner.GetFromJsonAsync<DaySummary>($"/api/v1/branches/{branch}/today", JsonOptions))!;
        Assert.Equal(600m, today.SalesReturns);
        Assert.Equal(0m, today.CostOfGoods);
        Assert.Equal(0m, today.GrossProfit);
        var movements = (await owner.GetFromJsonAsync<MovementPage>(
            $"/api/v1/branches/{branch}/stock/{tomato}/movements", JsonOptions))!;
        Assert.Equal(MovementKind.SaleReturn, movements.Items[0].Kind);
        Assert.Equal("SR-00002", movements.Items[0].DocumentNumber);
        var page = (await owner.GetFromJsonAsync<ReturnPage>($"/api/v1/branches/{branch}/returns?kind=SaleReturn", JsonOptions))!;
        Assert.Equal(["SR-00002", "SR-00001"], page.Items.Select(r => r.Number));
    }

    [Fact]
    public async Task PurchaseReturnsTakeTheirOwnBatchFirstAndNeverGoNegative()
    {
        var branch = await NewBranch();
        var onion = await NewProduct();
        var supplier = await Post<PartyInfo>(owner, "/parties", new CreateParty(PartyKind.Supplier, "Kovai Traders", null, null));
        var onCredit = await Purchase(branch, [new(onion, 10m, 20m)], [], supplier.Id);
        var paid = await Purchase(branch, [new(onion, 10m, 30m)], [new(PaymentMode.Cash, 300m)], supplier.Id);

        // The paid bill owes nothing, so the supplier pays the whole return back.
        using (var mustRefund = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/purchases/{paid.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 4m)], []), JsonOptions))
            Assert.Equal(HttpStatusCode.BadRequest, mustRefund.StatusCode);
        var back = await Post<ReturnDocument>(owner, $"/branches/{branch}/purchases/{paid.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 4m)], [new(PaymentMode.Cash, 120m)]));
        Assert.Equal("PR-00001", back.Number);
        Assert.Equal(120m, back.Cost);
        var stock = await Stock(branch, onion);
        Assert.Equal(16m, stock.Quantity);
        Assert.Equal(380m, stock.Value);

        var credit = await Post<ReturnDocument>(owner, $"/branches/{branch}/purchases/{onCredit.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 4m)], []));
        Assert.Equal(80m, credit.Credit);
        Assert.Equal(80m, credit.Cost);
        var suppliers = (await owner.GetFromJsonAsync<PartyInfo[]>("/api/v1/parties?kind=Supplier&search=kovai", JsonOptions))!;
        Assert.Equal(120m, Assert.Single(suppliers).Balance);

        await Sale(branch, [new(onion, 11m, 40m)], [new(PaymentMode.Cash, 440m)]);
        using var short_ = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/purchases/{paid.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 2m)], [new(PaymentMode.Cash, 60m)]), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, short_.StatusCode);
        Assert.Contains("shortages", await short_.Content.ReadAsStringAsync());
        stock = await Stock(branch, onion);
        Assert.Equal(1m, stock.Quantity);
        Assert.Equal(30m, stock.Value);

        using var otherBranch = await owner.PostAsJsonAsync($"/api/v1/branches/{await NewBranch()}/purchases/{paid.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 1m)], [new(PaymentMode.Cash, 30m)]), JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, otherBranch.StatusCode);
    }

    [Fact]
    public async Task ConcurrentReturnsNeverReturnMoreThanWasSold()
    {
        var branch = await NewBranch();
        var beans = await NewProduct();
        await Purchase(branch, [new(beans, 10m, 20m)], [new(PaymentMode.Cash, 200m)]);
        var sale = await Sale(branch, [new(beans, 6m, 30m)], [new(PaymentMode.Cash, 180m)]);
        var attempts = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            using var response = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales/{sale.Id}/returns",
                new PostReturn(Guid.NewGuid(), [new(1, 2m)], [new(PaymentMode.Cash, 60m)]), JsonOptions);
            return response.StatusCode;
        }));
        Assert.Equal(3, attempts.Count(s => s == HttpStatusCode.Created));
        Assert.Equal(3, attempts.Count(s => s == HttpStatusCode.Conflict));
        var stock = await Stock(branch, beans);
        Assert.Equal(10m, stock.Quantity);
        Assert.Equal(200m, stock.Value);
    }

    [Fact]
    public async Task StockCountsPostTheDifferenceAtFifoCost()
    {
        var branch = await NewBranch();
        var carrot = await NewProduct();
        await Purchase(branch, [new(carrot, 10m, 20m)], [new(PaymentMode.Cash, 200m)]);
        await Purchase(branch, [new(carrot, 10m, 30m)], [new(PaymentMode.Cash, 300m)]);

        // Five kilograms short: the oldest batch goes first, at ₹20.
        var loss = await Post<AdjustmentDocument>(owner, $"/branches/{branch}/stock-adjustments",
            new PostAdjustment(Guid.NewGuid(), AdjustmentReason.Count, [new(carrot, 15m)]));
        Assert.Equal("A-00001", loss.Number);
        var line = Assert.Single(loss.Lines);
        Assert.Equal(20m, line.SystemQuantity);
        Assert.Equal(-5m, line.Difference);
        Assert.Equal(-100m, line.Value);

        // Two found: valued at the average cost on hand, ₹400 ÷ 15 kg.
        var gain = await Post<AdjustmentDocument>(owner, $"/branches/{branch}/stock-adjustments",
            new PostAdjustment(Guid.NewGuid(), AdjustmentReason.Count, [new(carrot, 17m)]));
        Assert.Equal(53.33m, gain.Value);
        var stock = await Stock(branch, carrot);
        Assert.Equal(17m, stock.Quantity);
        Assert.Equal(453.33m, stock.Value);

        var empty = await Post<AdjustmentDocument>(owner, $"/branches/{branch}/stock-adjustments",
            new PostAdjustment(Guid.NewGuid(), AdjustmentReason.Damaged, [new(carrot, 0m)], "Rotten"));
        Assert.Equal(-453.33m, empty.Value);
        stock = await Stock(branch, carrot);
        Assert.Equal(0m, stock.Quantity);
        Assert.Equal(0m, stock.Value);
        var movements = (await owner.GetFromJsonAsync<MovementPage>(
            $"/api/v1/branches/{branch}/stock/{carrot}/movements", JsonOptions))!;
        Assert.Equal(["A-00003", "A-00002", "A-00001"], movements.Items.Take(3).Select(m => m.DocumentNumber));

        using (var noReason = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/stock-adjustments",
            new PostAdjustment(Guid.NewGuid(), AdjustmentReason.Other, [new(carrot, 1m)]), JsonOptions))
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        using (var negative = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/stock-adjustments",
            new PostAdjustment(Guid.NewGuid(), AdjustmentReason.Count, [new(carrot, -1m)]), JsonOptions))
            Assert.Equal(HttpStatusCode.BadRequest, negative.StatusCode);

        using var staff = await StaffClient(branch);
        using var denied = await staff.PostAsJsonAsync($"/api/v1/branches/{branch}/stock-adjustments",
            new PostAdjustment(Guid.NewGuid(), AdjustmentReason.Count, [new(carrot, 5m)]), JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task BranchPricesOverrideTheCatalogAndMinimumStockRaisesAlerts()
    {
        var branch = await NewBranch();
        var other = await NewBranch();
        var brinjal = await NewProduct(retail: 40m);

        using (var saved = await owner.PutAsJsonAsync($"/api/v1/branches/{branch}/products/{brinjal}/settings",
            new SaveBranchProduct(45m, null, 5m), JsonOptions))
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var item = await Stock(branch, brinjal);
        Assert.Equal(45m, item.RetailPrice);
        Assert.Equal(45m, item.BranchRetailPrice);
        Assert.Equal(5m, item.MinimumStock);
        Assert.True(item.Low);
        Assert.Equal(40m, (await Stock(other, brinjal)).RetailPrice);
        Assert.False((await Stock(other, brinjal)).Low);
        var today = (await owner.GetFromJsonAsync<DaySummary>($"/api/v1/branches/{branch}/today", JsonOptions))!;
        Assert.Equal(1, today.LowStock);
        var low = (await owner.GetFromJsonAsync<StockPage>($"/api/v1/branches/{branch}/stock?low=true", JsonOptions))!;
        Assert.Equal(brinjal, Assert.Single(low.Items).ProductId);

        await Purchase(branch, [new(brinjal, 8m, 25m)], [new(PaymentMode.Cash, 200m)]);
        Assert.False((await Stock(branch, brinjal)).Low);
        today = (await owner.GetFromJsonAsync<DaySummary>($"/api/v1/branches/{branch}/today", JsonOptions))!;
        Assert.Equal(0, today.LowStock);

        using var staff = await StaffClient(branch);
        using (var denied = await staff.PutAsJsonAsync($"/api/v1/branches/{branch}/products/{brinjal}/settings",
            new SaveBranchProduct(1m, null, null), JsonOptions))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using (var cleared = await owner.PutAsJsonAsync($"/api/v1/branches/{branch}/products/{brinjal}/settings",
            new SaveBranchProduct(null, null, null), JsonOptions))
            Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        item = await Stock(branch, brinjal);
        Assert.Equal(40m, item.RetailPrice);
        Assert.Null(item.MinimumStock);
    }

    private async Task<HttpClient> StaffClient(Guid branch)
    {
        var login = $"staff{Random.Shared.Next(1_000_000)}";
        await Post<UserInfo>(owner, "/users", new CreateUser(login, "Counter", "test-only-passphrase", AccountRole.Staff,
            [new(branch, false)]));
        var staff = factory.Client();
        await Login(staff, "north", login);
        return staff;
    }
}
