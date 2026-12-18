# Changelog

All notable changes are documented here. Versions are date based (`yyyy.1MMdd.1HHmm`) and assigned by the release workflow.

## Unreleased

### Added

* `AspireWorkspace.Core`: per-process endpoint directory (`<name>/<pid>.json`, atomic writes, liveness by pid and start time), settings (environment, `settings.json`, defaults), stable URL builder that omits port 443, name-constrained development CA with a `*.<domain>` leaf and a local CRL, and `WorkspaceHttp.CreateTrustingHandler`.
* `AspireWorkspace.Hosting`: `PublishToWorkspace`, `ReferenceWorkspace` (`StableName`, `Direct`) and `WithWorkspaceEnvironment`.
* `AspireWorkspace.Tool`: the `aspire-workspace` tool with `init`, `start`, `stop`, `list`, `doctor`, `trust` and `untrust`, and the YARP gateway (host routes, newest live entry wins with fallbacks, loopback-only listeners and destinations, health endpoint, graceful 404, CRL endpoint).
* `aspire-workspace doctor --json`: machine-readable report with `schemaVersion`, stable check ids and a `fix` hint per check (pinned by a golden test).
* `aspire-workspace status [--json]`: read-only gateway, settings and CA snapshot (pinned by a golden test).
* Internal, unpublished `AspireWorkspace.Control` project (doctor checks and gateway lock, moved out of the tool; bundled into it). It contains no trust-store code, enforced by a test. Groundwork for the VS Code extension.
* Samples (Identity and Consumer AppHosts) and `scripts/Run-Sample.ps1`.
* CI with trusted publishing to nuget.org.
