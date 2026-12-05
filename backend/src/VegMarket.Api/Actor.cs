using FluentValidation;
using VegMarket.Domain;

namespace VegMarket.Api;

internal sealed record Actor(Guid Id, Guid OrganizationId, Guid SessionId, AccountRole Role)
{
    public bool IsOwner => Role == AccountRole.Owner;
    public static Actor From(HttpContext context) => (Actor)context.Items[typeof(Actor)]!;
}

internal static class Input
{
    public static async Task<IResult?> Errors<T>(IValidator<T> validator, T input, CancellationToken ct)
    {
        var result = await validator.ValidateAsync(input, ct);
        return result.IsValid ? null : Results.ValidationProblem(result.ToDictionary());
    }
}
