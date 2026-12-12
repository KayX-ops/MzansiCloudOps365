internal static class Detection
{
    public static readonly string[] Severities = ["Critical","High","Medium","Low"];
    public static readonly string[] Classes = ["Identity","Network","Endpoint","Access","Configuration","Other"];
    public static readonly Rule[] Defaults =
    [
        new("AuthFailure","Repeated failed sign-ins","High",3,10,"T1110"),
        new("Lockout","Account locked","High",1,15,null),
        new("AuthSuccess","Sign-ins from distinct addresses","Medium",2,15,null),
        new("NetworkObservation","Multiple observed destinations","Medium",3,10,"T1046"),
        new("AccessDenied","Unauthorized resource access","High",1,10,null),
        new("InfrastructureChange","Security-related infrastructure change","Low",1,10,null),
        new("MalwareSignal","Endpoint malware signal","Critical",1,15,null)
    ];
    private static string? Entity(SecurityEvent e) => e.Category switch
    {
        "NetworkObservation" => e.SourceIp,
        "InfrastructureChange" or "MalwareSignal" => e.AssetId?.ToString() ?? e.Subject,
        _ => e.Subject ?? e.SourceIp
    };
    // Suppression uses UTC event-time windows. Data from different provenances never corroborate each other.
    public static void Evaluate(SocState state, IEnumerable<SecurityEvent> history, List<SecurityEvent> incoming, DateTimeOffset now)
    {
        var rules = state.Rules.ToDictionary(r => r.Category);
        string? Key(SecurityEvent e)
        {
            if (!rules.TryGetValue(e.Category,out var rule) || Entity(e) is not {} entity) return null;
            var bucket = e.At.ToUnixTimeSeconds() / (60L * rule.Minutes);
            return $"{e.Origin}/{e.Category}/{entity.ToUpperInvariant()}/{rule.Minutes}/{bucket}";
        }
        var touched = incoming.Select(Key).OfType<string>().ToHashSet();
        var alerts = state.Alerts.ToDictionary(a => a.Key);
        foreach (var group in history.Concat(incoming).GroupBy(Key).Where(g => g.Key != null && touched.Contains(g.Key)))
        {
            var events = group.OrderBy(e => e.At).ThenBy(e => e.Id).ToArray();
            var rule = rules[events[0].Category];
            int signals = rule.Category switch
            {
                "AuthSuccess" => events.Select(e => e.SourceIp).OfType<string>().Distinct().Count(),
                "NetworkObservation" => events.Select(e => e.DestinationIp).OfType<string>().Distinct().Count(),
                _ => events.Length
            };
            if (signals < rule.Threshold) continue;
            if (!alerts.TryGetValue(group.Key!,out var alert))
            {
                alert = new SocAlert { Key=group.Key!,Title=rule.Title,Severity=rule.Severity,Technique=rule.Technique,Detected=now };
                state.Alerts.Add(alert);
            }
            alert.FirstEvent = events[0].At;
            alert.Evidence = events.Select(e => e.Id).ToList();
        }
    }
    public static object Metrics(SocState state, List<SecurityEvent> events, DateTimeOffset now)
    {
        var incidents = state.Incidents;
        var alerts = state.Alerts.ToDictionary(a => a.Id);
        static double? Mean(IEnumerable<TimeSpan> intervals) => intervals.Select(t => (double?)t.TotalSeconds).Average();
        var resolved = incidents.Where(i => i.Resolved.HasValue).ToArray();
        var evidence = state.Alerts.SelectMany(a => a.Evidence).ToHashSet();
        return new {
            totalEvents=events.Count, activeAlerts=alerts.Count-resolved.Length,
            auditEvents=events.Count(e => e.Origin=="Application audit"),
            failedSignIns=events.Count(e => e.Category is "AuthFailure" or "Lockout"),
            severity=Severities.ToDictionary(s => s,s => incidents.Count(i => i.Severity==s)),
            status=new[]{"Open","Investigating","Contained","Resolved"}.ToDictionary(s => s,s => incidents.Count(i => i.Status==s)),
            assets=events.Where(e => evidence.Contains(e.Id) && e.AssetId.HasValue).Select(e => e.AssetId!.Value).Distinct(),
            mttdSeconds=Mean(alerts.Values.Select(a => a.Detected-a.FirstEvent)),
            mttaSeconds=Mean(incidents.Where(i => i.Acknowledged.HasValue).Select(i => i.Acknowledged!.Value-alerts[i.AlertId].Detected)),
            mttrSeconds=Mean(resolved.Select(i => i.Resolved!.Value-alerts[i.AlertId].Detected)),
            trend=Enumerable.Range(-6,7).Select(offset => {var day=now.UtcDateTime.Date.AddDays(offset);return new {
                day=day.ToString("yyyy-MM-dd"), opened=incidents.Count(i => i.Created.UtcDateTime.Date==day),
                investigating=incidents.Count(i => i.Acknowledged?.UtcDateTime.Date==day),
                contained=incidents.Count(i => i.Timeline.Any(t => t.Action=="Status: Contained" && t.At.UtcDateTime.Date==day)),
                resolved=resolved.Count(i => i.Resolved!.Value.UtcDateTime.Date==day) }; })
        };
    }
}
