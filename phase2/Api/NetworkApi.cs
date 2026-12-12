using CloudOps.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text.Json;

internal static class NetworkApi
{
    internal sealed record Update(Guid Revision, NetworkConfig Config);
    internal static async Task<NetworkConfig> Read(FoundationDb db, Guid tenant) =>
        (await db.Set<NetworkRecord>().FindAsync(tenant))?.Read() ?? NetworkConfig.Empty;
    private static Task<Dictionary<Guid,Asset>> Inventory(FoundationDb db, Guid tenant) =>
        db.Set<Asset>().AsNoTracking().Where(a => a.TenantId == tenant).ToDictionaryAsync(a => a.Id);
    internal static async Task<List<string>> Alerts(FoundationDb db, Guid tenant)
    {
        var config = await Read(db,tenant);
        return config.Ports.Length == 0 ? [] : new NetworkLab(config,await Inventory(db,tenant)).Alerts();
    }
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/network", async (Guid tenantId, FoundationDb db) =>
        {
            var row = await db.Set<NetworkRecord>().FindAsync(tenantId);
            var config = row?.Read() ?? NetworkConfig.Empty;
            var lab = new NetworkLab(config,await Inventory(db,tenantId));
            return new { revision = row?.Revision ?? Guid.Empty, config,
                ranges = config.Subnets.Select(s => Prefix.Parse(s.Cidr).Range()),
                operational = config.Ports.ToDictionary(p => p.Id,lab.Operational), alerts = lab.Alerts() };
        });
        api.MapGet("/network/probe", async (Guid tenantId, Guid source, string destination, FoundationDb db) =>
        {
            try { return Results.Ok(new NetworkLab(await Read(db,tenantId),await Inventory(db,tenantId)).Test(source,destination)); }
            catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
        });
        api.MapPost("/network", async (Guid tenantId, Update update, ClaimsPrincipal user, FoundationDb db) =>
        {
            var row = await db.Set<NetworkRecord>().FindAsync(tenantId);
            if (update.Revision != (row?.Revision ?? Guid.Empty)) return Results.Conflict();
            try { NetworkModel.Validate(update.Config,await Inventory(db,tenantId)); }
            catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
            var previous = row?.Read() ?? NetworkConfig.Empty;
            if (row == null) { row = new NetworkRecord { TenantId = tenantId }; db.Add(row); }
            row.Revision = Guid.NewGuid();
            row.Configuration = JsonSerializer.Serialize(update.Config);
            foreach (var change in Changes(previous,update.Config))
                db.Add(new OperationEvent { TenantId = tenantId, AssetName = "Network topology", Actor = user.Identity!.Name!, Action = change });
            await db.SaveChangesAsync();
            return Results.Ok(new { row.Revision });
        }).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(512_000));
    }
    private static IEnumerable<string> Changes(NetworkConfig old, NetworkConfig next)
    {
        foreach (var port in next.Ports)
        {
            var was = old.Ports.FirstOrDefault(p => p.Id == port.Id);
            if (was == null) { yield return "Interface added: " + port.Name; continue; }
            if (was.Enabled != port.Enabled) yield return port.Name + (port.Enabled ? ": interface enabled" : ": interface shutdown");
            if (was.Mode != port.Mode || !was.Vlans.SequenceEqual(port.Vlans)) yield return port.Name + ": VLAN membership changed";
            if (was.Address != port.Address || was.Gateway != port.Gateway) yield return port.Name + ": addressing or gateway changed";
            if (was.Name != port.Name || was.Device != port.Device) yield return port.Name + ": interface updated";
        }
        if (old.Ports.Any(p => next.Ports.All(q => p.Id != q.Id))) yield return "Interface removed";
        foreach (var link in next.Links)
        {
            var was = old.Links.FirstOrDefault(l => l.A == link.A && l.B == link.B);
            if (was == null) yield return "Link connected";
            else if (was.Up != link.Up) yield return link.Up ? "Link recovered" : "Link failure";
        }
        if (old.Links.Any(l => next.Links.All(q => l.A != q.A || l.B != q.B))) yield return "Link removed";
        if (!old.Routes.SequenceEqual(next.Routes)) yield return "Routing table changed";
        if (!old.Subnets.SequenceEqual(next.Subnets)) yield return "Subnet plan changed";
        if (!old.Vlans.SequenceEqual(next.Vlans)) yield return "VLAN configuration changed";
        if (!old.Watches.SequenceEqual(next.Watches)) yield return "Monitored paths changed";
    }
}
