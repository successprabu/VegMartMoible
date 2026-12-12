using System.Net;
using System.Net.Http.Json;
using VegMarket.Application;
using VegMarket.Domain;
using Xunit;

namespace VegMarket.IntegrationTests;

public sealed partial class TradeWorkflowTests
{
    [Fact]
    public async Task ReportsAddUpProfitAndWhatIsOwedPerBranch()
    {
        var branch = await NewBranch();
        var other = await NewBranch();
        var mango = await NewProduct();
        var customer = await Post<PartyInfo>(owner, "/parties", new CreateParty(PartyKind.Customer, "Fruit Juice Corner", null, null));
        await Purchase(branch, [new(mango, 20m, 50m)], [new(PaymentMode.Cash, 1000m)], transport: 40m);
        var sale = await Sale(branch, [new(mango, 10m, 80m)], [new(PaymentMode.Cash, 300m)], customer.Id);
        await Post<ReturnDocument>(owner, $"/branches/{branch}/sales/{sale.Id}/returns", new PostReturn(Guid.NewGuid(), [new(1, 1m)], []));
        await Post<SettlementDocument>(owner, $"/branches/{branch}/settlements",
            new PostSettlement(Guid.NewGuid(), customer.Id, [new(PaymentMode.Upi, 100m)]));
        await Post<ExpenseInfo>(owner, $"/branches/{branch}/expenses", new PostExpense(Guid.NewGuid(), "Rent", 60m, PaymentMode.Cash));
        await Post<AdjustmentDocument>(owner, $"/branches/{branch}/wastage",
            new PostWastage(Guid.NewGuid(), AdjustmentReason.Spoiled, [new(mango, 2m)]));

        var report = (await owner.GetFromJsonAsync<BusinessReport>($"/api/v1/reports/summary?branchId={branch}", JsonOptions))!;
        // Net sales 800 − 80 = 720; cost 500 − 50 = 450; expenses 60 + 40 transport; wastage 2 kg × 50.
        Assert.Equal(720m, report.Totals.NetSales);
        Assert.Equal(270m, report.Totals.GrossProfit);
        Assert.Equal(100m, report.Totals.Expenses);
        Assert.Equal(100m, report.Totals.Wastage);
        Assert.Equal(70m, report.Totals.NetProfit);
        Assert.Equal(100m, report.Totals.Collections);
        // 500 on credit, 80 returned off it, 100 collected.
        Assert.Equal(320m, report.Receivable);
        Assert.Equal(450m, report.StockValue);
        Assert.Equal(720m, Assert.Single(report.Days).NetSales);
        Assert.Equal(mango, Assert.Single(report.TopProducts).ProductId);
        Assert.Equal(70m, Assert.Single(report.Branches).NetProfit);

        var all = (await owner.GetFromJsonAsync<BusinessReport>("/api/v1/reports/summary", JsonOptions))!;
        Assert.Contains(all.Branches, b => b.BranchId == other && b.NetSales == 0);
        using var tooLong = await owner.GetAsync("/api/v1/reports/summary?from=2024-01-01&to=2026-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }
}
