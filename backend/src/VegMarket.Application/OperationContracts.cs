using System.Text.Json.Serialization;
using FluentValidation;
using VegMarket.Domain;

namespace VegMarket.Application;

public sealed record PostExpense(Guid ClientRequestId, string Category, [property: JsonRequired] decimal Amount,
    [property: JsonRequired] PaymentMode Mode, string? Note = null);
public sealed record ExpenseInfo(Guid Id, string Number, Guid BranchId, DateOnly BusinessDate, string Category,
    decimal Amount, PaymentMode Mode, string? Note, string CreatedBy, DateTimeOffset CreatedAt, bool Voided);
public sealed record ExpensePage(IReadOnlyList<ExpenseInfo> Items, int? NextBefore);

/// <summary>Quantity is what was spoiled, damaged or lost; the API writes it off at FIFO cost.</summary>
public sealed record WastageLineInput(Guid ProductId, [property: JsonRequired] decimal Quantity);
public sealed record PostWastage(Guid ClientRequestId, [property: JsonRequired] AdjustmentReason Reason,
    WastageLineInput[] Lines, string? Note = null);

public sealed record AdjustmentItem(string ProductName, SellingUnit Unit, decimal Difference);
public sealed record AdjustmentSummary(Guid Id, string Number, AdjustmentReason Reason, decimal? Value, string? Note,
    DateTimeOffset CreatedAt, IReadOnlyList<AdjustmentItem> Items);
public sealed record AdjustmentPage(IReadOnlyList<AdjustmentSummary> Items, int? NextBefore);

/// <summary>
/// The day's cash figures for a branch. Closing is null until the day is closed; when it is, Changed says whether cash
/// moved after the count (so the expected figure no longer matches the closing).
/// </summary>
public sealed record ClosingInfo(DateOnly BusinessDate, decimal OpeningCash, decimal CashSales, decimal CashCollections,
    decimal CashPurchaseRefunds, decimal CashSaleRefunds, decimal CashPurchases, decimal CashSupplierPayments,
    decimal CashExpenses, decimal ExpectedCash, ClosedDay? Closing, bool Changed);
public sealed record ClosedDay(decimal ExpectedCash, decimal CountedCash, decimal Difference, decimal TakenOut,
    decimal NextOpening, string? Note, string ClosedBy, DateTimeOffset ClosedAt);
public sealed record PostClosing([property: JsonRequired] decimal CountedCash, decimal TakenOut = 0, string? Note = null);

public static class ExpenseCategories
{
    /// <summary>Offered by the app; a business can type its own as well.</summary>
    public static readonly string[] Common =
        ["Transport", "Loading", "Rent", "Electricity", "Maintenance", "Salary", "Tea and snacks", "Other"];
}

public sealed class PostExpenseValidator : AbstractValidator<PostExpense>
{
    public PostExpenseValidator()
    {
        RuleFor(x => x.ClientRequestId).NotEmpty();
        RuleFor(x => x.Category).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(TradeLimits.MaxRate)
            .Must(a => TradeLimits.HasScale(a, 2)).WithMessage("Use at most two decimal places.");
        RuleFor(x => x.Mode).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(300);
    }
}

public sealed class PostWastageValidator : AbstractValidator<PostWastage>
{
    public PostWastageValidator()
    {
        RuleFor(x => x.ClientRequestId).NotEmpty();
        RuleFor(x => x.Reason).Must(r => r is AdjustmentReason.Damaged or AdjustmentReason.Spoiled
            or AdjustmentReason.WeightLoss or AdjustmentReason.Other).WithMessage("Choose why the stock was lost.");
        RuleFor(x => x.Lines).NotNull().NotEmpty().Must(l => l.Length <= TradeLimits.MaxLines)
            .WithMessage($"Enter at most {TradeLimits.MaxLines} items.");
        RuleFor(x => x.Lines).Must(l => l.Select(i => i?.ProductId).Distinct().Count() == l.Length)
            .When(x => x.Lines is not null).WithMessage("Enter each product once.");
        RuleForEach(x => x.Lines).NotNull().ChildRules(line =>
        {
            line.RuleFor(x => x.ProductId).NotEmpty();
            line.RuleFor(x => x.Quantity).GreaterThan(0).LessThanOrEqualTo(TradeLimits.MaxQuantity)
                .Must(q => TradeLimits.HasScale(q, 3)).WithMessage("Use at most three decimal places.");
        });
        RuleFor(x => x.Note).MaximumLength(300);
        RuleFor(x => x.Note).NotEmpty().When(x => x.Reason == AdjustmentReason.Other)
            .WithMessage("Add a note to say why.");
    }
}

public sealed class PostClosingValidator : AbstractValidator<PostClosing>
{
    public PostClosingValidator()
    {
        RuleFor(x => x.CountedCash).GreaterThanOrEqualTo(0).LessThanOrEqualTo(TradeLimits.MaxAmount)
            .Must(a => TradeLimits.HasScale(a, 2)).WithMessage("Use at most two decimal places.");
        RuleFor(x => x.TakenOut).GreaterThanOrEqualTo(0).LessThanOrEqualTo(x => x.CountedCash)
            .WithMessage("Cash taken out cannot be more than the cash counted.")
            .Must(a => TradeLimits.HasScale(a, 2)).WithMessage("Use at most two decimal places.");
        RuleFor(x => x.Note).MaximumLength(300);
    }
}
