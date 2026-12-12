using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;

internal sealed record Sample(string EventId, DateTimeOffset At, string Category, string Source, string Severity, string? Subject, Guid? AssetId, string? SourceIp, string? DestinationIp);
internal static class SocIntake
{
    public static readonly string[] Scenarios = ["Repeated failed sign-ins","Suspicious account activity","Network reconnaissance","Endpoint malware signal","Unauthorized resource access"];
    internal static readonly Dictionary<string,string> Descriptions = new() {
        ["AuthFailure"]="Sign-in rejected.",["AuthSuccess"]="Sign-in accepted.",["Lockout"]="Sign-in rejected for a locked account.",
        ["NetworkObservation"]="Network destination observed.",["MalwareSignal"]="Endpoint protection reported a malware signal.",
        ["AccessDenied"]="Resource operation denied.",["InfrastructureChange"]="Security-relevant infrastructure configuration changed.",
        ["OperationsActivity"]="Infrastructure activity recorded."
    };
    public static List<Sample> Scenario(string name, Guid? asset, DateTimeOffset now)
    {
        var index = Array.IndexOf(Scenarios,name);
        if (index<0) throw new ArgumentException("Unknown scenario.");
        string[] categories=["AuthFailure","AuthSuccess","NetworkObservation","MalwareSignal","AccessDenied"];
        int[] counts=[3,2,3,1,1];
        return Enumerable.Range(1,counts[index]).Select(i=>new Sample(Guid.NewGuid().ToString("N"),now,categories[index],"Scenario",
            Detection.Defaults.Single(r=>r.Category==categories[index]).Severity,"lab-user",asset,
            index==1?$"192.0.2.{i}":"192.0.2.10",index==2?$"198.51.100.{i}":null)).ToList();
    }
    private static readonly string[] Fields = ["eventId","timestamp","source","category","severity","user","assetId","sourceIp","destinationIp"];
    private static string? Ip(string? text)
    {
        if(string.IsNullOrEmpty(text))return null;
        if(!IPAddress.TryParse(text,out var ip) || (ip.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork && ip.ToString()!=text))
            throw new ArgumentException("Invalid IP address.");
        return ip.ToString();
    }
    public static List<Sample> Parse(string format,string content, DateTimeOffset now)
    {
        if(string.IsNullOrWhiteSpace(content)||content.Length>100_000) throw new ArgumentException("Use a sample of at most 100,000 characters.");
        var rows=new List<Dictionary<string,string>>();
        if(format=="JSON")
        {
            using var document=JsonDocument.Parse(content,new JsonDocumentOptions{MaxDepth=4});
            if(document.RootElement.ValueKind!=JsonValueKind.Array) throw new ArgumentException("Use a JSON array.");
            foreach(var item in document.RootElement.EnumerateArray())
            {
                if(item.ValueKind!=JsonValueKind.Object)throw new ArgumentException("Each sample must be an object.");
                var row=new Dictionary<string,string>();
                foreach(var field in item.EnumerateObject())
                    if(field.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null) || !row.TryAdd(field.Name,field.Value.GetString()??""))
                        throw new ArgumentException("Use unique fields and string values.");
                rows.Add(row);
            }
        }
        else if(format=="CSV")
        {
            using var parser=new TextFieldParser(new StringReader(content)){HasFieldsEnclosedInQuotes=true,TrimWhiteSpace=true};
            parser.SetDelimiters(",");
            var header=parser.ReadFields();
            if(header==null || header.Distinct().Count()!=header.Length)throw new ArgumentException("Invalid CSV header.");
            while(!parser.EndOfData)
            {
                var values=parser.ReadFields();
                if(values?.Length!=header.Length)throw new ArgumentException("CSV field count mismatch.");
                rows.Add(header.Zip(values).ToDictionary(pair=>pair.First,pair=>pair.Second));
            }
        }
        else throw new ArgumentException("Choose JSON or CSV.");
        if(rows.Count is <1 or >200)throw new ArgumentException("Import 1 to 200 sample events.");
        return rows.Select(row=>{
            if(row.Keys.Except(Fields).Any())throw new ArgumentException("Unsupported sample field. Import normalized sample columns only.");
            string Field(string key)=>row.GetValueOrDefault(key)??"";
            var id=Field("eventId");
            if(id.Length is <1 or >80 || !id.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.'))throw new ArgumentException("Invalid source event identifier.");
            if(!DateTimeOffset.TryParse(Field("timestamp"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var at) || at>now || at.Year<2000)
                throw new ArgumentException("Use an event timestamp between 2000 and the present.");
            if(!Descriptions.ContainsKey(Field("category"))||!Detection.Severities.Contains(Field("severity"))||Field("source") is not ("Windows" or "Sysmon" or "Wazuh" or "Sample"))
                throw new ArgumentException("Unknown sample source, category or severity.");
            Guid? asset=null;
            if(Field("assetId")!=""){if(!Guid.TryParse(Field("assetId"),out var value))throw new ArgumentException("Invalid asset reference.");asset=value;}
            return new Sample(id,at.ToUniversalTime(),Field("category"),Field("source"),Field("severity"),Field("user")==""?null:Field("user"),asset,Ip(Field("sourceIp")),Ip(Field("destinationIp")));
        }).ToList();
    }
}
