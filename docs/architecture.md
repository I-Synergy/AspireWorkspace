# Architecture

## Components

```
 AppHost A (repo 1)            AppHost B (repo 2)
  PublishToWorkspace("identity")   PublishToWorkspace("orders"), ReferenceWorkspace("identity")
        |                               |
        v                               v
   +------------------------ endpoint directory ------------------------+
   |  endpoints/identity/4711.json      endpoints/orders/5120.json       |   per-user, local
   +----------------------------------+----------------------------------+
                                      | FileSystemWatcher (debounced) + 2 s liveness poll
                                      v
                       gateway (YARP, 127.0.0.1 and ::1 only)
                       https://identity.dev.localhost  ->  https://localhost:<dynamic>
                       https://orders.dev.localhost    ->  https://localhost:<dynamic>
```

* **Core** is the contract that both sides share: directory format, settings, certificates.
* **Hosting** writes entries from inside an AppHost.
* **Tool** hosts the gateway and the commands. The gateway never runs inside an AppHost, so it outlives restarts.

## Settings and locations

Data root (the parent of the endpoint directory):

| | Windows | Linux / macOS |
| --- | --- | --- |
| Root | `%LOCALAPPDATA%\AspireWorkspace` | `$XDG_DATA_HOME/aspire-workspace` or `~/.local/share/aspire-workspace` |
| `endpoints/` | the endpoint directory (override: `ASPIRE_WORKSPACE_DIR`) | same |
| `certs/` | `ca.pem`, `ca.key.pem`, `leaf.pem`, `leaf.key.pem`, `ca.crl` | same |
| `settings.json` | `{ "domain": "dev.localhost", "port": 443, "crlPort": 18443 }` (all optional) | same |
| `gateway.lock`, `gateway.json` | single-instance lock and the running gateway's pid/start/port | same |

If `ASPIRE_WORKSPACE_DIR` is set, the root is its parent, so `certs/` and `settings.json` move with it.

## Directory format

One file per AppHost process and service: `endpoints/<name>/<appHostPid>.json`.

```json
{
  "name": "identity",
  "appHostPid": 4711,
  "appHostStart": "2026-12-18T17:40:15.1230000Z",
  "updatedUtc": "2026-12-18T17:40:21.5000000Z",
  "endpoints": [
    { "scheme": "http",  "url": "http://localhost:61026" },
    { "scheme": "https", "url": "https://localhost:61027" }
  ],
  "references": ["billing"]
}
```

* `name` is a lower-case DNS label (`[a-z0-9-]`, 1-63). It is validated everywhere because it becomes a host name and a directory name; a file whose name does not match its folder or file name is ignored.
* `references` (optional, absent in older files) lists the services this one declares it calls through `ReferenceWorkspace`. It only feeds the workspace map and is never used for routing. Readers keep at most 32 valid, distinct names and ignore the rest.
* Writes go to `.<pid>.<guid>.tmp` and are moved over the target, so readers never see a partial file. Readers only look at `*.json` and retry briefly on sharing violations.
* An entry is **live** when process `appHostPid` exists, has not exited and started within 5 s of `appHostStart` (pid reuse protection). Dead entries are ignored, never trusted, and may remain on disk after a crash.
* Entries are removed on graceful shutdown (`IHostedService.StopAsync`) and on `ProcessExit`; the service folder is deleted when empty.

## Routing rules (gateway)

1. All live entries are grouped by name; inside a name the newest (`updatedUtc`, then `appHostStart`) is destination `d000`, older live entries follow as `d001`, ...
2. Per name there is one route (`Host = <name>.<domain>`, path `{**catch-all}`) and one cluster using the `FirstAlphabetical` policy with passive health checks (`TransportFailureRate`, 15 s reactivation), so a destination that refuses connections hands over to the next one.
3. The preferred endpoint of an entry is its first `https` endpoint, otherwise the first one. Only **loopback** destinations (`localhost`, `*.localhost`, `127.0.0.0/8`, `::1`) are accepted; anything else is skipped and logged once as `Ignored ...`.
4. The original `Host` header is preserved (`RequestHeaderOriginalHost`), so a backend builds links and issuers from the stable name. The default `X-Forwarded-*` headers are sent as well.
5. Backend certificates are not validated (development certificates), which is acceptable only because of rule 3.
6. `GET /__workspace/health` answers `{ "status": "ok", "domain": ..., "services": [...] }` on every host.
7. `GET /__workspace/stats` answers per-service request counters of the last 60 s (`{ "schemaVersion": 1, "windowSeconds": 60, "services": { "<name>": { "requests", "errors", "perSecond", "errorRate" } } }`, errors are 5xx responses). It is answered only when the `Host` header is `127.0.0.1` or `[::1]` and is `404` on every service name and on any other host, so a web page cannot read it through a `*.dev.localhost` origin or DNS rebinding. Only names of known services are counted (at most 256).
8. Any other host gets `404` with a plain-text body that lists the stable URLs of the known services.
9. The configuration is rebuilt after a file event (150 ms debounce) and by a 2 s poll that notices dead AppHosts; a reload that changes nothing is silent. Changes are logged on one line each (`+ name -> url`, `- name`, `~ name -> url`).
10. Listeners: `127.0.0.1:<port>` and `[::1]:<port>` with TLS, plus `127.0.0.1:<crlPort>` plain HTTP serving only `/ca.crl`. If the CRL port is taken the gateway warns and continues.

