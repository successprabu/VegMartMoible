using System.Text.Json.Serialization;
using FluentValidation;
using VegMarket.Domain;

namespace VegMarket.Application;

public sealed record SaveParty(string Name, string? Phone, string? Address, [property: JsonRequired] bool Active);
public sealed record CreateParty([property: JsonRequired] PartyKind Kind, string Name, string? Phone, string? Address);
/// <summary>Balance is what a customer owes the business, or what the business owes a supplier.</summary>
public sealed record PartyInfo(Guid Id, PartyKind Kind, string Name, string? Phone, string? Address, bool Active,
    decimal Balance);

public sealed record TradeLineInput(Guid ProductId, [property: JsonRequired] decimal Quantity,
    [property: JsonRequired] decimal Rate, decimal Discount = 0);
public sealed record PaymentInput([property: JsonRequired] PaymentMode Mode, [property: JsonRequired] decimal Amount);

/// <summary>
/// ClientRequestId is generated once per bill on the device and reused on every retry, so a retried
/// request returns the bill that was already posted instead of posting it twice.
/// </summary>
/// BilledAt is set only by bills made offline: the time on the device when the bill was made, so a bill that syncs
/// later still lands on the business day it was made.
public sealed record PostPurchase(Guid ClientRequestId, Guid? SupplierId, TradeLineInput[] Lines,
    PaymentInput[] Payments, decimal TransportCharges = 0, string? Note = null, DateTimeOffset? BilledAt = null);
public sealed record PostSale(Guid ClientRequestId, Guid? CustomerId, TradeLineInput[] Lines,
    PaymentInput[] Payments, string? Note = null, DateTimeOffset? BilledAt = null);

/// <summary>Returned and ReturnedAmount are the quantity and amount of this line already taken back by returns.</summary>
public sealed record TradeLineInfo(Guid ProductId, string ProductCode, string ProductName, SellingUnit Unit,
    decimal Quantity, decimal Rate, decimal Discount, decimal Amount, decimal? Cost, int LineNumber = 0,
    decimal Returned = 0, decimal ReturnedAmount = 0);
public sealed record PaymentInfo(PaymentMode Mode, decimal Amount);
public sealed record TradeDocument(Guid Id, string Number, Guid BranchId, Guid? PartyId, string? PartyName,
    DateOnly BusinessDate, decimal Total, decimal Paid, decimal Balance, decimal? TransportCharges,
    decimal? CostOfGoods, string? Note, string CreatedBy, DateTimeOffset CreatedAt,
    IReadOnlyList<TradeLineInfo> Lines, IReadOnlyList<PaymentInfo> Payments)
{
    /// <summary>The unpaid balance less what returns and later payments have already taken off it.</summary>
    public decimal Outstanding { get; init; } = Balance;
    /// <summary>What was paid on this bill after it was posted, through collections or supplier payments.</summary>
    public decimal SettledLater { get; init; }
    public IReadOnlyList<ReturnSummary> Returns { get; init; } = [];
}
public sealed record TradeSummary(Guid Id, string Number, string? PartyName, decimal Total, decimal Balance,
    int Items, DateTimeOffset CreatedAt);
public sealed record TradePage(IReadOnlyList<TradeSummary> Items, int? NextBefore);

/// <summary>Cost figures (value, cost of goods, gross profit) are null for staff accounts.</summary>
/// <summary>
/// RetailPrice and WholesalePrice are the prices this branch bills at: the branch's own price when it has one,
/// otherwise the catalog price. BranchRetailPrice and BranchWholesalePrice are the branch's own prices only.
/// Low is true when a minimum stock is set and the quantity on hand is at or below it.
/// </summary>
public sealed record StockItem(Guid ProductId, string Code, string Name, SellingUnit Unit, decimal Quantity,
    decimal? Value, decimal? RetailPrice, decimal? WholesalePrice, decimal? BranchRetailPrice = null,
    decimal? BranchWholesalePrice = null, decimal? MinimumStock = null, bool Low = false);
public sealed record StockPage(IReadOnlyList<StockItem> Items, string? NextAfter);
public sealed record MovementInfo(long Id, MovementKind Kind, string DocumentNumber, decimal Quantity, decimal? Value,
    decimal QuantityAfter, DateOnly BusinessDate, DateTimeOffset CreatedAt);
public sealed record MovementPage(IReadOnlyList<MovementInfo> Items, long? NextBefore);

/// <summary>Today's totals for a branch in the organization's time zone.</summary>
/// <summary>Sales and Purchases are billed totals; returns are listed separately. Cost of goods and gross profit
/// are net of sale returns.</summary>
public sealed record DaySummary(DateOnly BusinessDate, int SalesCount, decimal Sales, decimal? CostOfGoods,
    decimal? GrossProfit, decimal CreditSales, int PurchaseCount, decimal Purchases, decimal TransportCharges,
    decimal CreditPurchases, decimal? StockValue, decimal SalesReturns = 0, decimal PurchaseReturns = 0,
    int LowStock = 0, decimal Collections = 0, decimal SupplierPayments = 0, decimal Expenses = 0,
    decimal? Wastage = null, decimal? NetProfit = null, bool Closed = false);

public static class TradeLimits
{
    public const int MaxLines = 100;
    public const decimal MaxQuantity = 999_999_999.999m;
    public const decimal MaxRate = 9_999_999_999.99m;
    public const decimal MaxAmount = 999_999_999_999.99m;

