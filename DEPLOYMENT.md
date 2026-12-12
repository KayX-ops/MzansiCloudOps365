# Local operation and retirement record

## Version 1.0

The release supports a local Windows x64 workstation. Use the [installation instructions](README.md) and the active launcher in `phase2`. QA runs on a separate loopback listener and keeps independent data. The browser portfolio lives under `docs/` and opens from disk. It can be served from the repository's docs directory on a GitHub project Pages site after publication approval. The static site derives its repository URL from the standard project Pages hostname and path. For a custom domain, set the links explicitly.

A new checkout needs a free port 7443 to run the interactive application. If an accepted development copy already owns that port, leave it running while testing the candidate with `Test-Operations.ps1` on 7453. A controlled handover requires stopping the identified development host first. Use the same checkout for the original data and Windows-protected credentials. Run `Start-Development.ps1 -Review` there and confirm that the three organizations, inventories and topology are present. Each restart invalidates existing sessions.

## Retirement record · Original Phase 1 installation

The original protected foundation deployment is retired from the Version 1.0 release path. Its historical live authentication issue remains unresolved. Engineer acceptance covers the local development application through Phase 4. The original installation, runtime identity, database, access controls and recovery materials are retained separately. This designation records the lifecycle decision only. It does not certify shutdown or removal.

The release contains no migration from that installation. Do not use its deployment, recovery or SQL administration procedures to start this release. The current launcher targets the user-owned LocalDB instance and synthetic development accounts. Original operational scripts and machine-specific records remain in private history.

## Publication boundary

The release source repository has its own root commit. Only that reviewed repository or its source archive is intended for publication. Publishing the original workspace, its branches or a mirror of its refs would include historical machine identifiers. Approval is required before configuring a remote, enabling Pages or distributing the release.
