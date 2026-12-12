using CloudOps.Domain;
using CloudOps.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Data;

internal static class Operations
{
    internal static readonly string[] Kinds = ["Router","Switch","Firewall","Physical server","Virtual machine","Cloud resource","Network service","Endpoint"];
    internal sealed record Edit(string? Name, string? Kind, string? Location, Guid Revision);
    internal sealed record Change(Guid Revision, string? Scenario);
    private static bool Valid(Edit edit) => edit.Name?.Trim().Length is > 0 and <= 120 &&
        edit.Location?.Trim().Length is > 0 and <= 120 && Kinds.Contains(edit.Kind);

    internal static void Map(WebApplication app)
    {
        var api = app.MapGroup("/api/operations/{tenantId:guid}").RequireAuthorization();
        api.AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            var db = http.RequestServices.GetRequiredService<FoundationDb>();
            var tenant = Guid.Parse((string)http.Request.RouteValues["tenantId"]!);
            var user = Guid.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, http.RequestAborted);
            var member = await db.Memberships.AsNoTracking().SingleOrDefaultAsync(m =>
                m.TenantId == tenant && m.UserId == user && m.Organization.Active, http.RequestAborted);
            if (member == null) return Results.NotFound();
            var soc = http.GetEndpoint()?.Metadata.GetMetadata<SocEndpoint>() != null;
            var canWrite = member.Role is WorkspaceRole.TenantAdministrator or WorkspaceRole.ITAdministrator ||
                (!soc && member.Role == WorkspaceRole.NetworkEngineer);
            if (http.Request.Method == "POST" && !canWrite)
            {
                db.Add(new OperationEvent {TenantId=tenant,Actor=http.User.Identity!.Name!,AssetName="Workspace",Action="Access denied"});
                await db.SaveChangesAsync(http.RequestAborted);
                await tx.CommitAsync(http.RequestAborted);
                return Results.Forbid();
            }
            try
            {
                var result = await next(ctx);
                await tx.CommitAsync(http.RequestAborted);
                return result;
            }
            catch (DbUpdateConcurrencyException) { return Results.Conflict(); }
            catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 1205 })
            { return Results.Conflict(); }
        });
        NetworkApi.Map(api);
        SocApi.Map(api);
        api.MapGet("/assets", async (Guid tenantId, string? search, string? kind, FoundationDb db) =>
        {
            var rows = db.Set<Asset>().AsNoTracking().Where(a => a.TenantId == tenantId);
            if (!string.IsNullOrWhiteSpace(search)) rows = rows.Where(a => a.Name.Contains(search) || a.Location.Contains(search));
            if (!string.IsNullOrWhiteSpace(kind)) rows = rows.Where(a => a.Kind == kind);
            return await rows.OrderBy(a => a.Name).ThenBy(a => a.Id).ToListAsync();
        });
        api.MapGet("/dashboard", async (Guid tenantId, FoundationDb db) =>
        {
            var assets = await db.Set<Asset>().Where(a => a.TenantId == tenantId)
                .Select(a => new { a.State, a.Latency, a.Loss, a.Kind }).ToListAsync();
            var online = assets.Where(a => a.State != "Offline").ToArray();
            var services = assets.Where(a => a.Kind == "Network service").ToList();
            var healthy = assets.Count(a => a.State == "Online" && a.Latency < 100 && a.Loss == 0);
            var activity = await db.Set<OperationEvent>().AsNoTracking().Where(e => e.TenantId == tenantId)
                .OrderByDescending(e => e.Id).Take(20).ToListAsync();
            var networkAlerts = await NetworkApi.Alerts(db,tenantId);
            return new { total = assets.Count, online = online.Length, offline = assets.Count - online.Length, networkAlerts,
                availability = services.Count == 0 ? (double?)null : Math.Round(100d * services.Count(a => a.State == "Online") / services.Count, 1),
                healthy, alerts = assets.Count - healthy + networkAlerts.Count, latency = online.Length == 0 ? (double?)null : Math.Round(online.Average(a => a.Latency), 1), activity };
        });
        api.MapPost("/assets", async (Guid tenantId, Edit edit, FoundationDb db, ClaimsPrincipal user) =>
        {
            if (!Valid(edit)) return Results.BadRequest();
            var asset = new Asset { TenantId = tenantId, Name = edit.Name!.Trim(), Kind = edit.Kind!, Location = edit.Location!.Trim() };
            db.Add(asset);
            return await Save(db, asset, user, "Registered");
        });
        api.MapPost("/assets/{id:guid}/edit", async (Guid tenantId, Guid id, Edit edit, FoundationDb db, ClaimsPrincipal user) =>
        {
            var asset = await db.Set<Asset>().FindAsync(tenantId,id);
            if (asset == null) return Results.NotFound();
            if (!Valid(edit)) return Results.BadRequest();
            if (asset.Revision != edit.Revision) return Results.Conflict();
            if (asset.Kind != edit.Kind && (await NetworkApi.Read(db,tenantId)).Ports.Any(p => p.Device == id))
                return Results.Conflict(new { error = "Remove this device's network interfaces before changing its type." });
            if (asset.State == "Interrupted" && edit.Kind != "Network service") asset.State = "Online";
            asset.Name = edit.Name!.Trim(); asset.Kind = edit.Kind!; asset.Location = edit.Location!.Trim();
            return await Save(db, asset, user, "Updated");
        });
        api.MapPost("/assets/{id:guid}/remove", async (Guid tenantId, Guid id, Change change, FoundationDb db, ClaimsPrincipal user) =>
        {
            var asset = await db.Set<Asset>().FindAsync(tenantId,id);
            if (asset == null) return Results.NotFound();
            if (asset.Revision != change.Revision) return Results.Conflict();
            if ((await NetworkApi.Read(db,tenantId)).Ports.Any(p => p.Device == id))
                return Results.Conflict(new { error = "Remove this device's network interfaces before deleting it." });
            db.Remove(asset);
            return await Save(db, asset, user, "Removed");
        });
        api.MapPost("/assets/{id:guid}/simulate", async (Guid tenantId, Guid id, Change change, FoundationDb db, ClaimsPrincipal user) =>
        {
            var asset = await db.Set<Asset>().FindAsync(tenantId,id);
            if (asset == null) return Results.NotFound();
            if (asset.Revision != change.Revision) return Results.Conflict();
            switch (change.Scenario)
            {
                case "Device outage": asset.State = "Offline"; break;
                case "High latency": asset.Latency = 180; break;
                case "Packet loss": asset.Loss = 12; break;
                case "Service interruption" when asset.Kind == "Network service": asset.State = "Interrupted"; break;
                case "Recovery": asset.State = "Online"; asset.Latency = 12; asset.Loss = 0; break;
                default: return Results.BadRequest();
            }
            return await Save(db, asset, user, change.Scenario);
        });
    }
    private static async Task<IResult> Save(FoundationDb db, Asset asset, ClaimsPrincipal user, string action)
    {
        asset.Revision = Guid.NewGuid();
        db.Add(new OperationEvent { TenantId = asset.TenantId, AssetId=asset.Id, AssetName = asset.Name, Actor = user.Identity!.Name!, Action = action });
        await db.SaveChangesAsync();
        return Results.Ok(new { asset.Id, asset.Revision });
    }
}
