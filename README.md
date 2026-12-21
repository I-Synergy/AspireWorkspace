# AspireWorkspace

Run any number of independent [.NET Aspire](https://aspire.dev) AppHosts side by side on one developer machine, with **fully dynamic ports**, while every service stays reachable at a **stable name**:

```
https://identity.dev.localhost
https://orders-api.dev.localhost
https://portal.dev.localhost
```

Issuers, redirect URIs, CORS origins and cross-AppHost calls keep working when Aspire hands out different ports after every restart, and AppHosts from different repositories (your own and customers') can reference each other without sharing a port plan.

## Why

Fixed ports collide as soon as two AppHosts run at once, and a service that moves to another port changes its OpenID Connect issuer, which breaks every token and every client that cached it. AspireWorkspace pins the *name* instead of the port:

* one **gateway** per machine (YARP, loopback only) serves `https://<service>.dev.localhost`;
* every AppHost **publishes** its dynamic endpoints into a per-user **endpoint directory**;
* the gateway watches that directory and routes by host name. Nothing in any repository pins a port.

## Packages

| Package | What it is |
| --- | --- |
| `AspireWorkspace.Tool` | The `aspire-workspace` dotnet tool: gateway and commands (`init`, `start`, `stop`, `list`, `status`, `doctor`, `trust`, `untrust`). |
| `AspireWorkspace.Hosting` | AppHost extensions: `PublishToWorkspace`, `ReferenceWorkspace`, `WithWorkspaceEnvironment`. |
| *VS Code extension* | `extensions/vscode`: gateway status bar item, live services view, a topology map of gateway, AppHosts, services and their traffic, doctor checklist and settings, backed by a .NET background process (`AspireWorkspace.VSCode.Core`). Not published yet; see [extensions/vscode/README.md](extensions/vscode/README.md). |
| `AspireWorkspace.Core` | The shared contract: directory reader/writer, settings, stable URLs, certificates, and an `HttpMessageHandler` that trusts the workspace CA. |

The packages contain no product or customer data. Targets: `net10.0` and `net11.0`.

## Quick start

One time per machine:

```powershell
dotnet tool install --global AspireWorkspace.Tool
aspire-workspace init            # creates the CA and the *.dev.localhost certificate, prints the CA path
aspire-workspace trust           # optional, Windows: adds the CA to the current user's store (asks first)
aspire-workspace start           # run the gateway (keep it open, or run it as a background task)
```

In every AppHost project:

```powershell
dotnet add package AspireWorkspace.Hosting
```

```csharp
var builder = DistributedApplication.CreateBuilder(args);

// Publishes the dynamic endpoints as https://identity.dev.localhost
builder.AddDotnetProject("identity", "../Identity.Api/Identity.Api.csproj")
    .WithHttpEndpoint().WithHttpsEndpoint()
    .WithWorkspaceEnvironment()          // ASPIRE_WORKSPACE_DOMAIN / _PORT / _CA for the service
    .PublishToWorkspace("identity");

// In another AppHost (another repository): reach it by its stable name.
builder.AddDotnetProject("orders", "../Orders.Api/Orders.Api.csproj")
    .WithHttpEndpoint().WithHttpsEndpoint()
    .ReferenceWorkspace("identity")      // sets IDENTITY_URL=https://identity.dev.localhost
    .PublishToWorkspace("orders");
```

Inside a service, build issuer URLs from the stable name and trust the CA for that client only:

```csharp
var settings = AspireWorkspace.WorkspaceSettings.Load();
var issuer = settings.StableUrl("identity");                       // port 443 is omitted
using var handler = AspireWorkspace.Http.WorkspaceHttp.CreateTrustingHandler(settings);
```

`aspire-workspace doctor` explains anything that does not work.

A step-by-step guide (install, trusting the CA, wiring AppHosts, settings, troubleshooting) is in [docs/usage.md](https://github.com/I-Synergy/AspireWorkspace/blob/main/docs/usage.md). Until the first release is on nuget.org, install the tool from a local `dotnet pack` as described there.

### Reference modes

| Mode | Behaviour |
| --- | --- |
| `StableName` (default) | The variable gets `https://<name>.<domain>[:<port>]`. No waiting; the URL never changes. |
| `Direct` | Waits (default 30 s, configurable) for a live directory entry and uses its current direct URL. If none appears the resource fails to start with a descriptive error that is also written to the AppHost log. |

## Commands

| Command | Purpose |
| --- | --- |
| `aspire-workspace init [--trust] [--yes]` | Create or renew the CA, leaf certificate and CRL; print the CA path and SPKI. `--trust` also runs `trust`. |
| `aspire-workspace start` | Run the gateway in the foreground, bound to `127.0.0.1` and `::1`. A second `start` exits with a clear message. |
| `aspire-workspace stop` | Stop the running gateway. |
| `aspire-workspace list [--json]` | Live services: name, direct URLs, stable URL, AppHost pid, whether the entry is the active one or a fallback. |
| `aspire-workspace status [--json]` | Read-only snapshot: gateway running (pid, port), domain, ports, endpoint directory, CA expiry and whether the system trusts it. `--json` writes `{ schemaVersion, domain, port, crlPort, directory, gateway: { running, pid, port, startUtc }, ca: { exists, notAfter, trusted } }` (`trusted` is `null` when there is no certificate). |
| `aspire-workspace doctor [--json]` | Certificates and expiry, port, directory permissions, name resolution, gateway health, CRL endpoint, system trust, reachability of every live service. Exit code 1 on blocking problems. `--json` writes `{ schemaVersion, ok, checks: [{ id, name, status, detail, fix }] }` (`status`: `ok`/`warning`/`failed`; `fix`: the command that addresses it - `init`, `trust`, `start` - or `null`; ids are stable). |
| `aspire-workspace add <appHost> [--name <n>] [--file <f>]` | Add an AppHost (project file or its folder) to the workspace file, creating `aspire-workspace.json` when needed. The path is stored relative to the file. |
| `aspire-workspace remove <name> [--file <f>]` | Remove an AppHost from the workspace file. Stops nothing. |
| `aspire-workspace up [--file <f>]` | Start the gateway (when it is not running) and the AppHosts listed in the workspace file with `dotnet run --project`. An AppHost that already runs (same name) is reused, not started again. Without a workspace file only the gateway starts. |
| `aspire-workspace down [--file <f>]` | Stop only the AppHosts that this file's `up` started (including the AppHost process the Aspire CLI took over), then the gateway if `up` started it and no service still uses it. Anything that already ran stays up, and the output names other projects that use a shared AppHost. |
| `aspire-workspace trust [--yes]` / `untrust [--yes]` | Explicitly add or remove the CA in `Cert:\CurrentUser\Root` (Windows). Prints what it will do and asks first. Other platforms print instructions. |

Nothing ever changes a trust store, the hosts file or a firewall unless you run `trust`.

### Workspace file

`aspire-workspace.json` in a project's repository lists the AppHosts that project works with: its own and references to others, for example a shared identity AppHost that lives elsewhere. `list` and `doctor` accept `--file` to consider only those, so an AppHost the project does not depend on is never reported as unhealthy; a listed one that is not running is a warning that points at `up`.

```json
{
  "version": 1,
  "appHosts": [
    { "name": "consumer", "path": "Consumer.AppHost" },
    { "name": "identity", "path": "../Identity.AppHost", "shared": true }
  ]
}
```

* `name` is the service name the AppHost publishes with `PublishToWorkspace`. `path` is a project file or a folder, relative to the file (same drive). `shared` is informational.
* There is one instance per name, as with a hosted identity provider: projects link to it. `up` reuses a running one, and `down` stops only what its own `up` started, so only the project that started identity can stop it. If other projects still use it, `down` says so. The record of what `up` started is `up-state.json` next to `settings.json`.
* `up` runs code from the repository (`dotnet run`), so only use it on repositories you trust. It never touches trust stores, the hosts file or the firewall.

## Settings

Precedence per value: environment variable, then `settings.json`, then the default.

| Setting | Environment variable | `settings.json` | Default |
| --- | --- | --- | --- |
| Domain | `ASPIRE_WORKSPACE_DOMAIN` | `domain` | `dev.localhost` |
| Gateway port | `ASPIRE_WORKSPACE_PORT` | `port` | `443` (the stable URL omits it) |
| Endpoint directory | `ASPIRE_WORKSPACE_DIR` | - | `%LOCALAPPDATA%\AspireWorkspace\endpoints`, or `$XDG_DATA_HOME/aspire-workspace/endpoints` (`~/.local/share/aspire-workspace/endpoints`) |
| CRL port | `ASPIRE_WORKSPACE_CRL_PORT` | `crlPort` | `18443` |

`settings.json` lives next to the endpoint directory (in its parent), as do `certs/` and the gateway lock. All AppHosts, the gateway and the services of one workspace must see the same values.

## How it works

1. `PublishToWorkspace("x")` subscribes to Aspire's `ResourceEndpointsAllocatedEvent` and writes `endpoints/x/<appHostPid>.json` atomically. Entries are per AppHost process, so two AppHosts publishing the same name no longer overwrite each other.
2. The gateway routes `x.<domain>` to the newest *live* entry of `x` (older live entries are fallbacks). Liveness is the process id plus its start time, so dead and recycled pids are ignored without any cleanup.
3. Entries are removed on graceful AppHost shutdown and on process exit; a crash simply leaves a file that is ignored.

See [docs/architecture.md](https://github.com/I-Synergy/AspireWorkspace/blob/main/docs/architecture.md) for the file format, routing rules, the restart sequence and the failure modes.

## Security notes

* The gateway listens on loopback only, and forwards only to loopback destinations; an entry that points anywhere else is ignored and reported. Because of that it accepts any certificate from a backend (Aspire's development certificates); the traffic never leaves the machine.
* The CA is **name constrained** to `<domain>`: even if its key were stolen it cannot vouch for other sites. The CA private key stays in the per-user certificate directory (mode 0600 on Unix, per-user profile ACL on Windows); the leaf lasts one year and is renewed from the same CA, so renewing needs no new trust.
* The endpoint directory is writable by the current user only (0700 on Unix, user profile ACL on Windows). Anyone who can write there can redirect a stable name to another loopback port, so do not relocate it somewhere shared. `doctor` warns about that.
* Trust is **per client**. .NET clients can trust the CA without touching any store (`WorkspaceHttp.CreateTrustingHandler`). Browsers and curl need the CA in a store: run `aspire-workspace trust` (Windows, current user) or follow the instructions it prints on other platforms. `untrust` reverses it.
* Windows Schannel clients (curl, PowerShell's older stacks) insist on a revocation check, and a private CA has no revocation server, which fails with `CRYPT_E_NO_REVOCATION_CHECK`/offline errors. The leaf therefore points at `http://127.0.0.1:<crlPort>/ca.crl`, which the gateway serves (an empty, signed CRL). `curl --ssl-no-revoke` is the escape hatch if that port is taken.
* Browsers scope cookies per host name, not per port. With one host name per service (`identity.dev.localhost`, `portal.dev.localhost`) cookies and local storage of different apps no longer leak into each other the way they do on `localhost:<port>`.

## Limitations

* **Mobile (iOS, Android, emulators and devices) is not supported yet.** `*.localhost` and a loopback-only gateway are not reachable from another device, and the CA would have to be installed on it.
* Linux and macOS: the code is cross-platform and the Core/Tool tests run on Linux in CI, but the end-to-end flow has only been run on Windows. Binding port 443 needs privileges there; set `ASPIRE_WORKSPACE_PORT=8443` instead. `*.localhost` must resolve to loopback (systemd-resolved and macOS do; otherwise add hosts entries yourself).
* The Aspire dashboards are not proxied; each AppHost keeps its own dynamic dashboard URL.
* If the gateway is not running, AppHosts still start; the extension logs a single warning pointing at `aspire-workspace doctor`.
* The gateway terminates TLS with a certificate loaded at start; after renewal restart it.
* A resource that fails in `Direct` mode may already have published its endpoints; the gateway will answer 502 for it until the AppHost stops.
* WebSocket and gRPC pass through YARP but are not exercised by the sample.

## Samples

`samples/` holds two AppHosts (Identity and Consumer) with their APIs, none of which pins a port. `scripts/Run-Sample.ps1` runs the whole story on a non-privileged port with temporary directories and prints PASS/FAIL per check: stable names, a JWT issued by one AppHost and validated by the other, the Identity restart on new ports, the Direct-mode timeout and the gateway-down warning. It trusts the CA only through `curl --cacert` and the sample's own handler; no system trust store is touched.

```powershell
./scripts/Run-Sample.ps1
```

### MAUI sample (Windows)

`samples/MauiSample` shows a .NET MAUI app (Windows, .NET 11) that calls an API published to the workspace. The API has an HTTPS endpoint only and is published as `https://weather.dev.localhost`. The app shows two results on one page: the call through Aspire service discovery (the direct https endpoint) and the call through the workspace gateway (the stable name, with the workspace CA trusted for that client only). The API logs every request with the address it came in on, so the Aspire dashboard shows which route was used.

It needs a Windows machine with the .NET 11 SDK and the MAUI workload, and it is not part of `AspireWorkspace.slnx` or the CI build. It has its own `Directory.Packages.props`.

```powershell
cd samples/MauiSample
aspire-workspace start          # in a separate terminal, once (after init and trust)
aspire-workspace up --file aspire-workspace.json
```

The MAUI app does not start by itself: press the start button of `mauiapp-windows` in the Aspire dashboard. Android, iOS and Mac Catalyst are not part of the sample: they cannot reach `*.localhost` and use Aspire dev tunnels instead.

## Building

```powershell
dotnet build AspireWorkspace.slnx
dotnet test tests/AspireWorkspace.Control.Tests
dotnet test tests/AspireWorkspace.VSCode.Core.Tests
dotnet test tests/AspireWorkspace.Core.Tests
dotnet test tests/AspireWorkspace.Hosting.Tests
dotnet test tests/AspireWorkspace.Tool.Tests
```

The SDK is pinned in `global.json`. Releases are published from `main` by `.github/workflows/ci.yml` through NuGet trusted publishing (no API key in the repository), after the packages are signed with the Key Vault certificate (AzureSignTool, OIDC; the `AZURE_*` repository variables); versions are `yyyy.1MMdd.1HHmm`. The VS Code extension is published separately by `.github/workflows/vscode-release.yml` (Marketplace and Open VSX both through trusted publishing, no tokens stored, in the `production` environment) when something it is built from changes on `main`; its tags are prefixed `vscode-`.

## Documentation

* [docs/usage.md](https://github.com/I-Synergy/AspireWorkspace/blob/main/docs/usage.md): how to install, set up and use everything, plus troubleshooting.
* [docs/architecture.md](https://github.com/I-Synergy/AspireWorkspace/blob/main/docs/architecture.md): file format, routing rules, certificates, failure modes.
* `AGENTS.md`, `.ai/` and `.claude/`: the AI development template; `.ai/session-context.md` is the hand-over between sessions.

## License

MIT. See [LICENSE](https://github.com/I-Synergy/AspireWorkspace/blob/main/LICENSE).
