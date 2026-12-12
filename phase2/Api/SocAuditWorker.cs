using CloudOps.Infrastructure;
using Microsoft.EntityFrameworkCore;

internal sealed class SocAuditWorker(IServiceScopeFactory scopes, ILogger<SocAuditWorker> log) : BackgroundService
{
    private (long Auth,long Operations)? processed;
    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try { await Sweep(stopping); }
            catch(OperationCanceledException) when(stopping.IsCancellationRequested){return;}
            catch(Exception ex){log.LogWarning("SOC audit synchronization deferred. Failure type {Type}",ex.GetType().Name);}
        } while(await timer.WaitForNextTickAsync(stopping));
    }
    private async Task Sweep(CancellationToken ct)
    {
        using var scope=scopes.CreateScope();
        var db=scope.ServiceProvider.GetRequiredService<FoundationDb>();
        var latest=(await db.AuthenticationEvents.MaxAsync(e=>(long?)e.Id,ct)??0,
            await db.Set<OperationEvent>().MaxAsync(e=>(long?)e.Id,ct)??0);
        if(processed==latest)return;
        var tenants=await db.Organizations.Where(o=>o.Active).Select(o=>o.Id).ToListAsync(ct);
        foreach(var tenant in tenants)
        {
            // A fresh scope per tenant prevents EF from reusing an earlier snapshot after acquiring the tenant lock.
            using var tenantScope=scopes.CreateScope();
            var tenantDb=tenantScope.ServiceProvider.GetRequiredService<FoundationDb>();
            await using var tx=await tenantDb.Database.BeginTransactionAsync(ct);
            var soc=await SocWorkspace.Open(tenantDb,tenant);
            await soc.Save(false);
            await tx.CommitAsync(ct);
        }
        processed=latest;
    }
}
