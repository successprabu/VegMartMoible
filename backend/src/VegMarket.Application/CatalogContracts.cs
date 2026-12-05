using System.Text.Json.Serialization;
using FluentValidation;
using VegMarket.Domain;

namespace VegMarket.Application;

public sealed record CategoryInfo(Guid Id, string Name);
public sealed record SaveCategory(string Name);
public sealed record SaveProduct(Guid CategoryId, string Name, [property: JsonRequired] bool Active);
public sealed record CreateProduct(Guid CategoryId, string Code, string Name, [property: JsonRequired] SellingUnit Unit);
public sealed record ProductInfo(Guid Id, Guid CategoryId, string Code, string Name, SellingUnit Unit, bool Active);
public sealed record ProductPage(IReadOnlyList<ProductInfo> Items, string? NextAfter);

public sealed class SaveCategoryValidator : AbstractValidator<SaveCategory>
{
    public SaveCategoryValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(80);
}

public sealed class CreateProductValidator : AbstractValidator<CreateProduct>
{
    public CreateProductValidator()
    {
        RuleFor(x => x.CategoryId).NotEmpty();
        RuleFor(x => x.Code).NotEmpty().MaximumLength(32).Matches(Identifiers.LoginPattern);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Unit).IsInEnum();
    }
}

public sealed class SaveProductValidator : AbstractValidator<SaveProduct>
{
    public SaveProductValidator()
    {
        RuleFor(x => x.CategoryId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
    }
}
