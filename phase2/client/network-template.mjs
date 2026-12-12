// Build configuration for existing inventory IDs. Creating the lab never provisions devices.
export function routedLab(assets) {
  const byKind = kind => assets.find(a => a.kind === kind)?.id;
  const [host, sw, router, firewall, remote] = ["Physical server","Switch","Router","Firewall","Virtual machine"].map(byKind);
  if (![host,sw,router,firewall,remote].every(Boolean)) throw Error("The example needs a physical server, switch, router, firewall and virtual machine in inventory.");
  function port(device,name,vlan,address="",gateway="") {
    return {id:crypto.randomUUID(),device,name,mode:"access",vlans:[vlan],enabled:true,address,gateway};
  }
  const ports = [port(host,"eth0",10,"10.10.0.10","10.10.0.1"),port(sw,"Gi0/1",10),port(sw,"Gi0/2",10),
    port(router,"LAN",10,"10.10.0.1"),port(router,"WAN",20,"192.0.2.1"),port(firewall,"WAN",20,"192.0.2.2"),
    port(firewall,"LAN",30,"10.30.0.1"),port(remote,"eth0",30,"10.30.0.10","10.30.0.1")];
  return {vlans:[{number:10,name:"Campus"},{number:20,name:"Transit"},{number:30,name:"Branch"}],
    subnets:[{vlan:10,cidr:"10.10.0.0/24"},{vlan:20,cidr:"192.0.2.0/30"},{vlan:30,cidr:"10.30.0.0/24"}],
    ports,links:[[0,1],[2,3],[4,5],[6,7]].map(([a,b])=>({a:ports[a].id,b:ports[b].id,up:true})),
    routes:[{device:router,cidr:"10.30.0.0/24",nextHop:"192.0.2.2"},{device:firewall,cidr:"0.0.0.0/0",nextHop:"192.0.2.1"}],
    watches:[{source:ports[0].id,destination:"10.30.0.10"}]};
}
