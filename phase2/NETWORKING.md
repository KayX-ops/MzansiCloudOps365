# Phase 3 networking walkthrough

Start the existing development application from the repository root.

```powershell
& .\phase2\Start-Development.ps1 -Review
```

Open https://localhost:7443 and sign in as `jhb.admin` with the synthetic password copied by the review switch. The existing `-CopyPasswordFor pta.admin` and `-CopyPasswordFor cpt.admin` options select the other administrators. Each organization has its own network.

## Follow an echo request

1. Open **Network → Build example network** in an empty workspace. This connects five existing inventory assets. It creates interfaces and links and leaves all device records intact. You can also start with **Address plan** and build your own network.
2. Select a device on the diagram or in **Inspect device**. **Interfaces** shows its port mode, VLAN membership, admin state and carrier state. Add a new endpoint from **Inventory**. A device may be removed from inventory after detaching its interfaces.
3. In **Address plan**, inspect the transit segment `192.0.2.0/30`. The router uses `.1`, the firewall uses `.2`, and the broadcast is `.3`. Access ports carry one VLAN. Two trunk ports carry the intersection of their allowed VLAN lists. A layer-two switch forwards within that VLAN.
4. In **Diagnostics**, run **Ping**, then **Traceroute**, with the example source and destination. The campus server sends its off-subnet request to its gateway. The router selects `10.30.0.0/24 via 192.0.2.2`. The firewall delivers it on its branch LAN. The reply follows the firewall's default route. The diagram highlights the forward path, including the switch. Traceroute lists the forwarding devices and endpoints.
5. In **Links**, fail the transit link and rerun the probe. The unreachable monitored path and failed link appear under **Overview → Active alerts**. Recover the link and repeat the probe. The alerts clear and activity preserves both edits.
6. Try changing a switch access VLAN, shutting an interface, setting an endpoint to an unused on-subnet gateway, or removing a static route. Restore the previous value after the observation. In **Simulation**, apply latency, packet loss or an outage to a transit device and inspect its effect on the probe.
7. To observe longest-prefix matching and a loop, add a firewall route for `10.30.0.10/32 via 192.0.2.1`. This more-specific route sends the packet back to the campus router. Diagnostics reports the repeated device. Remove the /32 to restore delivery.

## Source and persistence

| File | Responsibility |
|---|---|
| `Api/NetworkModel.cs` | Validates strict dotted-decimal IPv4, canonical prefixes, host ranges, tenant-local device references, VLAN-scoped addresses, port capacity and on-link next hops. /31 permits both point-to-point addresses. /32 identifies one host. |
| `Api/NetworkLab.cs` | Resolves next hops across same-VLAN cables and switches, selects connected and static routes by longest prefix, and computes the forward and reply paths independently. Equal-length connected routes take precedence over static routes. |
| `Api/NetworkApi.cs` | Loads tenant inventory and exposes topology reads, validated configuration saves and read-only probes inside the existing membership/role transaction. Each save checks a revision and appends operational activity. |
| `Api/Store.cs` | Adds one tenant-keyed network configuration table to the development catalog inside a transaction. Each row contains one revision and the small lab's configuration. Devices continue to live in the existing Asset table. |
| `client/Network.jsx` | Renders selectable inventory nodes, link and path overlays, interface and addressing editors, routing tables and diagnostics. |
| `client/network-template.mjs` | Builds the optional two-LAN example from inventory IDs. The simulated WAN uses a documentation-range transit prefix. |

The API paths are relative to `/api/operations/{tenantId}`. `GET /network` returns configuration, calculated ranges, interface status and faults. `POST /network` accepts a complete configuration and its expected revision. Unknown tenant assets or incompatible references reject the entire edit. Remove dependent links, watches and routes before removing ports, and remove assigned interfaces before deleting their VLAN. `GET /network/probe?source={portId}&destination={IPv4}` evaluates saved state for any authorized member. Write access uses the existing tenant administrator, IT administrator and network engineer roles.

## Simulation boundaries

The engine performs a deterministic in-memory walk. No probes, DNS requests or traffic leave the application. A link's operational state reflects endpoint power, admin state and cable state. A link can have carrier while VLAN policy prevents delivery. Access/access requires matching VLAN IDs. Trunks are switch-to-switch with explicit tagged VLAN lists. Each VLAN represents one address allocation segment per tenant. Forwarding devices model IPv4 routing only. Endpoint gateways and static next hops must be on-link.

Traceroute shows the modeled path, capped at 32 routed devices, with loop detection. Echo success requires a return path. Latency sums configured device delays for both directions. Loss is the modeled percentage of traffic lost across those traversals, rather than the result of transmitting individual packets. The model omits native VLANs, router subinterfaces, NAT, firewall ACLs, dynamic routing, STP convergence, ECMP, ICMP filtering and queueing. Monitored paths are recomputed from the current configuration when the dashboard is read. Refresh to see another user's changes.

## Verification

Run `& .\phase2\Test-Operations.ps1` from the repository root to execute the Phase 2 API checks, network matrix and Edge workflow on HTTPS port 7453. They use a MzansiPhase2QA catalog and its own synthetic credentials. The network tests restore the prior QA configuration and remove temporary inventory after use. QA activity history records the test operations. The development catalog and its existing encrypted credentials are separate.

The original protected installation is outside this launcher. Its acceptance status is recorded in [the retirement record](../DEPLOYMENT.md).
