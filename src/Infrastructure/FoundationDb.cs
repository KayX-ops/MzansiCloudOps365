using CloudOps.Domain;
using CloudOps.Application;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CloudOps.Infrastructure;

public sealed class Account : IdentityUser<Guid> { }

public sealed class FoundationDb(DbContextOptions<FoundationDb> options)
    : IdentityUserContext<Account, Guid>(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<AuthenticationEvent> AuthenticationEvents => Set<AuthenticationEvent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        var organizations = model.Entity<Organization>();
        organizations.Property(x => x.Name).HasMaxLength(160);
        organizations.HasData(
            new Organization { Id = new("10000000-0000-4000-8000-000000000001"), Name = "Johannesburg Enterprise Solutions" },
            new Organization { Id = new("10000000-0000-4000-8000-000000000002"), Name = "Pretoria Digital Services" },
            new Organization { Id = new("10000000-0000-4000-8000-000000000003"), Name = "Cape Town Cloud Systems" });
        var members = model.Entity<Membership>();
        members.HasKey(x => new { x.TenantId, x.UserId });
        members.HasIndex(x => new { x.UserId, x.TenantId });
        members.HasOne(x => x.Organization).WithMany().HasForeignKey(x => x.TenantId);
        members.HasOne<Account>().WithMany().HasForeignKey(x => x.UserId);
        members.Property(x => x.Role).HasConversion<string>().HasMaxLength(32);
        model.Entity<AuthenticationEvent>().Property(x => x.Outcome).HasMaxLength(32);
    }
}

public sealed class WorkspaceAccess(FoundationDb db) : IWorkspaceAccess
{
    private IQueryable<Membership> Accessible(Guid userId) =>
        db.Memberships.AsNoTracking()
            .Where(m => m.UserId == userId && m.Organization.Active);

    public Task<List<Workspace>> ListAsync(Guid userId, CancellationToken cancellation) =>
        Accessible(userId)
            .OrderBy(m => m.Organization.Name)
            .Select(m => new Workspace(m.TenantId, m.Organization.Name, m.Role))
            .ToListAsync(cancellation);

    public Task<Workspace?> FindAsync(Guid userId, Guid tenantId, CancellationToken cancellation) =>
        Accessible(userId)
            .Where(m => m.TenantId == tenantId)
            .Select(m => new Workspace(m.TenantId, m.Organization.Name, m.Role))
            .SingleOrDefaultAsync(cancellation);
}
