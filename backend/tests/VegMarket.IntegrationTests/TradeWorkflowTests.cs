using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using VegMarket.Application;
using VegMarket.Domain;
using Xunit;

// Each test class gets its own schema through process-wide environment variables, so classes run one at a time.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace VegMarket.IntegrationTests;

public sealed partial class TradeWorkflowTests : IClassFixture<MarketFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters =
        {
            new JsonStringEnumConverter<AccountRole>(), new JsonStringEnumConverter<SellingUnit>(),
            new JsonStringEnumConverter<PartyKind>(), new JsonStringEnumConverter<PaymentMode>(),
            new JsonStringEnumConverter<MovementKind>(), new JsonStringEnumConverter<DocumentKind>(),
            new JsonStringEnumConverter<AdjustmentReason>(), new JsonStringEnumConverter<TransferStatus>()
        }
    };
    private readonly MarketFactory factory;
    private HttpClient owner = null!;
    private Guid categoryId;

    public TradeWorkflowTests(MarketFactory factory) => this.factory = factory;

    public async Task InitializeAsync()
    {
        owner = factory.Client();
        if (factory.OwnerToken is null)
        {
            await Login(owner, "north", "owner");
            factory.OwnerToken = owner.DefaultRequestHeaders.Authorization!.Parameter;
        }
        else
            owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.OwnerToken);
        categoryId = (await Post<CategoryInfo>(owner, "/categories", new SaveCategory($"Veg {Guid.NewGuid():N}"))).Id;
    }

    public Task DisposeAsync()
    {
        owner.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task SalesTakeFifoCostAndKeepStockAndProfitExact()
    {
        var branch = await NewBranch();
        var tomato = await NewProduct(retail: 40m);
        var supplier = await Post<PartyInfo>(owner, "/parties", new CreateParty(PartyKind.Supplier, "Murugan Farms", "98400 12345", null));

        var first = await Purchase(branch, [new(tomato, 10m, 20m)], [new(PaymentMode.Cash, 200m)], supplier.Id);
        Assert.Equal("P-00001", first.Number);
        // 10 kg at ₹30 less ₹15 discount = ₹285, ₹85 left on credit; transport is an expense, not stock cost.
        var second = await Purchase(branch, [new(tomato, 10m, 30m, 15m)], [new(PaymentMode.Upi, 200m)], supplier.Id, 50m);
        Assert.Equal(285m, second.Total);
        Assert.Equal(85m, second.Balance);

        var sale = await Sale(branch, [new(tomato, 15m, 40m)], [new(PaymentMode.Cash, 400m), new(PaymentMode.Upi, 200m)]);
        Assert.Equal("S-00001", sale.Number);
        Assert.Equal(600m, sale.Total);
        Assert.Equal(0m, sale.Balance);
        // FIFO: 10 kg at ₹20 (₹200) then 5 of the second layer's 10 kg worth ₹285 (₹142.50).
        Assert.Equal(342.50m, sale.CostOfGoods);
        Assert.Equal(342.50m, Assert.Single(sale.Lines).Cost);

        var stock = await Stock(branch, tomato);
        Assert.Equal(5m, stock.Quantity);
        Assert.Equal(142.50m, stock.Value);

        var movements = (await owner.GetFromJsonAsync<MovementPage>(
            $"/api/v1/branches/{branch}/stock/{tomato}/movements", JsonOptions))!;
        Assert.Equal([-15m, 10m, 10m], movements.Items.Select(m => m.Quantity));
        Assert.Equal([5m, 20m, 10m], movements.Items.Select(m => m.QuantityAfter));
        Assert.Equal("S-00001", movements.Items[0].DocumentNumber);

        var today = (await owner.GetFromJsonAsync<DaySummary>($"/api/v1/branches/{branch}/today", JsonOptions))!;
        Assert.Equal(600m, today.Sales);
        Assert.Equal(257.50m, today.GrossProfit);
        Assert.Equal(485m, today.Purchases);
        Assert.Equal(50m, today.TransportCharges);
        Assert.Equal(85m, today.CreditPurchases);
        Assert.Equal(142.50m, today.StockValue);

        var suppliers = (await owner.GetFromJsonAsync<PartyInfo[]>("/api/v1/parties?kind=Supplier&search=murugan", JsonOptions))!;
        Assert.Equal(85m, Assert.Single(suppliers).Balance);
    }

    [Fact]
    public async Task ProportionalCostReleasesEveryPaiseOfALayer()
    {
        var branch = await NewBranch();
        var beans = await NewProduct();
        await Purchase(branch, [new(beans, 3m, 3.33m, 0m)], [new(PaymentMode.Cash, 9.99m)]);
        var costs = new List<decimal>();
        foreach (var quantity in new[] { 1m, 1m, 1m })
            costs.Add((await Sale(branch, [new(beans, quantity, 5m)], [new(PaymentMode.Cash, 5m)])).CostOfGoods!.Value);
        Assert.Equal(9.99m, costs.Sum());
        var stock = await Stock(branch, beans);
        Assert.Equal(0m, stock.Quantity);
        Assert.Equal(0m, stock.Value);
    }

    [Fact]
    public async Task RetriedSaleIsPostedOnceAndShortSaleIsRejected()
    {
        var branch = await NewBranch();
        var onion = await NewProduct();
        await Purchase(branch, [new(onion, 5m, 25m)], [new(PaymentMode.Cash, 125m)]);
        var request = new PostSale(Guid.NewGuid(), null, [new(onion, 1.250m, 40m)], [new(PaymentMode.Cash, 50m)]);

        using var created = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales", request, JsonOptions);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var retried = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales", request, JsonOptions);
        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
        var a = (await created.Content.ReadFromJsonAsync<TradeDocument>(JsonOptions))!;
        var b = (await retried.Content.ReadFromJsonAsync<TradeDocument>(JsonOptions))!;
        Assert.Equal(a.Id, b.Id);
        Assert.Equal(3.750m, (await Stock(branch, onion)).Quantity);

        var otherBranch = await NewBranch();
        using var reused = await owner.PostAsJsonAsync($"/api/v1/branches/{otherBranch}/sales", request, JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);

        using var tooMuch = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales",
            new PostSale(Guid.NewGuid(), null, [new(onion, 3m, 40m), new(onion, 1m, 40m)], [new(PaymentMode.Cash, 160m)]), JsonOptions);
        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);
        Assert.Contains("shortages", await tooMuch.Content.ReadAsStringAsync());
        Assert.Equal(3.750m, (await Stock(branch, onion)).Quantity);

        var next = await Sale(branch, [new(onion, 0.250m, 40m)], [new(PaymentMode.Card, 10m)]);
        Assert.Equal("S-00002", next.Number);
    }

    [Fact]
    public async Task CreditNeedsACustomerAndBuildsTheirBalance()
    {
        var branch = await NewBranch();
        var carrot = await NewProduct();
        await Purchase(branch, [new(carrot, 10m, 30m)], [new(PaymentMode.Cash, 300m)]);

        using var noCustomer = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales",
            new PostSale(Guid.NewGuid(), null, [new(carrot, 2m, 50m)], [new(PaymentMode.Cash, 40m)]), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, noCustomer.StatusCode);
        using var overpaid = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales",
            new PostSale(Guid.NewGuid(), null, [new(carrot, 2m, 50m)], [new(PaymentMode.Cash, 101m)]), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, overpaid.StatusCode);
        using var tooPrecise = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales",
            new PostSale(Guid.NewGuid(), null, [new(carrot, 0.0001m, 50m)], []), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, tooPrecise.StatusCode);

        var supplier = await Post<PartyInfo>(owner, "/parties", new CreateParty(PartyKind.Supplier, "Not a customer", null, null));
        using var wrongKind = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales",
            new PostSale(Guid.NewGuid(), supplier.Id, [new(carrot, 2m, 50m)], []), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, wrongKind.StatusCode);

        var customer = await Post<PartyInfo>(owner, "/parties", new CreateParty(PartyKind.Customer, "Hotel Saravana", null, null));
        var sale = await Sale(branch, [new(carrot, 2m, 50m, 5m)], [new(PaymentMode.Cash, 40m)], customer.Id);
        Assert.Equal(95m, sale.Total);
        Assert.Equal(55m, sale.Balance);
        Assert.Equal("Hotel Saravana", sale.PartyName);
        var customers = (await owner.GetFromJsonAsync<PartyInfo[]>("/api/v1/parties?kind=Customer&search=saravana", JsonOptions))!;
        Assert.Equal(55m, Assert.Single(customers).Balance);
    }

    [Fact]
    public async Task ConcurrentSalesNeverOversellStock()
    {
        var branch = await NewBranch();
        var potato = await NewProduct();
        await Purchase(branch, [new(potato, 10m, 18m)], [new(PaymentMode.Cash, 180m)]);
        var attempts = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            using var response = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/sales",
                new PostSale(Guid.NewGuid(), null, [new(potato, 2m, 30m)], [new(PaymentMode.Cash, 60m)]), JsonOptions);
            return response.StatusCode;
        }));
        Assert.Equal(5, attempts.Count(s => s == HttpStatusCode.Created));
        Assert.Equal(3, attempts.Count(s => s == HttpStatusCode.Conflict));
        var stock = await Stock(branch, potato);
        Assert.Equal(0m, stock.Quantity);
        Assert.Equal(0m, stock.Value);
        var page = (await owner.GetFromJsonAsync<TradePage>($"/api/v1/branches/{branch}/sales", JsonOptions))!;
        Assert.Equal(["S-00005", "S-00004", "S-00003", "S-00002", "S-00001"], page.Items.Select(s => s.Number));
    }

    [Fact]
    public async Task TradeIsScopedToGrantedBranchesAndTheTenantCatalog()
    {
        var branch = await NewBranch();
        var granted = await NewBranch();
        var cabbage = await NewProduct();
        using var south = factory.Client();
        await Login(south, "south", "owner");
        var southCategory = await Post<CategoryInfo>(south, "/categories", new SaveCategory("Greens"));
        var foreign = await Post<ProductInfo>(south, "/products", new CreateProduct(southCategory.Id, $"F{Random.Shared.Next(100000)}",
            "Foreign", SellingUnit.Kilogram));

        using var foreignProduct = await owner.PostAsJsonAsync($"/api/v1/branches/{branch}/purchases",
            new PostPurchase(Guid.NewGuid(), null, [new(foreign.Id, 1m, 1m)], [new(PaymentMode.Cash, 1m)]), JsonOptions);
        Assert.Equal(HttpStatusCode.BadRequest, foreignProduct.StatusCode);
        using var foreignBranch = await south.GetAsync($"/api/v1/branches/{branch}/stock");
        Assert.Equal(HttpStatusCode.NotFound, foreignBranch.StatusCode);

        var login = $"cashier{Random.Shared.Next(100000)}";
        await Post<UserInfo>(owner, "/users", new CreateUser(login, "Cashier", "test-only-passphrase", AccountRole.Staff,
            [new(granted, false)]));
        using var staff = factory.Client();
        await Login(staff, "north", login);
        using var denied = await staff.PostAsJsonAsync($"/api/v1/branches/{branch}/purchases",
            new PostPurchase(Guid.NewGuid(), null, [new(cabbage, 1m, 1m)], [new(PaymentMode.Cash, 1m)]), JsonOptions);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        using var allowed = await staff.PostAsJsonAsync($"/api/v1/branches/{granted}/purchases",
            new PostPurchase(Guid.NewGuid(), null, [new(cabbage, 1m, 1m)], [new(PaymentMode.Cash, 1m)]), JsonOptions);
        Assert.Equal(HttpStatusCode.Created, allowed.StatusCode);
        var staffStock = (await staff.GetFromJsonAsync<StockPage>($"/api/v1/branches/{granted}/stock?inStock=true", JsonOptions))!;
        Assert.Null(Assert.Single(staffStock.Items).Value);
        var staffToday = (await staff.GetFromJsonAsync<DaySummary>($"/api/v1/branches/{granted}/today", JsonOptions))!;
        Assert.Equal(1m, staffToday.Purchases);
        Assert.Null(staffToday.GrossProfit);

        var customer = await Post<PartyInfo>(staff, "/parties", new CreateParty(PartyKind.Customer, "Walk-in regular", null, null));
        using var staffEdit = await staff.PutAsJsonAsync($"/api/v1/parties/{customer.Id}",
            new SaveParty("Renamed", null, null, true), JsonOptions);
        Assert.Equal(HttpStatusCode.Forbidden, staffEdit.StatusCode);
        var southCustomers = (await south.GetFromJsonAsync<PartyInfo[]>("/api/v1/parties?kind=Customer", JsonOptions))!;
        Assert.DoesNotContain(southCustomers, c => c.Id == customer.Id);
    }

    private async Task<Guid> NewBranch()
    {
        var code = $"B{Guid.NewGuid():N}"[..12];
        return (await Post<BranchInfo>(owner, "/branches", new CreateBranch(code, code, null))).Id;
    }

    private async Task<Guid> NewProduct(decimal? retail = null) => (await Post<ProductInfo>(owner, "/products",
        new CreateProduct(categoryId, $"P{Guid.NewGuid():N}"[..12], "Item", SellingUnit.Kilogram, retail))).Id;

    private Task<TradeDocument> Purchase(Guid branch, TradeLineInput[] lines, PaymentInput[] payments,
        Guid? supplier = null, decimal transport = 0) =>
        Post<TradeDocument>(owner, $"/branches/{branch}/purchases",
            new PostPurchase(Guid.NewGuid(), supplier, lines, payments, transport));

    private Task<TradeDocument> Sale(Guid branch, TradeLineInput[] lines, PaymentInput[] payments, Guid? customer = null) =>
        Post<TradeDocument>(owner, $"/branches/{branch}/sales", new PostSale(Guid.NewGuid(), customer, lines, payments));

    private async Task<StockItem> Stock(Guid branch, Guid product)
    {
        var page = (await owner.GetFromJsonAsync<StockPage>($"/api/v1/branches/{branch}/stock", JsonOptions))!;
        return page.Items.Single(i => i.ProductId == product);
    }

    private static async Task Login(HttpClient client, string organization, string login)
    {
        var tokens = await Post<TokenPair>(client, "/auth/login", new LoginRequest(organization, login, "test-only-passphrase"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
    }

    private static async Task<T> Post<T>(HttpClient client, string path, object body)
    {
        using var response = await client.PostAsJsonAsync("/api/v1" + path, body, JsonOptions);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions))!;
    }
}
