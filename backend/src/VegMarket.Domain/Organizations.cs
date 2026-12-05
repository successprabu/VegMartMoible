namespace VegMarket.Domain;

public sealed class Organization
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Slug { get; init; }
    public required string Name { get; init; }
    public required string TimeZone { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed class Branch
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required string Name { get; set; }
    public required string Code { get; init; }
    public string? Address { get; set; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
}

public enum AccountRole { Owner, Manager, Staff }

public sealed class User
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required string Login { get; init; }
    public required string Name { get; init; }
    public required AccountRole Role { get; init; }
    public string PasswordHash { get; set; } = "";
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; init; }
    public Guid? CreatedBy { get; init; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
}

public sealed class BranchMembership
{
    public required Guid OrganizationId { get; init; }
    public required Guid BranchId { get; init; }
    public required Guid UserId { get; init; }
    public required bool CanEditBranch { get; init; }
}

public sealed class Session
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required Guid UserId { get; init; }
    public required string RefreshHash { get; set; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class AuditEntry
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid OrganizationId { get; init; }
    public required Guid ActorId { get; init; }
    public required Guid EntityId { get; init; }
    public required string Action { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}
