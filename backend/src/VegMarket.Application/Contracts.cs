using System.Text.Json.Serialization;
using FluentValidation;
using VegMarket.Domain;

namespace VegMarket.Application;

public sealed record LoginRequest(string Organization, string Login, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record ChangePassword(string CurrentPassword, string NewPassword);
public sealed record TokenPair(string AccessToken, string RefreshToken);
public sealed record Profile(Guid Id, Guid OrganizationId, string OrganizationName, string TimeZone, string Name, AccountRole Role);
public sealed record BranchInfo(Guid Id, string Code, string Name, string? Address, bool CanEdit);
public sealed record CreateBranch(string Code, string Name, string? Address);
public sealed record UpdateBranch(string Name, string? Address);
public sealed record Assignment(Guid BranchId, bool CanEditBranch);
public sealed record CreateUser(string Login, string Name, string Password, AccountRole Role, Assignment[] Branches);
public sealed record UpdateUser([property: JsonRequired] bool Active, Assignment[] Branches);
public sealed record UserInfo(Guid Id, string Login, string Name, AccountRole Role, bool Active, Assignment[] Branches);
public sealed record AuditInfo(Guid Id, string Action, string ActorName, string? EntityName, DateTimeOffset CreatedAt);
public sealed record AuditPage(IReadOnlyList<AuditInfo> Entries, Guid? NextBefore);

public static class Identifiers
{
    public const string SlugPattern = @"\A[a-zA-Z0-9]+(?:-[a-zA-Z0-9]+)*\z";
    public const string LoginPattern = @"\A[a-zA-Z0-9]+(?:[._-][a-zA-Z0-9]+)*\z";
}

public sealed class LoginValidator : AbstractValidator<LoginRequest>
{
    public LoginValidator()
    {
        RuleFor(x => x.Organization).NotEmpty().MaximumLength(48).Matches(Identifiers.SlugPattern);
        RuleFor(x => x.Login).NotEmpty().MaximumLength(64).Matches(Identifiers.LoginPattern);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class ChangePasswordValidator : AbstractValidator<ChangePassword>
{
    public ChangePasswordValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(128);
        RuleFor(x => x.NewPassword).NotEmpty().Length(12, 128).NotEqual(x => x.CurrentPassword);
    }
}

public sealed class CreateBranchValidator : AbstractValidator<CreateBranch>
{
    public CreateBranchValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(24).Matches(Identifiers.SlugPattern);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Address).MaximumLength(300);
    }
}

public sealed class UpdateBranchValidator : AbstractValidator<UpdateBranch>
{
    public UpdateBranchValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Address).MaximumLength(300);
    }
}

public sealed class CreateUserValidator : AbstractValidator<CreateUser>
{
    public CreateUserValidator()
    {
        RuleFor(x => x.Login).NotEmpty().MaximumLength(64).Matches(Identifiers.LoginPattern);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Password).NotEmpty().Length(12, 128);
        RuleFor(x => x.Role).Must(role => role is AccountRole.Manager or AccountRole.Staff);
        RuleFor(x => x.Branches).Must(AssignmentRules.Valid);
    }
}

public sealed class UpdateUserValidator : AbstractValidator<UpdateUser>
{
    public UpdateUserValidator() => RuleFor(x => x.Branches).Must(AssignmentRules.Valid);
}

internal static class AssignmentRules
{
    public static bool Valid(Assignment[]? assignments) =>
        assignments is { Length: <= 100 } &&
        assignments.All(x => x is not null && x.BranchId != Guid.Empty) &&
        assignments.Select(x => x.BranchId).Distinct().Count() == assignments.Length;
}
