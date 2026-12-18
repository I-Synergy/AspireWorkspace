# Usage guide

How to use AspireWorkspace day to day. The [README](../README.md) explains what it is and lists every command and setting; [architecture.md](architecture.md) explains how it works. This guide is the practical path: set it up once, wire an AppHost, run several AppHosts together, and fix what goes wrong.

## 1. Install

The packages are published to nuget.org by the release workflow. **Until the first release has run, install from a local build:**

```powershell
dotnet pack src/AspireWorkspace.Tool -c Release -o .tmp/packages
dotnet tool install --global AspireWorkspace.Tool --add-source .tmp/packages
```

After the first release:

```powershell
dotnet tool install --global AspireWorkspace.Tool
```

For the AppHost extensions, add `AspireWorkspace.Hosting` to every AppHost project (from nuget.org, or from the same local source before the first release).

## 2. One-time setup per machine

```powershell
aspire-workspace init     # creates the CA, the *.dev.localhost certificate and the CRL; prints the CA path
aspire-workspace doctor   # shows what is still missing
```

`init` is safe to repeat. It only creates a new CA when none exists, when it expires within 30 days, or when the domain changed (it says so, because clients must then trust the new CA again).

### Trusting the CA

Trust is **per client**; nothing is added to a store unless you ask for it.

| Client | How |
| --- | --- |
| .NET code | No store needed: `WorkspaceHttp.CreateTrustingHandler(settings)` trusts the CA for that `HttpClient` only. `WithWorkspaceEnvironment()` passes the CA path to the service as `ASPIRE_WORKSPACE_CA`. |
| Browsers (Edge, Chrome) on Windows | `aspire-workspace trust` adds the CA to `Cert:\CurrentUser\Root` (current user, no admin). It prints what it will do and asks first. Undo with `aspire-workspace untrust`. |
| curl | `curl --cacert <path to ca.pem> https://identity.dev.localhost` (the path is printed by `init`; it is `certs/ca.pem` under the data root). |
| Linux / macOS | `trust` prints instructions instead of changing anything. |

The CA is name constrained to `dev.localhost`, so trusting it does not let it vouch for other sites.

## 3. Start the gateway

```powershell
aspire-workspace start    # foreground; keep the window open or run it as a background task
```

* One gateway per machine; a second `start` exits and names the running one.
* It listens on `127.0.0.1` and `::1`, port 443 by default. If 443 is taken or not allowed, pick another and use the same value everywhere (see section 6): `$env:ASPIRE_WORKSPACE_PORT = 8443`.
* Stop it with `aspire-workspace stop`.
* Restart it after the certificate was renewed (`init` reports renewals); it loads the certificate once.

Starting AppHosts first is fine: they write their entries regardless, and the gateway serves them as soon as it runs. Without the gateway an AppHost logs one warning and keeps running.

## 4. Wire an AppHost

```csharp
var builder = DistributedApplication.CreateBuilder(args);

builder.AddDotnetProject("identity", "../Identity.Api/Identity.Api.csproj")
    .WithHttpEndpoint()           // no fixed port: Aspire allocates one
    .WithHttpsEndpoint()
    .WithWorkspaceEnvironment()   // ASPIRE_WORKSPACE_DOMAIN, _PORT, _CA for the service
    .PublishToWorkspace("identity");
```

* `PublishToWorkspace(name)` publishes the endpoints Aspire allocated. `name` is a lower-case DNS label (`a-z`, `0-9`, `-`, at most 63 characters); it becomes the host name.
* Never pin a port anywhere. The stable name replaces the port in issuers, redirect URIs and CORS origins.
* `WithWorkspaceEnvironment()` is only needed on resources that build URLs from the stable name or trust the CA.

### Referring to a service in another AppHost

```csharp
builder.AddDotnetProject("orders", "../Orders.Api/Orders.Api.csproj")
    .WithHttpEndpoint().WithHttpsEndpoint()
    .WithWorkspaceEnvironment()
    .ReferenceWorkspace("identity")                       // IDENTITY_URL=https://identity.dev.localhost
    .PublishToWorkspace("orders");
```

* The variable is `<NAME>_URL` (dashes become underscores). Override it with `envVar:`.
* `StableName` (default) never waits and the URL never changes, so the consumer survives restarts of the other AppHost. Use this by default.
* `Direct` (`mode: WorkspaceReferenceMode.Direct`, optional `timeout:`, default 30 s) waits for a live entry and hands the service its current direct `localhost:<port>` URL. Use it only when something must bypass the gateway. If no entry appears the resource fails to start with a message in the AppHost log and in the resource log.

### In the service

```csharp
var settings = AspireWorkspace.WorkspaceSettings.Load();
var issuer = settings.StableUrl("identity");     // https://identity.dev.localhost (the port is omitted for 443)
using var handler = AspireWorkspace.Http.WorkspaceHttp.CreateTrustingHandler(settings);
using var client = new HttpClient(handler);
```