    public static bool HasScale(decimal value, int scale) => decimal.Round(value, scale) == value;
}

public sealed class SavePartyValidator : AbstractValidator<SaveParty>
{
    public const string PhonePattern = @"\A\+?[0-9 ]{6,20}\z";

    public SavePartyValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Phone).Matches(PhonePattern).When(x => !string.IsNullOrWhiteSpace(x.Phone));
        RuleFor(x => x.Address).MaximumLength(300);
    }
}

public sealed class CreatePartyValidator : AbstractValidator<CreateParty>
{
    public CreatePartyValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Phone).Matches(SavePartyValidator.PhonePattern).When(x => !string.IsNullOrWhiteSpace(x.Phone));
        RuleFor(x => x.Address).MaximumLength(300);
    }
}

public sealed class TradeLineValidator : AbstractValidator<TradeLineInput>
{
    public TradeLineValidator()
    {
        RuleFor(x => x.ProductId).NotEmpty();
        RuleFor(x => x.Quantity).GreaterThan(0).LessThanOrEqualTo(TradeLimits.MaxQuantity)
            .Must(q => TradeLimits.HasScale(q, 3)).WithMessage("Use at most three decimal places.");
        RuleFor(x => x.Rate).GreaterThanOrEqualTo(0).LessThanOrEqualTo(TradeLimits.MaxRate)
            .Must(r => TradeLimits.HasScale(r, 2)).WithMessage("Use at most two decimal places.");
        RuleFor(x => x.Discount).GreaterThanOrEqualTo(0).Must(d => TradeLimits.HasScale(d, 2))
            .WithMessage("Use at most two decimal places.");
        RuleFor(x => x.Discount).LessThanOrEqualTo(x => Money.Round(x.Quantity * x.Rate))
            .WithMessage("The discount cannot exceed the line amount.")
            .When(x => x.Quantity <= TradeLimits.MaxQuantity && x.Rate <= TradeLimits.MaxRate);
    }
}

public sealed class PaymentValidator : AbstractValidator<PaymentInput>
{
    public PaymentValidator()
    {
        RuleFor(x => x.Mode).IsInEnum();
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(TradeLimits.MaxAmount)
            .Must(a => TradeLimits.HasScale(a, 2)).WithMessage("Use at most two decimal places.");
    }
}

internal static class TradeRules
{
    private static readonly TradeLineValidator LineValidator = new();

    public static decimal Total(TradeLineInput[] lines) =>
        lines.Sum(l => Money.Line(l.Quantity, l.Rate, l.Discount));

    public static void Common<T>(AbstractValidator<T> v, Func<T, Guid> requestId, Func<T, TradeLineInput[]> lines,
        Func<T, PaymentInput[]> payments, Func<T, string?> note, Func<T, Guid?> party)
    {
        v.RuleFor(x => requestId(x)).NotEmpty().OverridePropertyName("clientRequestId");
        v.RuleFor(x => lines(x)).NotNull().NotEmpty().Must(l => l.Length <= TradeLimits.MaxLines)
            .WithMessage($"A bill can have at most {TradeLimits.MaxLines} lines.").OverridePropertyName("lines");
        v.RuleForEach(x => lines(x)).SetValidator(new TradeLineValidator()).OverridePropertyName("lines");
        v.RuleFor(x => payments(x)).NotNull().Must(p => p.Select(x => x.Mode).Distinct().Count() == p.Length)
            .WithMessage("Enter each payment mode once.").OverridePropertyName("payments");
        v.RuleForEach(x => payments(x)).SetValidator(new PaymentValidator()).OverridePropertyName("payments");
        v.RuleFor(x => note(x)).MaximumLength(300).OverridePropertyName("note");
        v.When(x => lines(x) is { Length: > 0 } l && l.Length <= TradeLimits.MaxLines && payments(x) is not null
            && l.All(i => i is not null && LineValidator.Validate(i).IsValid), () =>
        {
            v.RuleFor(x => Total(lines(x))).LessThanOrEqualTo(TradeLimits.MaxAmount).OverridePropertyName("lines");
            v.RuleFor(x => payments(x).Sum(p => p.Amount)).LessThanOrEqualTo(x => Total(lines(x)))
                .WithMessage("Payments cannot exceed the bill total.").OverridePropertyName("payments");
            v.RuleFor(x => party(x)).NotNull().When(x => payments(x).Sum(p => p.Amount) < Total(lines(x)))
                .WithMessage("Choose who owes the unpaid balance.").OverridePropertyName("partyId");
        });
    }
}

public sealed class PostPurchaseValidator : AbstractValidator<PostPurchase>
{
    public PostPurchaseValidator()
    {
        TradeRules.Common(this, x => x.ClientRequestId, x => x.Lines, x => x.Payments, x => x.Note, x => x.SupplierId);
        RuleFor(x => x.TransportCharges).GreaterThanOrEqualTo(0).LessThanOrEqualTo(TradeLimits.MaxRate)
            .Must(a => TradeLimits.HasScale(a, 2)).WithMessage("Use at most two decimal places.");
    }
}

public sealed class PostSaleValidator : AbstractValidator<PostSale>
{
    public PostSaleValidator() =>
        TradeRules.Common(this, x => x.ClientRequestId, x => x.Lines, x => x.Payments, x => x.Note, x => x.CustomerId);
}
