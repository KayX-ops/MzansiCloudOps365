# Architecture

One Windows process serves compiled React assets and JSON APIs over localhost HTTPS. The browser dashboard and the independent static portfolio have separate entry points.

```mermaid
flowchart LR
  UI[React client] -->|HTTPS 7443| Host[ASP.NET Core host]
  Host --> Identity[Identity and cookies]
  Host --> Guard[Active membership and role]
  Guard --> Ops[Inventory and health]
  Guard --> Net[Network configuration and probes]
  Guard --> SOC[Event intake and incident API]
  Net --> Engine[In-memory forwarding model]
  Identity --> SQL[(SQL Server LocalDB)]
  Ops --> SQL
  Net --> SQL
  SOC --> SQL
  SQL --> Worker[Audit synchronization]
  Worker --> Rules[Correlation rules]
  Rules --> SQL
```

## Boundaries

- [Domain](src/Domain/Organization.cs) defines organizations, per-tenant roles, membership and authentication audit records. [Application](src/Application/IWorkspaceAccess.cs) describes workspace access. [Infrastructure](src/Infrastructure/FoundationDb.cs) maps Identity users, applies constraints and restricts workspace reads to active memberships.
- [Program.cs](phase2/Api/Program.cs) configures authentication, middleware, rate limiting, static files and API routes. [Store.cs](phase2/Api/Store.cs) extends the shared model and performs first-use creation or an additive upgrade. Feature services and endpoints share this process.
- [Operations.cs](phase2/Api/Operations.cs) takes the signed-in user ID from the protected principal. A serializable transaction reads the active membership, checks the role and executes tenant-scoped work. Asset writes and operational history commit together. A revision mismatch produces HTTP 409.
- [NetworkApi.cs](phase2/Api/NetworkApi.cs) validates graph references against tenant inventory and saves revisions. [NetworkLab.cs](phase2/Api/NetworkLab.cs) computes forward and reverse journeys from the saved configuration.
- [SocWorkspace.cs](phase2/Api/SocWorkspace.cs) serializes per-tenant updates using a transaction-owned SQL application lock. [Detection.cs](phase2/Api/Detection.cs) groups events and derives metrics. A background worker polls for new audit IDs every 15 seconds. Reads also catch up.
- [main.jsx](phase2/client/main.jsx) owns the session, workspace and inventory. Network and Security are separate React components. A manual refresh or a successful edit refreshes displayed state.

## Example write

```mermaid
sequenceDiagram
  participant Browser
  participant API
  participant DB as LocalDB
  Browser->>API: POST asset edit with current revision
  API->>API: Verify session and request header
  API->>DB: Begin transaction, read active membership
  alt Foreign organization or insufficient role
    API-->>Browser: 404 or 403
  else Authorized
    API->>DB: Find asset by tenant and asset ID
    alt Revision changed
      API-->>Browser: 409
    else Current revision
      API->>DB: Save asset, new revision and activity, commit
      API-->>Browser: 200
    end
  end
```

## Design trade-offs

One database enables atomic changes without distributed transactions. The topology and incident aggregate are compact JSON documents with application-level reference checks. Large graphs and event histories would require finer-grained persistence, retention and pagination. The QA process uses port 7453, its own cookie name and a separate LocalDB catalog. The browser-only portfolio runs static JavaScript and has no API dependency.
