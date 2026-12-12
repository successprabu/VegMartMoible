using System.Net;
using System.Net.Http.Json;
using VegMarket.Application;
using VegMarket.Domain;
using Xunit;

namespace VegMarket.IntegrationTests;

public sealed partial class TradeWorkflowTests
{
    [Fact]
    public async Task CollectionsClearTheOldestBillsFirstAndShowInTheStatement()
    {
        var branch = await NewBranch();
        var tomato = await NewProduct();
        var customer = await Post<PartyInfo>(owner, "/parties", new CreateParty(PartyKind.Customer, "Lotus Mess", null, null));
        await Purchase(branch, [new(tomato, 50m, 20m)], [new(PaymentMode.Cash, 1000m)]);
        // ₹400 with ₹100 paid leaves ₹300; ₹200 all on credit.
        var first = await Sale(branch, [new(tomato, 10m, 40m)], [new(PaymentMode.Cash, 100m)], customer.Id);
        var second = await Sale(branch, [new(tomato, 5m, 40m)], [], customer.Id);

        var request = new PostSettlement(Guid.NewGuid(), customer.Id, [new(PaymentMode.Cash, 300m), new(PaymentMode.Upi, 100m)]);
        var collected = await Post<SettlementDocument>(owner, $"/branches/{branch}/settlements", request);
        Assert.Equal("RC-00001", collected.Number);
        Assert.Equal(400m, collected.Amount);
        Assert.Equal(100m, collected.BalanceAfter);
        Assert.Equal([(first.Number, 300m), (second.Number, 100m)], collected.Allocations.Select(a => (a.BillNumber, a.Amount)));
        using (var retried = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/settlements", request, JsonOptions))
        {
            Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
            Assert.Equal(collected.Id, (await retried.Content.ReadFromJsonAsync<SettlementDocument>(JsonOptions))!.Id);
        }

        var bill = (await owner.GetFromJsonAsync<TradeDocument>($"/api/v1/branches/{branch}/sales/{first.Id}", JsonOptions))!;
        Assert.Equal(0m, bill.Outstanding);
        Assert.Equal(300m, bill.SettledLater);

        // Only ₹100 is left, so collecting ₹150 is refused.
        using (var tooMuch = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/settlements",
            new PostSettlement(Guid.NewGuid(), customer.Id, [new(PaymentMode.Cash, 150m)]), JsonOptions))
            Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
        // A settled bill cannot be named for a collection.
        using (var settledBill = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/settlements",
            new PostSettlement(Guid.NewGuid(), customer.Id, [new(PaymentMode.Cash, 10m)], first.Id), JsonOptions))
            Assert.Equal(HttpStatusCode.BadRequest, settledBill.StatusCode);

        // A fully settled bill owes nothing, so a return on it is paid back in full.
        using (var creditReturn = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales/{first.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 1m)], []), JsonOptions))
            Assert.Equal(HttpStatusCode.BadRequest, creditReturn.StatusCode);
        await Post<ReturnDocument>(owner, $"/branches/{branch}/sales/{first.Id}/returns",
            new PostReturn(Guid.NewGuid(), [new(1, 1m)], [new(PaymentMode.Cash, 40m)]));

        var last = await Post<SettlementDocument>(owner, $"/branches/{branch}/settlements",
            new PostSettlement(Guid.NewGuid(), customer.Id, [new(PaymentMode.Cash, 100m)], second.Id, "Paid in full"));
        Assert.Equal("RC-00002", last.Number);
        Assert.Equal(0m, last.BalanceAfter);

        var customers = (await owner.GetFromJsonAsync<PartyInfo[]>("/api/v1/parties?kind=Customer&search=lotus%20mess", JsonOptions))!;
        Assert.Equal(0m, Assert.Single(customers).Balance);

        var statement = (await owner.GetFromJsonAsync<PartyStatement>($"/api/v1/parties/{customer.Id}/statement", JsonOptions))!;
        Assert.Equal(0m, statement.Party.Balance);
        Assert.Equal(0m, statement.OpeningBalance);
        Assert.Equal([DocumentKind.Collection, DocumentKind.SaleReturn, DocumentKind.Collection, DocumentKind.Sale, DocumentKind.Sale],
            statement.Entries.Select(e => e.Kind));
        Assert.Equal([-100m, 0m, -400m, 200m, 300m], statement.Entries.Select(e => e.Change));
        Assert.Equal([0m, 100m, 100m, 500m, 300m], statement.Entries.Select(e => e.BalanceAfter));

        var today = (await owner.GetFromJsonAsync<DaySummary>($"/api/v1/branches/{branch}/today", JsonOptions))!;
        Assert.Equal(500m, today.Collections);
        var page = (await owner.GetFromJsonAsync<SettlementPage>($"/api/v1/branches/{branch}/settlements?kind=Customer", JsonOptions))!;
        Assert.Equal(["RC-00002", "RC-00001"], page.Items.Select(s => s.Number));
    }

    [Fact]
    public async Task SupplierPaymentsReduceWhatIsOwedAndNeverPayTwice()
    {
        var branch = await NewBranch();
        var onion = await NewProduct();
        var supplier = await Post<PartyInfo>(owner, "/parties", new CreateParty(PartyKind.Supplier, "Erode Growers", null, null));
        await Purchase(branch, [new(onion, 20m, 25m)], [new(PaymentMode.Cash, 100m)], supplier.Id);

        // Eight devices try to pay the same ₹400 at once: only one can.
        var attempts = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            using var response = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/settlements",
                new PostSettlement(Guid.NewGuid(), supplier.Id, [new(PaymentMode.Bank, 400m)]), JsonOptions);
            return response.StatusCode;
        }));
        Assert.Equal(1, attempts.Count(s => s == HttpStatusCode.Created));
        Assert.Equal(7, attempts.Count(s => s == HttpStatusCode.BadRequest));

        var suppliers = (await owner.GetFromJsonAsync<PartyInfo[]>("/api/v1/parties?kind=Supplier&search=erode", JsonOptions))!;
        Assert.Equal(0m, Assert.Single(suppliers).Balance);
        var page = (await owner.GetFromJsonAsync<SettlementPage>($"/api/v1/branches/{branch}/settlements?kind=Supplier", JsonOptions))!;
        var payment = Assert.Single(page.Items);
        Assert.Equal("PY-00001", payment.Number);
        var today = (await owner.GetFromJsonAsync<DaySummary>($"/api/v1/branches/{branch}/today", JsonOptions))!;
        Assert.Equal(400m, today.SupplierPayments);

        // Someone in another business cannot see the statement.
        using var other = factory.Client();
        await Login(other, "south", "owner");
        using var hidden = await other.GetAsync($"/api/v1/parties/{supplier.Id}/statement");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }
}
