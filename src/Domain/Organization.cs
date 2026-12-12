namespace CloudOps.Domain;

public enum WorkspaceRole { TenantAdministrator, ITAdministrator, NetworkEngineer, SecurityAnalyst, HelpDeskTechnician, Employee }

public sealed class Organization
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public bool Active { get; set; } = true;
}

public sealed class Membership
{
    public Guid TenantId { get; init; }
    public Guid UserId { get; init; }
    public WorkspaceRole Role { get; set; }
    public Organization Organization { get; init; } = null!;
}

public sealed class AuthenticationEvent
{
    public long Id { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
    public Guid? UserId { get; init; }
    public required string Outcome { get; init; }
}
