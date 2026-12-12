using System.Text.Json.Serialization;
using FluentValidation;
using VegMarket.Domain;

namespace VegMarket.Application;

public sealed record BranchName(Guid Id, string Code, string Name);
public sealed record TransferLineInput(Guid ProductId, [property: JsonRequired] decimal Quantity);
/// <summary>DispatchNow lets an owner or manager of the source branch send the goods in the same step.</summary>
public sealed record PostTransfer(Guid ClientRequestId, Guid FromBranchId, Guid ToBranchId, TransferLineInput[] Lines,
    string? Note = null, bool DispatchNow = false);
/// <summary>A quantity per transfer line, by line number. Lines left out count as zero.</summary>
public sealed record TransferQuantity([property: JsonRequired] int LineNumber, [property: JsonRequired] decimal Quantity);
public sealed record TransferStep(TransferQuantity[] Lines, string? Note = null);

public sealed record TransferLineInfo(int LineNumber, Guid ProductId, string ProductCode, string ProductName,
    SellingUnit Unit, decimal Requested, decimal? Dispatched, decimal? Received, decimal? Cost, decimal? Shortage);
public sealed record TransferDocument(Guid Id, string Number, TransferStatus Status, Guid FromBranchId,
    string FromBranch, Guid ToBranchId, string ToBranch, string? Note, string? ReceiptNote, string RequestedBy,
    DateTimeOffset RequestedAt, string? DispatchedBy, DateTimeOffset? DispatchedAt, string? ReceivedBy,
    DateTimeOffset? ReceivedAt, decimal? Value, decimal? ShortageValue, IReadOnlyList<TransferLineInfo> Lines);
public sealed record TransferSummary(Guid Id, string Number, TransferStatus Status, Guid FromBranchId, string FromBranch,
    Guid ToBranchId, string ToBranch, int Items, decimal? Value, DateTimeOffset RequestedAt);
public sealed record TransferPage(IReadOnlyList<TransferSummary> Items, DateTimeOffset? NextBefore);

public sealed class PostTransferValidator : AbstractValidator<PostTransfer>
{
    public PostTransferValidator()
    {
        RuleFor(x => x.ClientRequestId).NotEmpty();
        RuleFor(x => x.FromBranchId).NotEmpty();
        RuleFor(x => x.ToBranchId).NotEmpty().NotEqual(x => x.FromBranchId).WithMessage("Choose two different branches.");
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
    }
}

public sealed class TransferStepValidator : AbstractValidator<TransferStep>
{
    public TransferStepValidator()
    {
        RuleFor(x => x.Lines).NotNull().Must(l => l.Length <= TradeLimits.MaxLines);
        RuleFor(x => x.Lines).Must(l => l.Select(i => i?.LineNumber).Distinct().Count() == l.Length)
            .When(x => x.Lines is not null).WithMessage("Enter each line once.");
        RuleForEach(x => x.Lines).NotNull().ChildRules(line =>
        {
            line.RuleFor(x => x.LineNumber).GreaterThan(0);
            line.RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0).LessThanOrEqualTo(TradeLimits.MaxQuantity)
                .Must(q => TradeLimits.HasScale(q, 3)).WithMessage("Use at most three decimal places.");
        });
        RuleFor(x => x.Note).MaximumLength(300);
    }
}
