# Mzansi CloudOps 365

**Version 1.0.0-rc.1 · Local Windows x64 release candidate**

Created by **Michael Kopano Matthews** · Diploma in ICT Applications Development

Manage an infrastructure inventory, diagnose simulated network failures and investigate security events across three fictional organizations. The application runs as one HTTPS process with a React client, an ASP.NET Core API and a persistent SQL Server LocalDB catalog.

[Portfolio](docs/index.html) · [Interview guide](docs/guide.html) · [Architecture](ARCHITECTURE.md) · [Database](DATABASE_SCHEMA.md) · [Verification](TESTING.md) · [Release audit](SECURITY.md)

![Operations dashboard captured in a synthetic QA workspace](docs/images/overview.png)

## Engineering contribution

Michael defined the requirements and acceptance criteria and chose a shared database with server-side tenant isolation. During manual troubleshooting, he compared browser and API sign-in results with SQL Server diagnostics, membership records, lockout state and audit history. He tested administrator access across the three development tenants and led acceptance testing for the inventory, network and security workflows.

**AI-assisted implementation.** OpenAI Codex assisted with C# and React implementation, debugging, automated testing and documentation. Michael directed the engineering work and made the final architecture and acceptance decisions.

## What you can demonstrate

| Workspace | Demonstration |
|---|---|
| Overview and inventory | Add an endpoint, filter the inventory and observe a simulated outage change health, alerts and activity. Changes persist in SQL. |
| Network | Connect existing assets, plan IPv4 subnets, assign VLANs and compare forward and return paths. Disable a link and check how diagnostics change. |
| Security | Correlate sign-ins, activity and normalized sample events. Assign an incident, attach evidence, record containment and check the resolution metrics. |

The application records genuine local authentication and authorization outcomes. It models device telemetry, routing and security scenarios in software. Cloud resources are inventory entries. All functionality runs locally without an Azure subscription, external monitoring platform or paid service.

## Install and run

Use a Windows x64 workstation with the .NET 10 SDK, Node.js 24 with npm, SQL Server Express LocalDB with the default MSSQLLocalDB instance, and Windows PowerShell 5.1. The acceptance tests also use Microsoft Edge from its standard Windows installation. The first build downloads public npm and NuGet dependencies, including the pinned .NET runtime packs.

1. Clone or extract the repository to a writable, permanent folder on a local drive. Open PowerShell in that folder as your ordinary Windows user.
2. Verify the prerequisites. If the local HTTPS certificate is missing or untrusted, review the certificate trust prompt from `dotnet dev-certs https --trust` before continuing.

```powershell
dotnet --list-sdks
node --version
npm.cmd --version
sqllocaldb info MSSQLLocalDB
dotnet dev-certs https --check --trust
```

3. Launch the application. The launcher restores locked client dependencies, builds the Windows host, initializes LocalDB and copies the generated Johannesburg administrator password to your clipboard.

```powershell
.\phase2\Start-Development.ps1 -Review
```

4. Open [https://localhost:7443](https://localhost:7443), enter `jhb.admin` and paste the password. Clear the clipboard after use. Leave the server console open. Ctrl+C stops a foreground host. Omit `-Review` to launch without clipboard access.

| Organization | Administrator | Read-only user |
|---|---|---|
| Johannesburg Enterprise Solutions | `jhb.admin` | `jhb.viewer` |
| Pretoria Digital Services | `pta.admin` | `pta.viewer` |
| Cape Town Cloud Systems | `cpt.admin` | `cpt.viewer` |

To switch accounts, sign out and run the following from another PowerShell window in the same checkout. Substitute the required username.

```powershell
.\phase2\Start-Development.ps1 -CopyPasswordFor pta.viewer
```

Windows current-user DPAPI protects the six local credential files. Keep the original checkout, its ignored `phase2/.local` directory and the owning Windows profile together. A clean checkout creates independent accounts and data. Existing lab catalogs retain their original filenames. The launcher stops if an existing catalog is missing a credential file.

## Five-minute tour

1. In **Inventory**, inspect the seven seeded assets. Add a device, then try the viewer account to see the read-only workflow.
2. As an administrator open **Network → Build example network** in an empty workspace. Run **Diagnostics → Traceroute**, fail the transit link in **Links**, run the diagnostic again and recover the link. [Networking guide](phase2/NETWORKING.md)
3. In **Security → Event intake** choose an endpoint malware signal and a local asset. Inspect **Alerts → Investigate**, create and assign a case, then move it through Investigating, Contained and Resolved. [SOC guide](phase2/SOC.md)

| Infrastructure inventory | Simulated forwarding |
|---|---|
| ![Inventory](docs/images/inventory.png) | ![Network topology](docs/images/topology.png) |

![Security operations with synthetic evidence](docs/images/security.png)

## Engineering map

- `phase2/Api` contains the active host, operations API, network engine, SOC intake and detection. The directory name reflects the development sequence.
- `phase2/client` contains the React UI, CSS, esbuild entry point and locked dependencies.
- `src/Domain`, `src/Application` and `src/Infrastructure` supply the shared organization, membership, workspace and Identity persistence code.
- `phase2/Test-Operations.ps1` runs the combined QA suite on 7453. Run from the repository root. The QA catalog has separate credentials, cookies and data.

```powershell
.\phase2\Test-Operations.ps1
```

Read the [API reference](API_DOCUMENTATION.md), [release scope and limitations](SECURITY.md) and [local operations notes](DEPLOYMENT.md). The static portfolio opens directly from `docs/index.html` and can be served from the repository’s `docs/` directory. Its browser-only demonstration uses local illustrative state. It cannot access the application database.

To configure the creator’s optional profile links, edit [docs/profiles.js](docs/profiles.js). Enter the public GitHub username and the LinkedIn identifier that follows `/in/`. Leave either value empty to hide that link. The repository link on GitHub Pages is independent of the creator’s profile.
