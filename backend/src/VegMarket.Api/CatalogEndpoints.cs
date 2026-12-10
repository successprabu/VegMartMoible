using Microsoft.EntityFrameworkCore;
using VegMarket.Application;
using VegMarket.Domain;
using VegMarket.Persistence;

namespace VegMarket.Api;

internal static class CatalogEndpoints
{
    public static void MapCatalog(this RouteGroupBuilder api)
    {
        var catalog = api.MapGroup("").RequireAuthorization().WithTags("Catalog");
        catalog.MapGet("/categories", ListCategories);
        catalog.MapPost("/categories", AddCategory);
        catalog.MapPut("/categories/{id:guid}", UpdateCategory);
        catalog.MapGet("/products", ListProducts);
        catalog.MapPost("/products", AddProduct);
        catalog.MapPut("/products/{id:guid}", UpdateProduct);
    }

    private static async Task<IResult> ListCategories(HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanRead(db, actor, ct))
            return Results.Forbid();
        return Results.Ok(await db.ProductCategories.AsNoTracking().Where(x => x.OrganizationId == actor.OrganizationId)
            .OrderBy(c => c.Name).ThenBy(c => c.Id).Select(c => new CategoryInfo(c.Id, c.Name)).ToListAsync(ct));
    }

    private static async Task<IResult> AddCategory(SaveCategory input, SaveCategoryValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!actor.IsOwner)
            return Results.Forbid();
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        var now = clock.GetUtcNow();
        var name = input.Name.Trim();
        var category = new ProductCategory
        {
            OrganizationId = actor.OrganizationId, Name = name, NormalizedName = name.ToUpperInvariant(),
            CreatedBy = actor.Id, CreatedAt = now
        };
        db.Add(category);
        BusinessEndpoints.Audit(db, actor, category.Id, "category.created", now);
        await db.SaveChangesAsync(ct);
        return Results.Json(new CategoryInfo(category.Id, category.Name), statusCode: 201);
    }

    private static async Task<IResult> UpdateCategory(Guid id, SaveCategory input, SaveCategoryValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!actor.IsOwner)
            return Results.Forbid();
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        var category = await db.ProductCategories.SingleOrDefaultAsync(x =>
            x.OrganizationId == actor.OrganizationId && x.Id == id, ct);
        if (category is null)
            return Results.NotFound();
        var now = clock.GetUtcNow();
        category.Name = input.Name.Trim();
        category.NormalizedName = category.Name.ToUpperInvariant();
        category.UpdatedAt = now;
        category.UpdatedBy = actor.Id;
        BusinessEndpoints.Audit(db, actor, id, "category.updated", now);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ListProducts(string? search, string? after, Guid? categoryId,
        HttpContext http, MarketDb db, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!await CanRead(db, actor, ct))
            return Results.Forbid();
        if (search is { Length: > 80 } || after is { Length: > 32 })
            return Results.BadRequest();
        var query = db.Products.AsNoTracking().Where(p => p.OrganizationId == actor.OrganizationId
            && (actor.IsOwner || p.Active));
        if (categoryId is { } category)
            query = query.Where(p => p.CategoryId == category);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(p => EF.Functions.ILike(p.Name, pattern, "\\") ||
                EF.Functions.ILike(p.Code, pattern, "\\"));
        }
        if (!string.IsNullOrEmpty(after))
            query = query.Where(p => p.Code.CompareTo(after) > 0);

        const int pageSize = 30;
        var items = await query.OrderBy(p => p.Code).Take(pageSize + 1)
            .Select(p => new ProductInfo(p.Id, p.CategoryId, p.Code, p.Name, p.Unit, p.Active, p.RetailPrice, p.WholesalePrice)).ToListAsync(ct);
        var hasMore = items.Count > pageSize;
        if (hasMore)
            items.RemoveAt(pageSize);
        return Results.Ok(new ProductPage(items, hasMore ? items[^1].Code : null));
    }

    private static async Task<IResult> AddProduct(CreateProduct input, CreateProductValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!actor.IsOwner)
            return Results.Forbid();
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await HasCategory(db, actor, input.CategoryId, ct))
            return InvalidCategory();

        var now = clock.GetUtcNow();
        var product = new Product
        {
            OrganizationId = actor.OrganizationId, Code = input.Code.ToUpperInvariant(), Name = input.Name.Trim(),
            CategoryId = input.CategoryId, Unit = input.Unit, RetailPrice = input.RetailPrice,
            WholesalePrice = input.WholesalePrice, CreatedBy = actor.Id, CreatedAt = now
        };
        db.Add(product);
        BusinessEndpoints.Audit(db, actor, product.Id, "product.created", now);
        await db.SaveChangesAsync(ct);
        return Results.Json(new ProductInfo(product.Id, product.CategoryId, product.Code, product.Name,
            product.Unit, product.Active, product.RetailPrice, product.WholesalePrice), statusCode: 201);
    }

    private static async Task<IResult> UpdateProduct(Guid id, SaveProduct input, SaveProductValidator validator,
        HttpContext http, MarketDb db, TimeProvider clock, CancellationToken ct)
    {
        var actor = Actor.From(http);
        if (!actor.IsOwner)
            return Results.Forbid();
        if (await Input.Errors(validator, input, ct) is { } errors)
            return errors;
        if (!await HasCategory(db, actor, input.CategoryId, ct))
            return InvalidCategory();
        var product = await db.Products.SingleOrDefaultAsync(p => p.OrganizationId == actor.OrganizationId && p.Id == id, ct);
        if (product is null)
            return Results.NotFound();

        var now = clock.GetUtcNow();
        product.Name = input.Name.Trim();
        product.CategoryId = input.CategoryId;
        product.Active = input.Active;
        product.RetailPrice = input.RetailPrice;
        product.WholesalePrice = input.WholesalePrice;
        product.UpdatedBy = actor.Id;
        product.UpdatedAt = now;
        BusinessEndpoints.Audit(db, actor, product.Id, "product.updated", now);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static Task<bool> CanRead(MarketDb db, Actor actor, CancellationToken ct) => actor.IsOwner
        ? Task.FromResult(true)
        : db.UserBranches.AnyAsync(g => g.OrganizationId == actor.OrganizationId && g.UserId == actor.Id, ct);

    private static Task<bool> HasCategory(MarketDb db, Actor actor, Guid categoryId, CancellationToken ct) =>
        db.ProductCategories.AnyAsync(c => c.OrganizationId == actor.OrganizationId && c.Id == categoryId, ct);

    private static IResult InvalidCategory() => Results.ValidationProblem(new Dictionary<string, string[]>
    {
        ["categoryId"] = ["The selected category is invalid."]
    });
}