For JWT bearer validation set `Authority` to the stable URL and give the metadata back-channel the trusting handler. `samples/Consumer.Api` shows this end to end.

## 5. Everyday workflow

1. `aspire-workspace start` (once per login session).
2. Start any number of AppHosts, from any repository, in any order.
3. Open `https://<name>.dev.localhost` or call it from another service.
4. Restart an AppHost freely. Its stable name works again within a few seconds on its new ports; gateway and consumers are not restarted.

Useful commands while working:

| Need | Command |
| --- | --- |
| What is running and where | `aspire-workspace list` (or `--json`) |
| Why does something not work | `aspire-workspace doctor` |
| Quick health check | `curl --cacert <ca.pem> https://anything.dev.localhost/__workspace/health` |
| Unknown host | The gateway answers 404 with the list of known stable URLs. |

Two AppHosts that publish the same name are allowed: the newest live one is served, and the older one takes over again when the newer stops.

## 6. Settings

Each setting resolves in this order: environment variable, then `settings.json`, then the default.

```powershell
$env:ASPIRE_WORKSPACE_PORT = 8443            # for the current shell, the gateway and every AppHost started from it
```

For something permanent put it in `settings.json` in the data root (`%LOCALAPPDATA%\AspireWorkspace`, or `~/.local/share/aspire-workspace` on Linux/macOS):

```json
{ "port": 8443 }
```

The gateway, every AppHost and every service must see the same values; with a non-443 port the stable URLs contain it (`https://identity.dev.localhost:8443`). Changing the domain or the CRL port makes `init` renew the certificates, and a changed domain needs trust again.

## 7. Try it: the sample

```powershell
./scripts/Run-Sample.ps1
```

Starts a gateway on 8443 with temporary directories, two sample AppHosts (Identity and Consumer) and checks stable names, cross-AppHost JWT validation, an Identity restart on new ports, the Direct-mode failure and the gateway-down warning. It prints PASS/FAIL per check and uses neither the system trust store nor the hosts file. Works from PowerShell 7 and Windows PowerShell 5.1; results go to `.tmp/sample-run/`.

## 8. Troubleshooting

Start with `aspire-workspace doctor`; the table covers what it cannot fix by itself.

| Symptom | Likely cause | What to do |
| --- | --- | --- |
| Browser warns about the certificate | CA not trusted for the browser | `aspire-workspace trust`, then restart the browser. |
| curl: certificate or revocation error | CA unknown, or the CRL port is taken (Schannel) | `--cacert <ca.pem>`; if the CRL port is busy use `--ssl-no-revoke` or change `crlPort`. |
| .NET: `UntrustedRoot` | Plain `HttpClient` | Use `WorkspaceHttp.CreateTrustingHandler`. |
| Name does not resolve | `*.localhost` not mapped to loopback on this OS | Windows, .NET and browsers resolve it; on Linux add hosts entries yourself if needed. |
| `start` fails: port in use / access denied | 443 taken or not permitted | Set `ASPIRE_WORKSPACE_PORT` (for example 8443) everywhere. |
| 404 listing known services | Name not published, or its AppHost is dead | `aspire-workspace list`; check the name in `PublishToWorkspace`. |
| 502 for a name | AppHost alive but the service does not listen | Look at the resource log in the Aspire dashboard. |
| AppHost logs a gateway warning | Gateway not running | `aspire-workspace start`. Harmless meanwhile. |
| Direct reference fails after 30 s | The referenced AppHost is not running | Start it, or use `StableName`. |
| Everything changed after renewal | New CA created | Run `trust` again and restart the gateway. |

## 9. Not supported yet

Mobile devices and emulators, access from other machines, the Aspire dashboard behind the gateway, and a tested Linux/macOS end-to-end flow. See the Limitations section of the README.

## 10. For contributors

```powershell
$env:MSBUILDDISABLENODEREUSE = '1'
dotnet build AspireWorkspace.slnx -nodeReuse:false -p:UseSharedCompilation=false
dotnet test tests/AspireWorkspace.Core.Tests -nodeReuse:false -p:UseSharedCompilation=false
dotnet test tests/AspireWorkspace.Hosting.Tests -nodeReuse:false -p:UseSharedCompilation=false
dotnet test tests/AspireWorkspace.Tool.Tests -nodeReuse:false -p:UseSharedCompilation=false
./scripts/Run-Sample.ps1 -SkipBuild
```

Node reuse is disabled because it exhausts memory on the development machine. Releases come from `main` through `.github/workflows/ci.yml` (NuGet trusted publishing, environment `production`, versions `yyyy.1MMdd.1HHmm`); pull requests only build, test and pack. The repository also carries an AI development template (`AGENTS.md`, `.ai/`, `.claude/`); `.ai/session-context.md` holds the hand-over between sessions.
