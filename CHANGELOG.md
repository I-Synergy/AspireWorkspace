# Changelog

All notable changes are documented here. Versions are date based (`yyyy.1MMdd.1HHmm`) and assigned by the release workflow.

## Unreleased

### Added

* `AspireWorkspace.Core`: per-process endpoint directory (`<name>/<pid>.json`, atomic writes, liveness by pid and start time), settings (environment, `settings.json`, defaults), stable URL builder that omits port 443, name-constrained development CA with a `*.<domain>` leaf and a local CRL, and `WorkspaceHttp.CreateTrustingHandler`.
* `AspireWorkspace.Hosting`: `PublishToWorkspace`, `ReferenceWorkspace` (`StableName`, `Direct`) and `WithWorkspaceEnvironment`.
* `AspireWorkspace.Tool`: the `aspire-workspace` tool with `init`, `start`, `stop`, `list`, `doctor`, `trust` and `untrust`, and the YARP gateway (host routes, newest live entry wins with fallbacks, loopback-only listeners and destinations, health endpoint, graceful 404, CRL endpoint).
* Samples (Identity and Consumer AppHosts) and `scripts/Run-Sample.ps1`.
* CI with trusted publishing to nuget.org.
