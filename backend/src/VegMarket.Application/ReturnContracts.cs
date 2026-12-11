using System.Text.Json.Serialization;
using FluentValidation;
using VegMarket.Domain;

namespace VegMarket.Application;

/// <summary>A quantity to take back from one line of the original bill, by its line number.</summary>
public sealed record ReturnLineInput([property: JsonRequired] int LineNumber, [property: JsonRequired] decimal Quantity);

/// <summary>
/// Payments are what is paid back now (to the customer, or by the supplier). Whatever is not paid back comes off
/// what is still owed on the original bill, and cannot be more than that.
/// </summary>
public sealed record PostReturn(Guid ClientRequestId, ReturnLineInput[] Lines, PaymentInput[] Payments,
    string? Note = null);

public sealed record ReturnSummary(Guid Id, string Number, DocumentKind Kind, string SourceNumber, string? PartyName,
    decimal Total, decimal Refunded, decimal Credit, int Items, DateTimeOffset CreatedAt);
public sealed record ReturnPage(IReadOnlyList<ReturnSummary> Items, int? NextBefore);
public sealed record ReturnDocument(Guid Id, string Number, DocumentKind Kind, Guid BranchId, Guid SourceId,
    string SourceNumber, Guid? PartyId, string? PartyName, DateOnly BusinessDate, decimal Total, decimal Refunded,
    decimal Credit, decimal? Cost, string? Note, string CreatedBy, DateTimeOffset CreatedAt,
    IReadOnlyList<TradeLineInfo> Lines, IReadOnlyList<PaymentInfo> Payments);

/// <summary>Counted is the quantity physically on hand now; the API posts the difference from its own figure.</summary>
public sealed record AdjustmentLineInput(Guid ProductId, [property: JsonRequired] decimal Counted);
public sealed record PostAdjustment(Guid ClientRequestId, [property: JsonRequired] AdjustmentReason Reason,
    AdjustmentLineInput[] Lines, string? Note = null);
public sealed record AdjustmentLineInfo(Guid ProductId, string ProductCode, string ProductName, SellingUnit Unit,
    decimal SystemQuantity, decimal Counted, decimal Difference, decimal Value);
public sealed record AdjustmentDocument(Guid Id, string Number, Guid BranchId, AdjustmentReason Reason,
    DateOnly BusinessDate, decimal Value, string? Note, string CreatedBy, DateTimeOffset CreatedAt,
    IReadOnlyList<AdjustmentLineInfo> Lines);

/// <summary>Empty values fall back to the catalog price, or switch the low-stock alert off.</summary>
public sealed record SaveBranchProduct(decimal? RetailPrice, decimal? WholesalePrice, decimal? MinimumStock);
public sealed record BranchProductInfo(Guid ProductId, decimal? RetailPrice, decimal? WholesalePrice,
    decimal? MinimumStock);

public sealed class PostReturnValidator : AbstractValidator<PostReturn>
{
    public PostReturnValidator()
    {
        RuleFor(x => x.ClientRequestId).NotEmpty();
        RuleFor(x => x.Lines).NotNull().NotEmpty().Must(l => l.Length <= TradeLimits.MaxLines)
            .WithMessage($"A return can have at most {TradeLimits.MaxLines} lines.");
        RuleFor(x => x.Lines).Must(l => l.Select(i => i?.LineNumber).Distinct().Count() == l.Length)
            .When(x => x.Lines is not null).WithMessage("Enter each bill line once.");
        RuleForEach(x => x.Lines).NotNull().ChildRules(line =>
        {
            line.RuleFor(x => x.LineNumber).GreaterThan(0);
            line.RuleFor(x => x.Quantity).GreaterThan(0).LessThanOrEqualTo(TradeLimits.MaxQuantity)
                .Must(q => TradeLimits.HasScale(q, 3)).WithMessage("Use at most three decimal places.");
        });
        RuleFor(x => x.Payments).NotNull().Must(p => p.Select(x => x?.Mode).Distinct().Count() == p.Length)
            .WithMessage("Enter each payment mode once.");
        RuleForEach(x => x.Payments).SetValidator(new PaymentValidator());
        RuleFor(x => x.Note).MaximumLength(300);
    }
}

public sealed class PostAdjustmentValidator : AbstractValidator<PostAdjustment>
{
    public PostAdjustmentValidator()
    {
        RuleFor(x => x.ClientRequestId).NotEmpty();
        RuleFor(x => x.Reason).IsInEnum();
        RuleFor(x => x.Lines).NotNull().NotEmpty().Must(l => l.Length <= TradeLimits.MaxLines)
            .WithMessage($"An adjustment can have at most {TradeLimits.MaxLines} lines.");
        RuleFor(x => x.Lines).Must(l => l.Select(i => i?.ProductId).Distinct().Count() == l.Length)
            .When(x => x.Lines is not null).WithMessage("Enter each product once.");
        RuleForEach(x => x.Lines).NotNull().ChildRules(line =>
        {
            line.RuleFor(x => x.ProductId).NotEmpty();
            line.RuleFor(x => x.Counted).GreaterThanOrEqualTo(0).LessThanOrEqualTo(TradeLimits.MaxQuantity)
                .Must(q => TradeLimits.HasScale(q, 3)).WithMessage("Use at most three decimal places.");
        });
        RuleFor(x => x.Note).MaximumLength(300);
        RuleFor(x => x.Note).NotEmpty().When(x => x.Reason == AdjustmentReason.Other)
            .WithMessage("Say why the stock is being adjusted.");
    }
}

public sealed class SaveBranchProductValidator : AbstractValidator<SaveBranchProduct>
{
    public SaveBranchProductValidator()
    {
        RuleFor(x => x.RetailPrice).GreaterThanOrEqualTo(0).LessThanOrEqualTo(TradeLimits.MaxRate)
            .Must(p => TradeLimits.HasScale(p!.Value, 2)).WithMessage("Use at most two decimal places.")
            .When(x => x.RetailPrice is not null);
        RuleFor(x => x.WholesalePrice).GreaterThanOrEqualTo(0).LessThanOrEqualTo(TradeLimits.MaxRate)
            .Must(p => TradeLimits.HasScale(p!.Value, 2)).WithMessage("Use at most two decimal places.")
            .When(x => x.WholesalePrice is not null);
        RuleFor(x => x.MinimumStock).GreaterThan(0).LessThanOrEqualTo(TradeLimits.MaxQuantity)
            .Must(q => TradeLimits.HasScale(q!.Value, 3)).WithMessage("Use at most three decimal places.")
            .When(x => x.MinimumStock is not null);
    }
}
