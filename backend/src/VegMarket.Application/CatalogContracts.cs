using System.Text.Json.Serialization;
using FluentValidation;
using VegMarket.Domain;

namespace VegMarket.Application;

public sealed record CategoryInfo(Guid Id, string Name);
public sealed record SaveCategory(string Name);
public sealed record SaveProduct(Guid CategoryId, string Name, [property: JsonRequired] bool Active,
    decimal? RetailPrice = null, decimal? WholesalePrice = null);
public sealed record CreateProduct(Guid CategoryId, string Code, string Name, [property: JsonRequired] SellingUnit Unit,
    decimal? RetailPrice = null, decimal? WholesalePrice = null);
public sealed record ProductInfo(Guid Id, Guid CategoryId, string Code, string Name, SellingUnit Unit, bool Active,
    decimal? RetailPrice, decimal? WholesalePrice);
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
        RuleFor(x => x.RetailPrice).Must(ValidPrice).WithMessage("Enter a price of zero or more with up to two decimals.");
        RuleFor(x => x.WholesalePrice).Must(ValidPrice).WithMessage("Enter a price of zero or more with up to two decimals.");
    }

    internal static bool ValidPrice(decimal? price) =>
        price is null || (price >= 0 && price <= TradeLimits.MaxRate && TradeLimits.HasScale(price.Value, 2));
}

public sealed class SaveProductValidator : AbstractValidator<SaveProduct>
{
    public SaveProductValidator()
    {
        RuleFor(x => x.CategoryId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.RetailPrice).Must(CreateProductValidator.ValidPrice)
            .WithMessage("Enter a price of zero or more with up to two decimals.");
        RuleFor(x => x.WholesalePrice).Must(CreateProductValidator.ValidPrice)
            .WithMessage("Enter a price of zero or more with up to two decimals.");
    }
}
