using System.Globalization;
using System.Text.Json;
using CloudOps.Infrastructure;
using Microsoft.EntityFrameworkCore;

internal sealed class NetworkRecord
{
    public Guid TenantId { get; set; }
    public Guid Revision { get; set; }
    public string Configuration { get; set; } = "{}";
    public NetworkConfig Read() => JsonSerializer.Deserialize<NetworkConfig>(Configuration)!;
}

internal sealed record Vlan(int Number, string Name);
internal sealed record Segment(int Vlan, string Cidr);
internal sealed record Port(Guid Id, Guid Device, string Name, string Mode, int[] Vlans, bool Enabled, string Address, string Gateway);
internal sealed record Wire(Guid A, Guid B, bool Up);
internal sealed record Route(Guid Device, string Cidr, string NextHop);
internal sealed record Watch(Guid Source, string Destination);
internal sealed record NetworkConfig(Vlan[] Vlans, Segment[] Subnets, Port[] Ports, Wire[] Links, Route[] Routes, Watch[] Watches)
{
    public static NetworkConfig Empty => new([], [], [], [], [], []);
}

internal readonly record struct Prefix(uint Network, int Length)
{
    private uint Mask => Length == 0 ? 0 : uint.MaxValue << (32 - Length);
    public uint Broadcast => Network | ~Mask;
    public bool Contains(uint ip) => (ip & Mask) == Network;
    public bool Usable(uint ip) => Contains(ip) && (Length >= 31 || (ip != Network && ip != Broadcast));
    public static uint Ip(string value)
    {
        var parts = value?.Split('.');
        if (parts?.Length != 4) throw new ArgumentException("Enter four decimal IPv4 octets.");
        uint result = 0;
        foreach (var part in parts)
        {
            if (!byte.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var octet) || octet.ToString() != part)
                throw new ArgumentException("Enter four decimal IPv4 octets without leading zeroes.");
            result = result << 8 | octet;
        }
        return result;
    }
    public static Prefix Parse(string cidr)
    {
        var parts = cidr?.Split('/');
        if (parts?.Length != 2 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var length) || length > 32)
            throw new ArgumentException("Use an IPv4 CIDR prefix between /0 and /32.");
        var result = new Prefix(Ip(parts[0]), length);
        if (!result.Contains(result.Network)) throw new ArgumentException("CIDR must start at its network address.");
        return result;
    }
    public static string Format(uint ip) => $"{ip >> 24}.{ip >> 16 & 255}.{ip >> 8 & 255}.{ip & 255}";
    public object Range() => new { network = Format(Network), broadcast = Format(Broadcast),
        first = Format(Length >= 31 ? Network : Network + 1), last = Format(Length >= 31 ? Broadcast : Broadcast - 1) };
}

internal static class NetworkModel
{
    public static bool Forwards(Asset device) => device.Kind is "Router" or "Firewall";
    public static Prefix SegmentOf(NetworkConfig net, Port p) =>
        net.Subnets.Where(s => s.Vlan == p.Vlans[0]).Select(s => Prefix.Parse(s.Cidr)).Single(s => s.Usable(Prefix.Ip(p.Address)));

    public static void Validate(NetworkConfig n, Dictionary<Guid,Asset> devices)
    {
        static void Require(bool ok, string message) { if (!ok) throw new ArgumentException(message); }
        static bool Named(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 64;
        if (n is null || n.Vlans is not {Length: <=128} || n.Subnets is not {Length: <=256} ||
            n.Ports is not {Length: <=512} || n.Links is not {Length: <=256} || n.Routes is not {Length: <=512} ||
            n.Watches is not {Length: <=16}) throw new ArgumentException("Invalid network collections or lab capacity exceeded.");
        var vlans = new HashSet<int>();
        foreach (var v in n.Vlans)
            Require(v != null && v.Number is >=1 and <=4094 && Named(v.Name) && vlans.Add(v.Number), "Use a unique VLAN ID from 1 to 4094 and a name.");
        var subnets = new List<(int Vlan,Prefix Range)>();
        foreach (var s in n.Subnets)
        {
            Require(s != null && vlans.Contains(s.Vlan), "Select an existing VLAN for the subnet.");
            var range = Prefix.Parse(s!.Cidr);
            Require(!subnets.Any(other => other.Vlan == s.Vlan && (range.Contains(other.Range.Network) || other.Range.Contains(range.Network))), "Subnets overlap within this VLAN.");
            subnets.Add((s.Vlan,range));
        }
        var ports = new Dictionary<Guid,Port>();
        var addresses = new HashSet<(int,string)>();
        var names = new HashSet<(Guid,string)>();
        foreach (var p in n.Ports)
        {
            Require(p != null && p.Id != Guid.Empty && ports.TryAdd(p.Id,p) && devices.ContainsKey(p.Device), "Select a local device and a unique interface ID.");
            Require(Named(p!.Name) && names.Add((p.Device,p.Name.Trim().ToUpperInvariant())), "Interface names must be unique on a device.");
            Require(p.Vlans is {Length: >0 and <=128} && p.Vlans.All(vlans.Contains) && p.Vlans.Distinct().Count() == p.Vlans.Length,
                "Select valid, distinct VLANs.");
            Require(p.Mode == "access" && p.Vlans.Length == 1 || p.Mode == "trunk" && devices[p.Device].Kind == "Switch", "Access ports require one VLAN. Only switch ports support trunks.");
            Require(p.Address != null && p.Gateway != null, "Use empty strings for unassigned addresses.");
            if (p.Address == "") { Require(p.Gateway == "", "An unnumbered port cannot have a gateway."); continue; }
            Require(p.Mode == "access" && devices[p.Device].Kind != "Switch", "Address an access interface on a layer-three device or endpoint.");
            var ip = Prefix.Ip(p.Address!);
            var segment = subnets.Where(s => s.Vlan == p.Vlans[0] && s.Range.Usable(ip)).ToList();
            Require(segment.Count == 1 && addresses.Add((p.Vlans[0],p.Address!)), "Address must be usable and unique in this VLAN.");
            if (p.Gateway != "") Require(!Forwards(devices[p.Device]) && p.Gateway != p.Address && segment[0].Range.Usable(Prefix.Ip(p.Gateway!)), "Endpoint gateways must be another usable address on the same subnet.");
        }
        var used = new HashSet<Guid>();
        foreach (var w in n.Links)
            Require(w != null && ports.TryGetValue(w.A,out var a) && ports.TryGetValue(w.B,out var b) && a.Device != b.Device && used.Add(w.A) && used.Add(w.B), "Cable two free ports on different devices.");
        var prefixes = new HashSet<(Guid,Prefix)>();
        foreach (var r in n.Routes)
        {
            Require(r != null && devices.TryGetValue(r.Device,out var d) && Forwards(d), "Static routes require a local router or firewall.");
            var prefix = Prefix.Parse(r!.Cidr);
            var hop = Prefix.Ip(r.NextHop);
            Require(prefixes.Add((r.Device,prefix)) && n.Ports.Any(p => p.Device == r.Device && p.Address != "" && p.Address != r.NextHop && SegmentOf(n,p).Usable(hop)),
                "Use a unique route prefix and an on-link next hop.");
        }
        foreach (var watch in n.Watches)
        {
            Require(watch != null && ports.TryGetValue(watch.Source,out var p) && p.Address != "", "A monitored path needs an addressed source interface.");
            Prefix.Ip(watch!.Destination);
        }
    }
}
