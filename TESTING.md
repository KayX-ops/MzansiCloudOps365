# Release verification · 1.0.0-rc.1

Verified on 12 December 2026 using Windows x64, Windows PowerShell 5.1, SQL Server Express LocalDB, Node.js and Microsoft Edge. [Sanitized runner output](docs/verification.txt) includes the combined acceptance results. The test suites use assertions and fail on unexpected responses. The output counts below distinguish individual tests from workflow groups.

## Results

| Scope | Result | Evidence |
|---|---|---|
| Clean source copy | Pass | Client restored from its lockfile. Release build and initialization completed with zero warnings and errors in the build. |
| QA on HTTPS 7453 | Pass | Independent synthetic accounts, three administrators and one viewer exercised. Anonymous access, missing POST header, Secure and HttpOnly cookie flags, logout, cross-tenant IDs, stale writes and prohibited viewer actions checked. |
| Operations | Pass | Asset creation, editing, search, removal, five scenarios, health and availability calculations, alerts and activity. |
| Network | Pass | CIDR, VLANs and trunks, route preference, default route, reply path, loops, outage, recovery, monitoring and isolation. |
| SOC | Pass | Application audit attribution, seven rules, duplicate handling, imports, assignment, lifecycle, evidence, trend and timing checks. |
| Browser | Pass | Edge on trusted HTTPS. Sign-in, theme, inventory, simulations, topology, investigation, mobile layout and logout. |
| Existing development catalog on HTTPS 7443 | Pass | All three existing administrators signed in, read the dashboard, network and SOC, and signed out. Seven assets per organization. All six encrypted credential files were byte-identical to the pre-run copies by hash. The existing database was opened without reinitialization. |
| Static portfolio | Pass | Offline gallery, failure and recovery interactions, study guide and showcase layouts at four widths. |
| Dependency checks | Pass | npm reported zero vulnerabilities. NuGet reported no known vulnerable direct or transitive packages for Operations against the configured feeds. These results are time-dependent. |
| Historical regression suites | Pass | 12 .NET tests and 6 frontend tests, zero skipped. The private foundation solution and its earlier client were tested separately and are excluded from this distribution. |

## Reproduce

Follow [installation prerequisites](README.md). From the repository root, use a normal Windows PowerShell console. Port 7453 must be free. The first run restores packages and creates a dedicated LocalDB QA catalog in this checkout.

```powershell
.\phase2\Test-Operations.ps1
node .\phase2\Test-Portfolio.mjs
npm.cmd --prefix phase2/client audit
dotnet list phase2/Api/Operations.csproj package --vulnerable --include-transitive
```

The first command runs the API, SQL and Edge acceptance workflow. The harness starts its own QA host and stops it on exit. Test data and audit history persist only in the QA catalog. The portfolio test loads static files in an isolated local Edge profile. Regenerate screenshots by setting `$env:MZANSI_CAPTURE='1'` before the first command. Review images under `phase2/.local/` before copying any to docs. The gallery shows real synthetic QA records. A temporary transit device can bring the inventory to eight assets. Old imported sample timestamps can increase measured detection time.

Optional development smoke test with the release launcher already running on 7443 in a separate console:

```powershell
.\phase2\Test-DevelopmentSignIn.ps1
```

This checks the owning process, signs in with the checkout's three encrypted administrator credentials and appends normal authentication events. Keep it separate from isolated testing.

## Source review and publication checks

The original accepted Git history contained four commits and 115 distinct file objects. A local pattern scan covered all reachable commits, commit and ref metadata, tracked filenames and text blobs. Checks included key markers, tokens, credential assignments, connection strings, emails, personal identifiers, user paths and generated artifacts. Review found workstation references in eight historical files. Other flags included a deliberately invalid test value, identifiers, a checksum and ref metadata. No reusable secret was confirmed. The original history stays private.

The delivery uses an independent Git root and an allowlist of application source, tests, synthetic samples, build inputs, five reviewed screenshots and documentation. Screenshots were inspected visually. Pattern scans are heuristic. Repeat review before publishing changes. No production, cloud, throughput or third-party penetration test was performed.
