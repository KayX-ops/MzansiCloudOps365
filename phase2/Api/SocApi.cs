using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using CloudOps.Infrastructure;
using Microsoft.VisualBasic.FileIO;

internal sealed class SocEndpoint { }
internal static class SocApi
{
    internal sealed record Import(string Format,string Content);
    internal sealed record Scenario(string Name,Guid? AssetId);
    internal sealed record Policy(string Category,string Severity,int Threshold,int Minutes);
    internal sealed record CreateCase(Guid AlertId,string Classification,string? Assignee);
    internal sealed record UpdateCase(Guid Revision,string Status,string Severity,string Classification,string? Assignee,string? Note,Guid? Evidence);
    private static SocWorkspace Lab(HttpContext c)=>(SocWorkspace)c.Items[typeof(SocWorkspace)]!;
    private static string Actor(HttpContext c)=>c.User.Identity!.Name!;
    public static void Map(RouteGroupBuilder operations)
    {
        var soc=operations.MapGroup("/soc").WithMetadata(new SocEndpoint(),new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(256_000));
        soc.AddEndpointFilter(async (ctx,next)=>{
            var c=ctx.HttpContext;
            var tenant=Guid.Parse((string)c.Request.RouteValues["tenantId"]!);
            var lab=await SocWorkspace.Open(c.RequestServices.GetRequiredService<FoundationDb>(),tenant);
            c.Items[typeof(SocWorkspace)]=lab;
            try{
                var result=await next(ctx);
                if(result is not IStatusCodeHttpResult {StatusCode: >=400})await lab.Save(HttpMethods.IsPost(c.Request.Method));
                return result;
            }catch(ArgumentException e){return Results.BadRequest(new {error=e.Message});}
            catch(JsonException){return Results.BadRequest(new {error="Malformed sample JSON."});}
            catch(MalformedLineException){return Results.BadRequest(new {error="Malformed sample CSV."});}
        });
        soc.MapGet("",(HttpContext c)=>{
            var w=Lab(c);var state=w.State;
            return Results.Ok(new {metrics=Detection.Metrics(state,w.Events,DateTimeOffset.UtcNow),
                events=Recent(w).Take(50),alerts=state.Alerts.OrderByDescending(a=>a.Detected),
                incidents=state.Incidents.OrderByDescending(i=>i.Created),rules=state.Rules,
                members=w.Members.Keys.Order(),scenarios=SocIntake.Scenarios,classes=Detection.Classes});
        });
        soc.MapGet("/events",(HttpContext c,int? skip)=>Results.Ok(Recent(Lab(c)).Skip(Math.Max(0,skip??0)).Take(50)));
        soc.MapGet("/events/{id:guid}",(HttpContext c,Guid id)=>Lab(c).Events.Find(e=>e.Id==id) is {} e?Results.Ok(e):Results.NotFound());
        soc.MapPost("/import",(HttpContext c,Import input)=>{
            var rows=SocIntake.Parse(input.Format,input.Content,DateTimeOffset.UtcNow);
            return Results.Ok(new {accepted=Lab(c).Ingest(rows,"Imported sample")});
        });
        soc.MapPost("/scenarios",(HttpContext c,Scenario input)=>{
            var rows=SocIntake.Scenario(input.Name,input.AssetId,DateTimeOffset.UtcNow);
            return Results.Ok(new {accepted=Lab(c).Ingest(rows,"Simulation")});
        });
        soc.MapPost("/rules",(HttpContext c,Policy input)=>{
            var rules=Lab(c).State.Rules;int index=rules.FindIndex(r=>r.Category==input.Category);
            int minimum=input.Category is "AuthSuccess" or "NetworkObservation"?2:1;
            if(index<0||!Detection.Severities.Contains(input.Severity)||input.Threshold<minimum||input.Threshold>100||input.Minutes is <1 or >1440)
                throw new ArgumentException("Choose a valid rule, severity, threshold and a 1–1440 minute window.");
            rules[index]=rules[index] with {Severity=input.Severity,Threshold=input.Threshold,Minutes=input.Minutes};
            return Results.Ok(rules[index]);
        });
        soc.MapPost("/incidents",(HttpContext c,CreateCase input)=>{
            var w=Lab(c);var alert=w.State.Alerts.Find(a=>a.Id==input.AlertId);
            if(alert==null)return Results.NotFound();
            var existing=w.State.Incidents.Find(i=>i.AlertId==input.AlertId);
            if(existing!=null)return Results.Ok(existing);
            CheckOwner(w,input.Assignee,input.Classification);
            var now=DateTimeOffset.UtcNow;
            var item=new SocIncident {AlertId=alert.Id,Severity=alert.Severity,Classification=input.Classification,
                Created=now,Assignee=input.Assignee,Timeline=[new(now,Actor(c),"Opened",null,null)]};
            w.State.Incidents.Add(item);
            return Results.Ok(item);
        });
        soc.MapPost("/incidents/{id:guid}",(HttpContext c,Guid id,UpdateCase input)=>{
            var w=Lab(c);var item=w.State.Incidents.Find(i=>i.Id==id);
            if(item==null)return Results.NotFound();
            if(item.Revision!=input.Revision)return Results.Conflict();
            CheckOwner(w,input.Assignee,input.Classification);
            if(!Detection.Severities.Contains(input.Severity))throw new ArgumentException("Unknown severity.");
            var note=input.Note?.Trim();
            if(note?.Length>800 || note!=null && (note.Any(char.IsControl)||Regex.IsMatch(note,@"(?i)(password|bearer\s|cookie|api[_ -]?key|secret|token\s*[:=]|eyJ[A-Za-z0-9_-]{10,}|[A-Fa-f0-9]{32,}|[A-Za-z0-9+/=_-]{40,})")))
                throw new ArgumentException("Use a brief plain-text investigation note without credentials or tokens.");
            if(input.Evidence!=null && !w.Events.Any(e=>e.Id==input.Evidence))throw new ArgumentException("Select local event evidence.");
            var now=DateTimeOffset.UtcNow;
            void Log(string action)=>item.Timeline.Add(new(now,Actor(c),action,null,null));
            if(item.Status!=input.Status){
                bool valid=(item.Status,input.Status) is ("Open","Investigating") or ("Investigating","Contained") or ("Investigating","Resolved") or ("Contained","Resolved");
                if(!valid)throw new ArgumentException("Invalid incident status transition.");
                item.Status=input.Status;Log("Status: "+input.Status);
                if(input.Status=="Investigating")item.Acknowledged=now;
                if(input.Status=="Resolved")item.Resolved=now;
            }
            if(item.Assignee!=input.Assignee){item.Assignee=input.Assignee;Log("Assigned: "+(input.Assignee??"Unassigned"));}
            if(item.Severity!=input.Severity){item.Severity=input.Severity;Log("Severity: "+input.Severity);}
            if(item.Classification!=input.Classification){item.Classification=input.Classification;Log("Classification: "+input.Classification);}
            if(!string.IsNullOrEmpty(note)||input.Evidence!=null)item.Timeline.Add(new(now,Actor(c),"Investigation",note,input.Evidence));
            item.Revision=Guid.NewGuid();
            return Results.Ok(item);
        });
    }
    private static IOrderedEnumerable<SecurityEvent> Recent(SocWorkspace w)=>w.Events.OrderByDescending(e=>e.At).ThenBy(e=>e.Id);
    private static void CheckOwner(SocWorkspace w,string? member,string classification)
    {
        if(!Detection.Classes.Contains(classification)||member!=null&&!w.Members.ContainsKey(member))throw new ArgumentException("Select a local assignee and classification.");
    }
}
