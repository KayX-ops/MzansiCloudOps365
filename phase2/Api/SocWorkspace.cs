using CloudOps.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

internal sealed class SocWorkspace(FoundationDb db, Guid tenant, SocRecord record, SocState state, List<SecurityEvent> events, Dictionary<string,Guid> members, List<Asset> inventory)
{
    public SocState State => state;
    public List<SecurityEvent> Events => events;
    public Dictionary<string,Guid> Members => members;
    public List<Asset> Inventory => inventory;
    private bool dirty;
    public static async Task<SocWorkspace> Open(FoundationDb db, Guid tenant)
    {
        string resource="MzansiSoc/"+tenant;
        await db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @rc int; EXEC @rc=sp_getapplock @Resource={resource},@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000; IF @rc<0 THROW 51001,'SOC busy.',1;");
        var row=await db.Set<SocRecord>().FindAsync(tenant);
        if(row==null){row=new SocRecord{TenantId=tenant};db.Add(row);}
        var members=await (from m in db.Memberships join u in db.Users on m.UserId equals u.Id where m.TenantId==tenant select new {u.UserName,u.Id}).ToDictionaryAsync(u=>u.UserName!,u=>u.Id);
        var lab=new SocWorkspace(db,tenant,row,JsonSerializer.Deserialize<SocState>(row.Data)!,
            await db.Set<SecurityEvent>().AsNoTracking().Where(e=>e.TenantId==tenant).ToListAsync(),members,
            await db.Set<Asset>().AsNoTracking().Where(a=>a.TenantId==tenant).ToListAsync());
        await lab.SyncAudits();
        return lab;
    }
    private async Task SyncAudits()
    {
        var incoming=new List<SecurityEvent>();
        // Legacy audits lack tenant IDs. Attribute only the six known seed names in their original, sole membership.
        var city=tenant.ToString() switch {
            "10000000-0000-4000-8000-000000000001"=>"jhb","10000000-0000-4000-8000-000000000002"=>"pta",
            "10000000-0000-4000-8000-000000000003"=>"cpt",_=>"" };
        var known=members.Where(m=>m.Key==city+".admin"||m.Key==city+".viewer").Select(m=>m.Value).ToArray();
        var legacy=await db.Memberships.Where(m=>known.Contains(m.UserId)).GroupBy(m=>m.UserId).Where(g=>g.Count()==1).Select(g=>g.Key).ToListAsync();
        var auth=await db.AuthenticationEvents.AsNoTracking().Where(e=>e.Id>state.AuthCursor &&
            (EF.Property<Guid?>(e,"SocTenantId")==tenant || (EF.Property<bool?>(e,"SocAttributed")==null && legacy.Contains(e.UserId!.Value))))
            .OrderBy(e=>e.Id).Select(e=>new {e.Id,e.OccurredAt,e.UserId,e.Outcome,Ip=EF.Property<string?>(e,"SocPeerIp")}).ToListAsync();
        var names=members.ToDictionary(m=>m.Value,m=>m.Key);
        foreach(var a in auth)
        {
            string category=a.Outcome switch {"Succeeded"=>"AuthSuccess","LockedOut"=>"Lockout",_=>"AuthFailure"};
            incoming.Add(Make(new(a.Id.ToString(),a.OccurredAt,category,"Identity",category=="Lockout"?"High":category=="AuthFailure"?"Medium":"Low",
                names.GetValueOrDefault(a.UserId!.Value),null,a.Ip,null),"Application audit"));
            state.AuthCursor=a.Id;
        }
        var activity=await db.Set<OperationEvent>().AsNoTracking().Where(e=>e.TenantId==tenant && e.Id>state.OperationsCursor).OrderBy(e=>e.Id).ToListAsync();
        foreach(var op in activity)
        {
            var category=op.Action=="Access denied"?"AccessDenied":
                op.Action is "Routing table changed" or "VLAN configuration changed" or "Subnet plan changed" or "Link removed" or "Removed" ||
                op.Action.EndsWith(": interface shutdown",StringComparison.Ordinal) || op.Action.EndsWith(": VLAN membership changed",StringComparison.Ordinal)
                ?"InfrastructureChange":"OperationsActivity";
            var e=Make(new(op.Id.ToString(),op.At,category,"Operations",category=="AccessDenied"?"High":"Low",members.ContainsKey(op.Actor)?op.Actor:null,op.AssetId,null,null),"Application audit");
            // Map controlled operation types. Never copy arbitrary asset names or raw messages into security descriptions.
            if(op.Action is "Routing table changed" or "VLAN configuration changed" or "Subnet plan changed" or "Link removed" or "Removed" or "Registered" or "Link failure" or "Link recovered")
                e.Description=op.Action+".";
            incoming.Add(e);
            state.OperationsCursor=op.Id;
        }
        Append(incoming);
    }
    private SecurityEvent Make(Sample s,string origin)=>new() {TenantId=tenant,At=s.At,Origin=origin,Source=s.Source,EventId=s.EventId,
        Category=s.Category,Severity=s.Severity,Description=SocIntake.Descriptions[s.Category],Subject=s.Subject,AssetId=s.AssetId,SourceIp=s.SourceIp,DestinationIp=s.DestinationIp};
    public int Ingest(List<Sample> rows,string origin)
    {
        var known=events.Where(e=>e.Origin==origin).ToDictionary(e=>(e.Source,e.EventId.ToUpperInvariant()));
        var incoming=new List<SecurityEvent>();
        foreach(var row in rows)
        {
            if(row.Subject!=null && row.Subject!="lab-user" && !members.ContainsKey(row.Subject))throw new ArgumentException("Use a local member or lab-user.");
            if(row.AssetId!=null && !inventory.Any(a=>a.Id==row.AssetId))throw new ArgumentException("Select a local asset.");
            var key=(row.Source,row.EventId.ToUpperInvariant());
            if(known.TryGetValue(key,out var previous))
            {
                if(previous.At!=row.At||previous.Category!=row.Category||previous.AssetId!=row.AssetId||previous.Subject!=row.Subject||
                    previous.Severity!=row.Severity||previous.SourceIp!=row.SourceIp||previous.DestinationIp!=row.DestinationIp)
                    throw new ArgumentException("Source event ID already identifies different evidence.");
                continue;
            }
            var e=Make(row,origin);known.Add(key,e);incoming.Add(e);
        }
        Append(incoming);
        return incoming.Count;
    }
    private void Append(List<SecurityEvent> incoming)
    {
        if(incoming.Count==0)return;
        Detection.Evaluate(state,events,incoming,DateTimeOffset.UtcNow);
        db.AddRange(incoming);
        events.AddRange(incoming);
        dirty=true;
    }
    public async Task Save(bool changed)
    {
        if(dirty||changed)record.Data=JsonSerializer.Serialize(state);
        await db.SaveChangesAsync();
    }
}
