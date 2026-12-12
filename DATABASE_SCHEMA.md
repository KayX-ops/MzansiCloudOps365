# Database reference

[FoundationDb](src/Infrastructure/FoundationDb.cs) and the [operations model](phase2/Api/Store.cs) use EF Core with the SQL Server provider. The launcher selects the existing user-owned MSSQLLocalDB engine through Windows integrated authentication. Each checkout uses local files under `phase2/.local/data`. New catalogs use MzansiPhase2Dev or MzansiPhase2QA with a path-derived suffix. Existing unsuffixed files keep their original names.

```mermaid
erDiagram
  Organizations ||--o{ Memberships : authorizes
  AspNetUsers ||--o{ Memberships : holds
  Organizations ||--o{ Asset : owns
  Organizations ||--o{ OperationEvent : records
  Organizations ||--o| NetworkRecord : configures
  Organizations ||--o{ SecurityEvent : scopes
  Organizations ||--o| SocRecord : investigates
  Organizations {
    guid Id PK
    string Name
    bool Active
  }
  Memberships {
    guid TenantId PK,FK
    guid UserId PK,FK
    string Role
  }
  Asset {
    guid TenantId PK,FK
    guid Id PK
    guid Revision
    string Kind
    string State
    int Latency
    int Loss
  }
  NetworkRecord {
    guid TenantId PK,FK
    guid Revision
    string Configuration
  }
  SecurityEvent {
    guid Id PK
    guid TenantId FK
    datetimeoffset At
    string Origin
    string Source
    string EventId
    string Category
    string Severity
  }
  SocRecord {
    guid TenantId PK,FK
    string Data
  }
```

## Storage details

| Table | Contents and integrity |
|---|---|
| AspNetUsers, AspNetUserClaims, AspNetUserLogins, AspNetUserTokens | ASP.NET Core Identity storage. Application endpoints return a display name and scoped role information. |
| AuthenticationEvents | Sequence ID, optional user ID, UTC time and outcome. Nullable SOC attribution, tenant and peer fields allow records from before the upgrade. The SOC excludes unknown or ambiguous tenant assignments. |
| Organizations and Memberships | Three seeded organizations. Composite membership key enforces one role per user and tenant. |
| Asset | The composite key includes the tenant. Name and location have 120-character limits. A GUID revision protects against concurrent edits. |
| OperationEvent | Sequence ID, tenant, UTC time, actor, action, asset name and optional asset ID. Historical references can outlive an asset. An index supports recent activity per tenant. |
| NetworkRecord | One JSON document per tenant holds VLANs, CIDR segments, interfaces, links, routes and watches. The API validates asset ownership and dependent references on save. |
| SecurityEvent | Tenant and timestamp index. A unique index on tenant, origin, source and source event ID enforces replay protection. Includes optional IP, subject and asset references. |
| SocRecord | JSON state for rules, evidence IDs, alerts, incident assignments, timestamps, notes, revisions and audit cursors. A transaction-owned SQL application lock serializes tenant updates. |

## Creation and recovery boundary

Fresh initialization uses EF EnsureCreated. Existing catalogs receive conditional DDL under an exclusive transactional schema lock. The [SOC schema](phase2/Api/SocModel.cs) adds attribution columns and SOC tables. The launcher adds missing seed accounts during initialization and skips existing ones. Default assets are added only for tenants without operational history.

A Git checkout recovers source only. Database files, transaction logs, certificate material, DPAPI credentials and test browser profiles are excluded. Keep an existing installation in place under its original Windows identity. An independent clone starts a new lab. Never attach a protected installation to this launcher.
