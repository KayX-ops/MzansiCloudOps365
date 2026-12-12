using CloudOps.Domain;
namespace CloudOps.Application;

public sealed record Workspace(Guid Id, string Name, WorkspaceRole Role);
public interface IWorkspaceAccess
{
    Task<List<Workspace>> ListAsync(Guid userId, CancellationToken cancellation);
    Task<Workspace?> FindAsync(Guid userId, Guid tenantId, CancellationToken cancellation);
}
