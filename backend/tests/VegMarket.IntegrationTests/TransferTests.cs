using System.Net;
using System.Net.Http.Json;
using VegMarket.Application;
using VegMarket.Domain;
using Xunit;

namespace VegMarket.IntegrationTests;

public sealed partial class TradeWorkflowTests
{
    [Fact]
    public async Task TransfersMoveStockAtCostAndWriteOffTransitShortages()
    {
        var main = await NewBranch();
        var shop = await NewBranch();
        var beans = await NewProduct();
        await Purchase(main, [new(beans, 10m, 40m)], [new(PaymentMode.Cash, 400m)]);
        await Purchase(main, [new(beans, 10m, 50m)], [new(PaymentMode.Cash, 500m)]);

        // The shop asks for 15 kg; the main market sends 12 kg.
        var request = new PostTransfer(Guid.NewGuid(), main, shop, [new(beans, 15m)], "For the weekend");
        var asked = await Post<TransferDocument>(owner, "/transfers", request);
        Assert.Equal(TransferStatus.Requested, asked.Status);
        Assert.Equal("T-00001", asked.Number);
        using (var retried = await owner.PostAsJsonAsync("/api/v1/transfers", request, JsonOptions))
            Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
        using (var receiveEarly = await owner.PostAsJsonAsync($"/api/v1/transfers/{asked.Id}/receive",
            new TransferStep([new(1, 1m)]), JsonOptions))
            Assert.Equal(HttpStatusCode.Conflict, receiveEarly.StatusCode);
        using (var tooMuch = await owner.PostAsJsonAsync($"/api/v1/transfers/{asked.Id}/dispatch",
            new TransferStep([new(1, 21m)]), JsonOptions))
            Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);

        var sent = await Post<TransferDocument>(owner, $"/transfers/{asked.Id}/dispatch", new TransferStep([new(1, 12m)]));
        Assert.Equal(TransferStatus.Dispatched, sent.Status);
        // FIFO: 10 kg at ₹40 and 2 kg at ₹50.
        Assert.Equal(500m, sent.Value);
        // Dispatching again changes nothing.
        Assert.Equal(500m, (await Post<TransferDocument>(owner, $"/transfers/{asked.Id}/dispatch", new TransferStep([new(1, 12m)]))).Value);
        var source = await Stock(main, beans);
        Assert.Equal(8m, source.Quantity);
        Assert.Equal(400m, source.Value);
        var open = (await owner.GetFromJsonAsync<TransferPage>($"/api/v1/branches/{shop}/transfers?open=true", JsonOptions))!;
        Assert.Equal(TransferStatus.Dispatched, Assert.Single(open.Items).Status);

        using (var overReceive = await owner.PostAsJsonAsync($"/api/v1/transfers/{asked.Id}/receive",
            new TransferStep([new(1, 12.5m)]), JsonOptions))
            Assert.Equal(HttpStatusCode.BadRequest, overReceive.StatusCode);
        var got = await Post<TransferDocument>(owner, $"/transfers/{asked.Id}/receive", new TransferStep([new(1, 11.5m)], "Half kg crushed"));
        Assert.Equal(TransferStatus.Received, got.Status);
        Assert.Equal(0.5m, Assert.Single(got.Lines).Shortage);
        // 500 × 11.5 ÷ 12 = 479.17 arrives; 20.83 is lost in transit.
        Assert.Equal(20.83m, got.ShortageValue);
        var destination = await Stock(shop, beans);
        Assert.Equal(11.5m, destination.Quantity);
        Assert.Equal(479.17m, destination.Value);
        var today = (await owner.GetFromJsonAsync<DaySummary>($"/api/v1/branches/{shop}/today", JsonOptions))!;
        Assert.Equal(20.83m, today.Wastage);
        var movements = (await owner.GetFromJsonAsync<MovementPage>($"/api/v1/branches/{shop}/stock/{beans}/movements", JsonOptions))!;
        Assert.Equal(MovementKind.TransferIn, Assert.Single(movements.Items).Kind);
        using (var cancelLate = await owner.PostAsJsonAsync($"/api/v1/transfers/{asked.Id}/cancel", new { }, JsonOptions))
            Assert.Equal(HttpStatusCode.Conflict, cancelLate.StatusCode);
    }

    [Fact]
    public async Task ConcurrentReceiptsAddTheStockOnce()
    {
        var main = await NewBranch();
        var shop = await NewBranch();
        var okra = await NewProduct();
        await Purchase(main, [new(okra, 10m, 30m)], [new(PaymentMode.Cash, 300m)]);
        var sent = await Post<TransferDocument>(owner, "/transfers",
            new PostTransfer(Guid.NewGuid(), main, shop, [new(okra, 10m)], null, true));
        Assert.Equal(TransferStatus.Dispatched, sent.Status);
        var attempts = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            using var response = await owner.PostAsJsonAsync($"/api/v1/transfers/{sent.Id}/receive",
                new TransferStep([new(1, 10m)]), JsonOptions);
            return response.StatusCode;
        }));
        Assert.All(attempts, status => Assert.Equal(HttpStatusCode.OK, status));
        Assert.Equal(10m, (await Stock(shop, okra)).Quantity);

        var asked = await Post<TransferDocument>(owner, "/transfers", new PostTransfer(Guid.NewGuid(), shop, main, [new(okra, 1m)]));
        Assert.Equal(TransferStatus.Cancelled, (await Post<TransferDocument>(owner, $"/transfers/{asked.Id}/cancel", new { })).Status);
    }
}
