internal sealed record Hop(Guid Device, string Name, string Via, string Decision);
internal sealed record Journey(bool Delivered, string Reason, List<Hop> Path);
internal sealed record Probe(bool Success, string Reason, Journey Forward, Journey? Reply, double LossPercent, int? RoundTripMs);

internal sealed class NetworkLab
{
    private readonly NetworkConfig net;
    private readonly Dictionary<Guid,Asset> devices;
    private readonly Dictionary<Guid,Port> ports;
    private readonly Dictionary<Guid,Wire> cables;
    private readonly ILookup<Guid,Port> interfaces;
    private readonly Dictionary<Guid,Prefix> connected;
    public NetworkLab(NetworkConfig config, Dictionary<Guid,Asset> inventory)
    {
        net = config;
        devices = inventory;
        ports = net.Ports.ToDictionary(p => p.Id);
        interfaces = net.Ports.ToLookup(p => p.Device);
        cables = [];
        foreach (var link in net.Links) { cables[link.A] = link; cables[link.B] = link; }
        connected = net.Ports.Where(p => p.Address != "").ToDictionary(p => p.Id,p => NetworkModel.SegmentOf(net,p));
    }
    private bool Powered(Port p) => p.Enabled && devices[p.Device].State != "Offline";
    private Port Peer(Wire w, Port p) => ports[w.A == p.Id ? w.B : w.A];
    public bool Operational(Port p) => Powered(p) && cables.TryGetValue(p.Id,out var w) && w.Up && Powered(Peer(w,p));

    // Carry one VLAN through eligible links and switch fabrics. Never bridge between router interfaces.
    private (Port? Target, List<Port> Transit) Resolve(Port output, string address)
    {
        int vlan = output.Vlans[0];
        var queue = new Queue<(Port Port,List<Port> Transit)>();
        var seen = new HashSet<Guid> { output.Id };
        queue.Enqueue((output,[]));
        while (queue.TryDequeue(out var item))
        {
            var p = item.Port;
            if (!Operational(p)) continue;
            var peer = Peer(cables[p.Id],p);
            if (p.Mode != peer.Mode || !peer.Vlans.Contains(vlan)) continue;
            if (peer.Address == address) return (peer,item.Transit);
            if (devices[peer.Device].Kind != "Switch") continue;
            foreach (var exit in interfaces[peer.Device])
                if (exit.Id != peer.Id && exit.Vlans.Contains(vlan) && seen.Add(exit.Id))
                    queue.Enqueue((exit,[..item.Transit,peer]));
        }
        return (null,[]);
    }
    private Journey Walk(Port start, string destination)
    {
        var target = Prefix.Ip(destination);
        var path = new List<Hop>();
        var seen = new HashSet<Guid>();
        var ingress = start;
        while (true)
        {
            var device = devices[ingress.Device];
            var local = interfaces[device.Id];
            void Step(string decision) => path.Add(new(device.Id,device.Name,ingress.Name,decision));
            Journey Stop(string reason) { Step(reason); return new(false,reason,path); }
            if (!Powered(ingress)) return Stop("Device or interface down");
            if (!seen.Add(device.Id)) return Stop("Routing loop");
            if (seen.Count > 32) return Stop("Hop limit exceeded");
            if (local.Any(p => p.Address == destination && Powered(p) && (p.Id == ingress.Id || Operational(p))))
            {
                Step("Local delivery");
                return new(true,"Delivered",path);
            }
            bool router = NetworkModel.Forwards(device);
            if (!router && device.Id != start.Device) return Stop("Next hop cannot forward");
            var usable = local.Where(p => connected.ContainsKey(p.Id) && Operational(p)).ToArray();
            var direct = usable.Where(p => connected[p.Id].Contains(target)).OrderByDescending(p => connected[p.Id].Length).ThenBy(p => p.Id).FirstOrDefault();
            var route = router ? net.Routes.Where(r => r.Device == device.Id && Prefix.Parse(r.Cidr).Contains(target))
                .OrderByDescending(r => Prefix.Parse(r.Cidr).Length).FirstOrDefault() : null;
            var output = direct;
            var next = destination;
            var decision = "Connected";
            if (route != null && (direct == null || Prefix.Parse(route.Cidr).Length > connected[direct.Id].Length))
            {
                next = route.NextHop;
                output = usable.Where(p => connected[p.Id].Contains(Prefix.Ip(next))).OrderByDescending(p => connected[p.Id].Length).FirstOrDefault();
                decision = $"Static {route.Cidr}";
            }
            else if (direct == null && !router && ingress.Gateway != "")
            {
                output = ingress;
                next = ingress.Gateway;
                decision = "Default gateway";
            }
            if (output == null) return Stop("No usable route");
            path.Add(new(device.Id,device.Name,output.Name,$"{decision} via {next}"));
            var (peer,switches) = Resolve(output,next);
            foreach (var sw in switches) path.Add(new(sw.Device,devices[sw.Device].Name,sw.Name,$"Bridge VLAN {output.Vlans[0]}"));
            if (peer == null) return new(false,"Next hop unreachable on this VLAN",path);
            ingress = peer;
        }
    }
    public Probe Test(Guid source, string destination)
    {
        if (!ports.TryGetValue(source,out var start) || start.Address == "") throw new ArgumentException("Select an addressed local source interface.");
        var forward = Walk(start,destination);
        Journey? reply = null;
        if (forward.Delivered)
        {
            var end = interfaces[forward.Path[^1].Device].First(p => p.Address == destination);
            reply = Walk(end,start.Address);
        }
        bool success = forward.Delivered && reply!.Delivered;
        var traversed = forward.Path.Concat(reply?.Path ?? []).Select(h => devices[h.Device]).ToArray();
        double delivery = traversed.Aggregate(1d,(rate,d) => rate * (1 - d.Loss / 100d));
        return new(success, !forward.Delivered ? forward.Reason : !reply!.Delivered ? "Return path: " + reply.Reason : "Echo reply",
            forward,reply, success ? Math.Round(100 * (1-delivery),2) : 100, success ? traversed.Sum(d => d.Latency) : null);
    }
    public List<string> Alerts()
    {
        var alerts = new List<string>();
        foreach (var p in net.Ports.Where(p => !p.Enabled)) alerts.Add($"{devices[p.Device].Name} / {p.Name}: administratively down");
        foreach (var w in net.Links)
        {
            var a = ports[w.A]; var b = ports[w.B];
            var label = $"{devices[a.Device].Name} {a.Name} — {devices[b.Device].Name} {b.Name}";
            if (!w.Up) alerts.Add(label + ": link failure");
            else if (a.Mode != b.Mode || !a.Vlans.Intersect(b.Vlans).Any()) alerts.Add(label + ": VLAN mismatch");
        }
        foreach (var watch in net.Watches)
        {
            var probe = Test(watch.Source,watch.Destination);
            if (!probe.Success) alerts.Add($"{devices[ports[watch.Source].Device].Name} → {watch.Destination}: {probe.Reason}");
        }
        return alerts;
    }
}
