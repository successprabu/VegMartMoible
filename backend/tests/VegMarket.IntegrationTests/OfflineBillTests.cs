using System.Net;
using System.Net.Http.Json;
using VegMarket.Application;
using VegMarket.Domain;
using Xunit;

namespace VegMarket.IntegrationTests;

public sealed partial class TradeWorkflowTests
{
    [Fact]
    public async Task BillsMadeOfflineKeepTheirDayAndSyncOnlyOnce()
    {
        var branch = await NewBranch();
        var okra = await NewProduct();
        var today = (await Purchase(branch, [new(okra, 30m, 20m)], [new(PaymentMode.Cash, 600m)])).BusinessDate;

        var offline = new PostSale(Guid.NewGuid(), null, [new(okra, 5m, 40m)], [new(PaymentMode.Cash, 200m)],
            BilledAt: DateTimeOffset.UtcNow.AddDays(-2));
        var first = await Post<TradeDocument>(owner, $"/branches/{branch}/sales", offline);
        Assert.Equal(today.AddDays(-2), first.BusinessDate);
        // The phone retries after a dropped reply: the same bill comes back and stock moves once.
        var again = await Post<TradeDocument>(owner, $"/branches/{branch}/sales", offline);
        Assert.Equal(first.Id, again.Id);
        Assert.Equal(25m, (await Stock(branch, okra)).Quantity);

        var stale = offline with { ClientRequestId = Guid.NewGuid(), BilledAt = DateTimeOffset.UtcNow.AddDays(-8) };
        using var tooOld = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales", stale, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, tooOld.StatusCode);
        var ahead = offline with { ClientRequestId = Guid.NewGuid(), BilledAt = DateTimeOffset.UtcNow.AddHours(2) };
        using var future = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales", ahead, JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);
    }
}
