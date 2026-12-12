# Local API reference

The browser and API share https://localhost:7443. Requests use a protected Identity cookie. Send JSON and `X-CloudOps-Request: 1` on POST. API responses specify no-store.

| Route | Result |
|---|---|
| POST /api/session | Accepts username and password. Returns 204 on success, 401 on rejected credentials and 429 when limited. |
| POST /api/session/logout | Clears the current browser session, 204. |
| GET /api/profile | Authenticated display name. |
| GET /api/workspaces | Active organizations and the current user's roles. |
| GET /api/workspaces/{tenantId} | One accessible workspace. |
| GET /api/workspaces/{tenantId}/admin | Administrative membership check. |

All following routes use `/api/operations/{tenantId}`. Active members may read. Tenant and IT administrators may write. Network engineers may change inventory and topology. The seeded viewer has the Employee role.

| Method and suffix | Inputs and behavior |
|---|---|
| GET dashboard | Current aggregate health, recent activity and network alerts. |
| GET assets | Optional search and kind query strings. |
| POST assets | Name, inventory kind and location. Returns ID and revision. |
| POST assets/{id}/edit | Name, kind, location and current revision. |
| POST assets/{id}/remove | Current revision. Detach dependent interfaces first. |
| POST assets/{id}/simulate | Current revision and scenario. Device outage, High latency, Packet loss, Service interruption or Recovery. |
| GET network | Tenant topology, revision, computed ranges, port state and faults. |
| POST network | Complete configuration and expected revision. Validates all references before saving. |
| GET network/probe | Query with source interface GUID and destination IPv4. Returns modeled forward and return paths, reason, loss and latency. |
| GET soc | Metrics, latest 50 events, alerts, cases, rules and reference lists. |
| GET soc/events | Up to 50 records after optional skip offset. |
| GET soc/events/{id} | Tenant-scoped evidence detail. |
| POST soc/import | Format JSON or CSV and content string. See [sample schema](phase2/SOC.md). |
| POST soc/scenarios | Scenario name and optional local assetId. |
| POST soc/rules | Category, severity, threshold and window in minutes. |
| POST soc/incidents | Alert ID, classification and optional member name. One case per alert. |
| POST soc/incidents/{id} | Expected revision, status, severity, classification, assignee, optional note and evidence ID. |

Validation errors return 400. Unauthenticated requests return 401. Forbidden writes and missing POST headers return 403. Inaccessible tenant routes and missing objects generally return 404. A foreign reference inside a submitted document fails validation. Stale writes return 409.

Follow the executable HTTP examples in [Test-Operations.ps1](phase2/Test-Operations.ps1), [Test-Network.ps1](phase2/Test-Network.ps1) and [Test-Security.ps1](phase2/Test-Security.ps1).
