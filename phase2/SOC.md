# Security operations walkthrough

From the repository root run `& .\phase2\Start-Development.ps1 -Review`. Open https://localhost:7443 and use the existing synthetic administrator account. Choose **Security** in the sidebar.

## Review an incident

1. Open **Event intake**. Choose **Endpoint malware signal**, select a tenant asset, and click **Record scenario**. This inserts a synthetic observation associated with that inventory ID.
2. Open **Alerts**, investigate the endpoint alert, and open **Evidence 1**. The evidence shows its provenance, event and source identifiers, timestamp, severity, subject, asset and available IPs.
3. Create an incident, choose **Endpoint**, and assign a local member. Move the case from **Open** to **Investigating**, attach an evidence reference, and record a short analyst note. Contain and then resolve the case. The timeline records the authenticated operator and server UTC timestamp for each change.
4. Return to **Dashboard**. Resolution reduces active alerts and contributes to the seven-day trend and MTTR. Event and incident history remains available.
5. To review replay handling, import [the CSV example](samples/soc-events.csv) twice. The first import supplies three failed-sign-in observations in one window. The second adds zero events. [The JSON example](samples/soc-events.json) supplies a normalized endpoint signal.

## Detection policy

| Signal | Default condition | Severity |
|---|---|---|
| Failed sign-in | Three failures for a subject in 10 minutes | High |
| Locked account | One lockout in 15 minutes | High |
| Unusual authentication | One subject signs in successfully from two distinct IPs in 15 minutes | Medium |
| Network observation | One source observes three distinct destinations in 10 minutes | Medium |
| Unauthorized access | One denial in 10 minutes | High |
| Infrastructure change | One security-relevant configuration change in 10 minutes | Low |
| Malware signal | One reported endpoint signal in 15 minutes | Critical |

**Detection rules** lets tenant and IT administrators change thresholds, window sizes and severity. Correlation groups records by tenant, provenance, rule, subject or asset, and a fixed UTC event-time window. Evidence inside a qualifying window extends the existing alert, including when evidence arrives late. A policy edit takes effect on the next relevant event. Adjacent windows can produce separate alerts. The two distinct-address rules always require at least two signals. MITRE references are investigation hypotheses. Repeated failures can suggest Brute Force, and observed network activity can suggest Network Service Discovery. [T1110](https://attack.mitre.org/techniques/T1110/) · [T1046](https://attack.mitre.org/techniques/T1046/)

## Architecture and data handling

- **SocModel.cs** adds a relational security event table with tenant-scoped source-ID uniqueness. A second tenant-keyed table holds detection policy, alert evidence IDs, incident records and timelines as JSON. Nullable attribution fields extend the existing audit tables. Migration runs under the existing transactional schema lock.
- **SocWorkspace.cs** normalizes Identity and operations audit records. **SocAuditWorker.cs** checks the source tables every 15 seconds. Opening the SOC also catches up immediately. A tenant-specific database lock serializes checkpoint, event, alert and incident updates. Failure rolls back the transaction and permits a retry.
- **SocIntake.cs** accepts normalized sample JSON arrays or CSV rows. Required fields are `eventId`, `timestamp`, `source`, `category` and `severity`. Optional fields are `user`, `assetId`, `sourceIp` and `destinationIp`. Use ISO timestamps with a UTC offset, a local account or `lab-user`, and existing local asset IDs. Sources are `Windows`, `Sysmon`, `Wazuh` or `Sample`. Import accepts up to 200 rows and 100,000 characters. Descriptions come from the category vocabulary. Reusing a source ID with different evidence rejects the batch.
- **Detection.cs** evaluates the recorded events and calculates dashboard metrics. **SocApi.cs** exposes reads and authorized changes under `/api/operations/{tenantId}/soc`. Incident updates require the current revision. Assignment and evidence references are validated within the tenant. **Security.jsx** provides the analyst interface.
- Application audits, imported samples and simulations have distinct provenance. An operations audit proves an application action was recorded, including when an operator ran a simulation. Current authentication events capture a tenant only for a single membership and record the direct peer IP. Historical authentication is attributed only for recognized demo accounts in their sole original tenant. Unknown and ambiguous historical sign-ins stay outside tenant feeds. Legacy records can lack IP and asset IDs.
- A future authenticated connector can normalize Windows Event Logs, Sysmon or Wazuh observations into the structured intake model. Genuine external sources need a separate trusted adapter, durable checkpoint and tenant mapping. File imports always retain sample provenance. Operator notes are plain text; use internal evidence IDs for supporting material. The application does not import raw log payloads or retrieve evidence URLs.

## Reading metrics

| Metric | Population and formula |
|---|---|
| MTTD | Mean of alert detection time minus the earliest linked event |
| MTTA | Mean of first Investigating timestamp minus detection time for acknowledged incidents |
| MTTR | Mean of resolution timestamp minus detection time for resolved incidents |
| Active alerts | Alerts without a resolved incident |
| Failed authentication | Recorded rejected sign-ins, including lockout outcomes |
| Affected assets | Distinct inventory IDs in alert evidence, including historical incidents |
| Incident distribution and trends | Current severity and status counts; seven UTC days of recorded lifecycle milestones |

The dashboard includes all provenances. Importing old samples can increase MTTD substantially. A dash indicates an empty timing population. The workspace uses in-memory correlation over tenant records and is intended for the development lab. Production retention, archival, high-volume streaming and external collectors are outside this implementation.

## Verification

`& .\phase2\Test-Operations.ps1` runs API, SQL Server LocalDB and Edge acceptance in the QA catalog at port 7453. The tests cover replay and suppression, threshold/window decisions, atomic import, role restrictions, cross-tenant IDs, incident transitions and independent timing calculations. The browser records a scenario, investigates evidence and resolves the case. `& .\phase2\Test-DevelopmentSignIn.ps1` checks the three existing development administrators against the verified 7443 process, including tenant dashboard, network and SOC access. These sign-ins produce normal authentication audit entries.
