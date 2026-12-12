# Version 1.0 release audit

## Intended environment

This is a local teaching lab for one Windows user. Use synthetic records. Keep the listener bound to localhost. Administrative access to Windows, the LocalDB instance or the project directory is outside the application’s tenant boundary. Role checks operate inside the API. They cannot protect data from the Windows account that owns the SQL instance.

## What is implemented

| Area | Executed by the application | Fixed or simulated inputs |
|---|---|---|
| Identity | Identity password hashing, lockout, protected cookies, logout and audit writes | Three fixed organization IDs, six login names and role assignments. Each checkout generates private random passwords. |
| Authorization | Active membership and role checks within tenant transactions, composite resource keys, owner validation, stale-write detection | Supported roles come from a compiled enum. The UI exposes the seeded administrator and employee accounts. |
| Inventory | SQL-backed create, edit, delete, search, filtering, status and activity history | Seven initial records per tenant and eight supported asset kinds. A cloud asset is a catalog entry. |
| Availability | Aggregates over stored asset state, current service status, network faults and path watches | There is no physical monitor. High latency sets 180 ms, loss sets 12%, recovery sets 12 ms and zero loss. The health threshold is 100 ms. Service availability is an instantaneous ratio. |
| Networking | Saved VLANs, addressing and routes, deterministic switching, longest-prefix matching, loop detection and reply-path validation | Example addresses and layout are predefined. Delivery, loss and RTT are modeled. No device configuration or external probe occurs. |
| Security | Genuine local audit ingestion, event storage, seven configurable rules, evidence, incident workflow and recorded milestone averages | Scenario payloads and imported samples have separate origins. Rules use fixed UTC buckets. Technique IDs are analyst context. The dashboard combines all origins. |
| Interface | React navigation, theme preference, form validation, server-backed actions and refresh | The independent portfolio demonstration uses four illustrative nodes and two boolean controls. Its data stays in the browser. |

There is no external authentication provider, subscription billing, cloud provisioning, live packet capture, native SIEM collector, ticketing module, or tenant/user provisioning console. The application runs without Azure services. Metrics update on reload, manual refresh or actions. They are not streamed.

## Controls reviewed

- The Identity policy requires at least 14 characters. Five failures produce a 15-minute lockout. The per-IP limiter allows 20 login requests per minute. Session cookies are Secure, HttpOnly, SameSite Strict, host-only and time-limited. Ephemeral keys invalidate sessions on restart. Logout removes the browser cookie. The lab has no central revocation list.
- The API rejects HTTP and requires a custom header for POST. CORS is closed by default. The host sets a same-origin Content Security Policy, blocks framing and disables content sniffing. Browsers share localhost cookies across ports. QA uses a distinct cookie name.
- The API scopes writes and reads by authenticated user, active organization, tenant ID and applicable role. Unauthorized users cannot supply another tenant’s inventory, case or evidence references. Concurrency tokens and transaction boundaries protect updates.
- SOC imports use an allowlist, schema limits, local references and a unique source ID. Analysts should use synthetic notes. Pattern checks cannot reliably identify every secret in free text. IP provenance uses the direct network peer. Ambiguous legacy authentication events remain outside tenant feeds.
- Credentials are generated locally. DPAPI protects exported credential files at rest for the owning Windows profile. Initialization passes generated passwords in process-scoped environment variables and clears them afterwards. Explicit clipboard options expose the chosen synthetic password to the local clipboard. Do not share the working directory, local logs, browser profiles or database files.

## Release findings and corrections

1. A fresh restore rejected the accepted Identity package versions under NuGet security auditing. RC1 pins Identity, EF Core and runtime packs to 10.0.16. The launcher uses the .NET host and startup checks the loaded ASP.NET Core and Identity assembly versions. Audit enforcement stays enabled. [Microsoft advisory GHSA-47j5-f64q-w7xc](https://github.com/advisories/GHSA-47j5-f64q-w7xc) · [Microsoft advisory GHSA-fq9x-gv3c-8fxr](https://github.com/advisories/GHSA-fq9x-gv3c-8fxr)
2. The original launcher required files owned by an earlier client. RC1 includes the active client’s HTML, manifest and lockfile. The launcher restores when the lockfile changes and uses npm’s platform package for esbuild.
3. LocalDB catalog names were shared across checkouts. Fresh installs derive independent suffixes and existing files retain their names. QA verifies the matching catalog.
4. The original graph could draw the traced link underneath an unrelated node. Path-order layout keeps adjacent journey nodes together. Delivery to a secondary interface also checks its operational state.
5. The private source history contained workstation identifiers and operational instructions. Publication uses a new allowlisted source tree with independent history. The retired deployment, private history, original machine paths, raw logs, generated artifacts and credentials stay outside it.

## Limitations

The audit combines source review, regression tests, file and history pattern checks, manual screenshot inspection and package advisories. These checks cannot prove that an arbitrary input is free of sensitive information. The architecture uses per-tenant in-memory correlation, JSON aggregate writes, local SQL trust and small datasets. No production load, hosted environment or external security certification is claimed.
