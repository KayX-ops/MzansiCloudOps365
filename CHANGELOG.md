# Release notes

## 1.0.0-rc.1 · 12 December 2026

The first release candidate includes tenant-scoped operations, network simulation and security investigations for a local Windows lab. The engineering scope is frozen through Phase 4.

- Bundled the active client build inputs and pinned patched .NET dependencies and runtime packs.
- Separated LocalDB catalogs for independent checkouts while retaining existing database filenames and credentials.
- Corrected network delivery to unavailable interfaces and improved traced-path layout.
- Added browser security headers, cookie and request-header regression checks, and repeatable offline showcase tests.
- Prepared a standalone source distribution, screenshots, architecture and schema references, [evidence](TESTING.md) and [engineering study guide](docs/guide.html).

See [scope and security](SECURITY.md) and the [retirement record](DEPLOYMENT.md). This candidate is for local review.
