using FluentValidation;
using VegMarket.Domain;

namespace VegMarket.Application;

/// <summary>
/// Money received from a customer or paid to a supplier. Payments say how it was paid; the total is spread over the
/// party's open bills, oldest first. BillId, when given, is settled first (for "collect on this bill").
/// </summary>
public sealed record PostSettlement(Guid ClientRequestId, Guid PartyId, PaymentInput[] Payments, Guid? BillId = null,
    string? Note = null);

public sealed record AllocationInfo(Guid BillId, string BillNumber, decimal Amount);
public sealed record SettlementDocument(Guid Id, string Number, PartyKind Kind, Guid BranchId, Guid PartyId,
    string PartyName, DateOnly BusinessDate, decimal Amount, decimal BalanceAfter, string? Note, string CreatedBy,
    DateTimeOffset CreatedAt, IReadOnlyList<PaymentInfo> Payments, IReadOnlyList<AllocationInfo> Allocations);
public sealed record SettlementSummary(Guid Id, string Number, PartyKind Kind, Guid PartyId, string PartyName,
    decimal Amount, DateTimeOffset CreatedAt);
public sealed record SettlementPage(IReadOnlyList<SettlementSummary> Items, int? NextBefore);

/// <summary>
/// One line of a customer or supplier account. Total is the document's own amount; Change is what it did to the
/// balance (a bill adds what was left on credit, a return or a settlement takes off); BalanceAfter is the running
/// balance. Kind is Sale, Purchase, SaleReturn, PurchaseReturn, Collection or SupplierPayment.
/// </summary>
public sealed record StatementEntry(DocumentKind Kind, Guid Id, Guid BranchId, string Number, DateOnly BusinessDate,
    DateTimeOffset CreatedAt, decimal Total, decimal Change, decimal BalanceAfter);
/// <summary>Entries are newest first. OpeningBalance is the balance before the oldest entry listed.</summary>
public sealed record PartyStatement(PartyInfo Party, decimal OpeningBalance, IReadOnlyList<StatementEntry> Entries);

public sealed class PostSettlementValidator : AbstractValidator<PostSettlement>
{
    public PostSettlementValidator()
    {
        RuleFor(x => x.ClientRequestId).NotEmpty();
        RuleFor(x => x.PartyId).NotEmpty();
        RuleFor(x => x.Payments).NotNull().NotEmpty()
            .Must(p => p.Select(x => x?.Mode).Distinct().Count() == p.Length).WithMessage("Enter each payment mode once.");
        RuleForEach(x => x.Payments).NotNull().SetValidator(new PaymentValidator());
        RuleFor(x => x.Payments).Must(p => p.Where(x => x is not null).Sum(x => x.Amount) <= TradeLimits.MaxAmount)
            .When(x => x.Payments is not null).WithMessage("The amount is too large.");
        RuleFor(x => x.Note).MaximumLength(300);
    }
}
