using CloudOps.Infrastructure;
using CloudOps.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;

internal sealed class Asset
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Location { get; set; } = "";
    public string State { get; set; } = "Online";
    public int Latency { get; set; } = 12;
    public int Loss { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
}

internal sealed class OperationEvent
{
    public Guid? AssetId { get; set; }
    public long Id { get; set; }
    public Guid TenantId { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
    public string Actor { get; set; } = "";
    public string AssetName { get; set; } = "";
    public string Action { get; set; } = "";
}

internal sealed class OperationsModel(ModelCustomizerDependencies deps) : RelationalModelCustomizer(deps)
{
    public override void Customize(ModelBuilder model, DbContext db)
    {
        base.Customize(model, db);
        SocSchema.Configure(model);
        model.Entity<AuthenticationEvent>().Property<Guid?>("SocTenantId");
        model.Entity<AuthenticationEvent>().Property<string>("SocPeerIp").HasMaxLength(48);
        model.Entity<AuthenticationEvent>().Property<bool?>("SocAttributed");
        var assets = model.Entity<Asset>();
        assets.HasKey(a => new { a.TenantId, a.Id });
        assets.HasOne<Organization>().WithMany().HasForeignKey(a => a.TenantId);
        assets.Property(a => a.Name).HasMaxLength(120);
        assets.Property(a => a.Location).HasMaxLength(120);
        assets.Property(a => a.Revision).IsConcurrencyToken();
        var events = model.Entity<OperationEvent>();
        var topology = model.Entity<NetworkRecord>();
        topology.HasKey(n => n.TenantId);
        topology.HasOne<Organization>().WithOne().HasForeignKey<NetworkRecord>(n => n.TenantId);
        topology.Property(n => n.Revision).IsConcurrencyToken();
        events.HasOne<Organization>().WithMany().HasForeignKey(e => e.TenantId);
        events.HasIndex(e => new { e.TenantId, e.Id });
    }
}

internal static class DevCatalog
{
    internal static string Connection(string root)
    {
        var catalog = Environment.GetEnvironmentVariable("MZANSI_PHASE2_TEST") == "1" ? "MzansiPhase2QA" : "MzansiPhase2Dev";
        var directory = Path.GetFullPath(Path.Combine(root, "..", ".local", "data"));
        Directory.CreateDirectory(directory);
        // LocalDB catalog names are shared by all checkouts under a Windows account.
        // Keep existing installations attached to their original files.
        if (!File.Exists(Path.Combine(directory, catalog + ".mdf")))
        {
            var existing = Directory.GetFiles(directory, catalog + "_*.mdf");
            if (existing.Length > 1) throw new InvalidOperationException("Multiple matching lab catalogs in this checkout.");
            var pathBytes = System.Text.Encoding.UTF8.GetBytes(directory.ToUpperInvariant());
            catalog = existing.Length == 1 ? Path.GetFileNameWithoutExtension(existing[0])
                : catalog + "_" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pathBytes))[..12];
        }
        return new SqlConnectionStringBuilder { DataSource = @"(localdb)\MSSQLLocalDB", InitialCatalog = catalog,
            AttachDBFilename = Path.Combine(directory, catalog + ".mdf"), IntegratedSecurity = true,
            TrustServerCertificate = true, Encrypt = true, ConnectTimeout = 60 }.ConnectionString;
    }

    internal static async Task Initialize(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FoundationDb>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<Account>>();
        await db.Database.EnsureCreatedAsync();
        Guid[] seeded = [
            new("10000000-0000-4000-8000-000000000001"),
            new("10000000-0000-4000-8000-000000000002"),
            new("10000000-0000-4000-8000-000000000003") ];
        string[] cities = ["jhb","pta","cpt"];
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        // EnsureCreated initializes a new lab. Existing Phase 2 catalogs need only this additive upgrade.
        await db.Database.ExecuteSqlRawAsync("""
            DECLARE @lockResult int;
            EXEC @lockResult = sp_getapplock @Resource='MzansiNetworkSchemaV1', @LockMode='Exclusive', @LockOwner='Transaction';
            IF @lockResult < 0 THROW 51000, 'Network schema lock unavailable.', 1;
            IF OBJECT_ID(N'dbo.NetworkRecord', N'U') IS NULL
                CREATE TABLE dbo.NetworkRecord (
                    TenantId uniqueidentifier NOT NULL PRIMARY KEY REFERENCES dbo.Organizations(Id) ON DELETE CASCADE,
                    Revision uniqueidentifier NOT NULL,
                    Configuration nvarchar(max) NOT NULL
                );
            """);
        await db.Database.ExecuteSqlRawAsync(SocSchema.Upgrade);
        for (int i = 0; i < seeded.Length; i++)
        {
            var tenant = seeded[i];
            var city = cities[i];
            foreach (var role in new[] { WorkspaceRole.TenantAdministrator, WorkspaceRole.Employee })
            {
                var name = city + (role == WorkspaceRole.Employee ? ".viewer" : ".admin");
                if (await users.FindByNameAsync(name) != null) continue;
                var user = new Account { Id = Guid.NewGuid(), UserName = name };
                var secret = Environment.GetEnvironmentVariable("P2_" + name.Replace('.','_'));
                if (secret == null || !(await users.CreateAsync(user, secret)).Succeeded) throw new InvalidOperationException("Development credential setup failed.");
                db.Memberships.Add(new Membership { TenantId = tenant, UserId = user.Id, Role = role });
            }
            if (await db.Set<OperationEvent>().AnyAsync(e => e.TenantId == tenant)) continue;
            string[] names = ["edge-rtr","core-sw","edge-fw","hypervisor","app-vm","storage","dns"];
            for (int n = 0; n < names.Length; n++)
            {
                var asset = new Asset { TenantId = tenant, Name = $"{city}-{names[n]}-01", Kind = Operations.Kinds[n],
                    Location = city.ToUpperInvariant() + " / DC1", Latency = n + 4 };
                db.Add(asset);
                db.Add(new OperationEvent { TenantId = tenant, AssetName = asset.Name, Actor = "Development setup", Action = "Registered" });
            }
        }
        await db.SaveChangesAsync();
        var orgName = Environment.GetEnvironmentVariable("MZANSI_V2_NEW_ORG")?.Trim();
        if (!string.IsNullOrEmpty(orgName))
        {
            var login = Environment.GetEnvironmentVariable("MZANSI_V2_OWNER")?.Trim();
            var password = Environment.GetEnvironmentVariable("MZANSI_V2_SECRET");
            if (orgName.Length > 160 || string.IsNullOrWhiteSpace(login) || login.Length > 60 ||
                string.IsNullOrEmpty(password) || password.Length > 256 ||
                await db.Organizations.AnyAsync(o => o.Name == orgName))
                throw new InvalidOperationException("Choose a unique organisation and valid owner credentials.");
            var owner = new Account { Id = Guid.NewGuid(), UserName = login };
            if (!(await users.CreateAsync(owner,password)).Succeeded)
                throw new InvalidOperationException("Check owner username and password complexity.");
            var org = new Organization { Id = Guid.NewGuid(), Name = orgName, Active = true };
            db.Organizations.Add(org);
            db.Memberships.Add(new Membership { UserId = owner.Id, TenantId = org.Id, Role = WorkspaceRole.TenantAdministrator });
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
    }
}
