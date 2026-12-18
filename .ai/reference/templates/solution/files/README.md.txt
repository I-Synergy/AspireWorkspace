# AspireWorkspace

Solution scaffolded from the .NET template.

## Layout

| Folder | Projects | Role |
|---|---|---|
| `src/AspireWorkspace.Common` | Constants, enumerations, converters, shared models | Shared types, no dependency on other solution projects |
| `src/AspireWorkspace.Resources` | Localized strings | Resource lookup |
| `src/AspireWorkspace.Entities` | Persistence entities and their EF Core mapping | Database shape |
| `src/AspireWorkspace.Models` | Read models and request bodies | Data crossing the API boundary |
| `src/AspireWorkspace.Data` | `IDataContext` abstraction | Data access contract |
| `src/AspireWorkspace.Data.<Provider>` | `DataContext`, design-time factory, startup migration | Provider implementation |
| `src/AspireWorkspace.Domains` | CQRS handlers | Use cases |
| `src/AspireWorkspace.Services` | Endpoint mappings | HTTP surface |
| `src/AspireWorkspace.Service.Api` | ASP.NET Core host | Runs the API |
| `src/AspireWorkspace.Clients` | Kiota-generated client | Client for the API |
| `tests/` | Test projects per layer | Automated tests |

## Before you expose it

The API and the web head bind to localhost only: no external endpoints are declared. Outside Development each host
**refuses to start** unless a default authorization policy (`AuthorizationOptions.FallbackPolicy`) is configured or
`Security:AllowAnonymous` is set to `true`. The scaffold configures neither, so a deployment must choose one of them
explicitly. No authentication scheme is registered; add one before the API is reachable outside a trusted network.

Rate limiting (per caller, 429 with `Retry-After`), HTTPS and HSTS are configured. The OpenAPI document is served in
Development only.

## Common tasks

- Build: `dotnet build AspireWorkspace.slnx`
- Test: `dotnet test AspireWorkspace.slnx`
- Create the first migration (no migrations are shipped):
  `dotnet ef migrations add Initial --project src/AspireWorkspace.Data.<Provider> --startup-project src/AspireWorkspace.Data.<Provider>`
- Apply migrations outside Development: build a bundle with `dotnet ef migrations bundle` and run it in the deployment
  step under a schema-owner identity. The API runs migrations at startup in Development only, and its connection
  string is a data-only role.
- Design-time connection string: set `DESIGN_TIME_CONNECTION_STRING` in the environment. The factory carries no credentials.
