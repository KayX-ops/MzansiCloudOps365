# Application source

This directory contains the complete Version 1.0 console, including inventory, simulated networking and security operations. The directory name reflects the project’s original development sequence.

Run these commands from the repository root in separate sessions as needed.

```powershell
.\phase2\Start-Development.ps1 -Review
.\phase2\Start-Development.ps1 -CopyPasswordFor cpt.viewer
.\phase2\Test-Operations.ps1
```

The first command launches the console on port 7443 and copies the synthetic Johannesburg administrator password. The second only copies a named account’s generated password. The third exercises the isolated QA catalog and browser on port 7453.

See [installation](../README.md), [networking](NETWORKING.md), [security operations](SOC.md), [architecture](../ARCHITECTURE.md) and [tests](../TESTING.md).