## Certificates

* **CA**: RSA 3072, five years, `CN=AspireWorkspace Local Development CA for <domain>`, basic constraints CA (path length 0), key usage `keyCertSign|cRLSign`, and a critical **name constraint** permitting only `<domain>` and its subdomains.
* **Leaf**: RSA 2048, one year, `CN=*.<domain>`, SAN `*.<domain>` and `<domain>`, EKU server authentication, a CRL distribution point `http://127.0.0.1:<crlPort>/ca.crl`.
* **CRL**: an empty, CA-signed list valid for one year, written next to the certificates and served by the gateway.
* `init` and `start` call `Ensure`: a new CA is created only when none exists, it expires within 30 days, or it was issued for another domain (clients must then trust again). Otherwise only the leaf (30 days before expiry, or when the CRL port changed) and the CRL are renewed.

Why a CRL: Windows Schannel (curl, older stacks) fails revocation checks for a certificate without any distribution point. `file://` distribution points are rejected by CryptoAPI (`ERROR_NOT_SUPPORTED`, verified with `certutil -verify -urlfetch`), so the URL is loopback HTTP. The tests assert that `X509RevocationMode.Online` succeeds when the CRL is served and fails when it is not.

## Sequence: restart of one AppHost

```
Developer          Identity AppHost        Directory            Gateway             Consumer API
    |  stop / crash       |                     |                    |                    |
    |-------------------->| (graceful: removes  |                    |                    |
    |                     |  its file; crash:   |                    |                    |
    |                     |  file stays)        |                    |                    |
    |                     |                     |  event or 2 s poll |                    |
    |                     |                     |------------------->| pid dead: route    |
    |                     |                     |                    | dropped, 404 list  |
    |  start again        |                     |                    |                    |
    |-------------------->| allocates new ports |                    |                    |
    |                     | writes identity/<new pid>.json            |                    |
    |                     |-------------------->| event (debounced)  |                    |
    |                     |                     |------------------->| route -> new port  |
    |                     |                     |                    |<-- https://identity.dev.localhost (unchanged URL) --|
```

The issuer stays `https://identity.dev.localhost`; only the signing key of a restarted sample issuer changes, and a JWT bearer handler refreshes its metadata on the first unknown key id (that first request fails with 401, the next succeeds). Issuers that persist their keys avoid even that.

## Failure modes

| Situation | What happens |
| --- | --- |
| Gateway not running | AppHosts start normally and log one warning (`aspire-workspace doctor`). Entries are written; once the gateway starts it serves them. |
| Port taken by another program | `start` reports it and exits 1; `doctor` flags it. Pick another with `ASPIRE_WORKSPACE_PORT`. |
| Second `start` | Exits 1, naming the running pid. |
| AppHost crashes | Its file is ignored (pid dead) and the route disappears within 2 s. |
| Two AppHosts publish the same name | Both entries exist; the newest wins, the older is a fallback. When the newer one stops the older takes over. |
| Entry points to a non-loopback host | Ignored and logged by the gateway. |
| Backend refuses connections | YARP answers 502; the next healthy destination of that service (if any) is used. |
| `Direct` reference finds no entry | The referencing resource fails to start; message in the AppHost log and the resource log. `StableName` never waits. |
| CA expired or domain changed | `doctor` fails; `init` creates what is needed and says whether the CA must be trusted again. |
| CRL port unavailable | Warning at start; Schannel clients need `--ssl-no-revoke` until it is free. |
| Directory not writable | `PublishToWorkspace` logs a warning and the AppHost continues; `doctor` fails the directory check. |

## Not covered

Mobile devices, cross-machine access, the Aspire dashboard behind the gateway, and non-HTTP protocols.
