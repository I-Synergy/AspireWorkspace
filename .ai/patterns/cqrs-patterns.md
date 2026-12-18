# CQRS Implementation Patterns

Complete patterns for implementing Command Query Responsibility Segregation.

## Core Concepts

### CQRS Separation

- **Commands** - Change system state (Create, Update, Delete)
- **Queries** - Read data without side effects (Get, List, Search)
- **Handlers** - Execute commands/queries
- **Responses** - Return data from handlers (wrap Models)

### Key Principles

1. Commands use **individual primitive parameters** (NOT model objects, NOT entities)
2. Queries use **named parameters** for optional filters
3. Handlers inject **DataContext directly** (NO repository layer)
4. **Never expose** domain entities in public APIs — not as parameters, not as return values
5. One handler per command/query (Single Responsibility)
6. **Data access** uses named DbSet properties on DataContext for **all** operations: `dataContext.{Entities}.FirstOrDefaultAsync`, `.Add`, `.Remove`, `SaveChangesAsync` — **never call `.Update()` on tracked entities** (change tracker handles property mutations automatically)
7. Entities are used **internally** for domain logic and persistence — never passed across layer boundaries
8. Each operation gets its own **subfolder** with separate files for Command/Query, Handler, and Response
9. Handler classes are named with `CommandHandler` / `QueryHandler` suffix

### Framework Namespaces

| Interface | Namespace |
|-|-|
| `ICommand<TResponse>` | `ISynergy.Framework.CQRS.Commands` |
| `ICommandHandler<TCommand, TResponse>` | `ISynergy.Framework.CQRS.Abstractions.Commands` |
| `IQuery<TResponse>` | `ISynergy.Framework.CQRS.Queries` |
| `IQueryHandler<TQuery, TResponse>` | `ISynergy.Framework.CQRS.Queries` |

---

## File Organization

Each operation gets its own subfolder with three separate files. Slices live in the flat `AspireWorkspace.Domains` project; models, entities and enumerations live in their own projects:

```
src/AspireWorkspace.Domains/
  Features/{Entities}/
    Commands/
      Create{Entity}/
        Create{Entity}Command.cs
        Create{Entity}CommandHandler.cs
        Create{Entity}Response.cs
      Update{Entity}/
        Update{Entity}Command.cs
        Update{Entity}CommandHandler.cs
        Update{Entity}Response.cs
      Delete{Entity}/
        Delete{Entity}Command.cs
        Delete{Entity}CommandHandler.cs
        Delete{Entity}Response.cs
    Queries/
      Get{Entity}ById/
        Get{Entity}ByIdQuery.cs
        Get{Entity}ByIdQueryHandler.cs
        Get{Entity}ByIdResponse.cs
      Get{Entities}List/
        Get{Entities}ListQuery.cs
        Get{Entities}ListQueryHandler.cs
        Get{Entities}ListResponse.cs
  Extensions/
    ServiceCollectionExtensions.cs  (WithAspireWorkspaceDomainHandlers)
  ResourceNotFoundException.cs     (signals a missing target; endpoints answer 404)
  DomainRefusalException.cs        (signals a refusal the caller may read; endpoints answer 400 with its message)

src/AspireWorkspace.Models/       (read models and request bodies, one type per file)
src/AspireWorkspace.Entities/     (EF Core entities and their configurations)
src/AspireWorkspace.Common/Enumerations/  (shared enums)
```

---

## Command Patterns

### Create Command

```csharp
// File: Create{Entity}Command.cs
using ISynergy.Framework.CQRS.Commands;

namespace AspireWorkspace.Domains.Features.{Entities}.Commands.Create{Entity};

public sealed record Create{Entity}Command(
    string Description,
    DateTimeOffset StartingDate,
    DateTimeOffset EndingDate) : ICommand<Create{Entity}Response>;
```

```csharp
// File: Create{Entity}Response.cs
namespace AspireWorkspace.Domains.Features.{Entities}.Commands.Create{Entity};

public sealed record Create{Entity}Response(Guid {Entity}Id);
```

### Update Command

```csharp
// File: Update{Entity}Command.cs
using ISynergy.Framework.CQRS.Commands;

namespace AspireWorkspace.Domains.Features.{Entities}.Commands.Update{Entity};

public sealed record Update{Entity}Command(
    Guid {Entity}Id,
    string Description,
    DateTimeOffset StartingDate,
    DateTimeOffset EndingDate) : ICommand<Update{Entity}Response>;
```

```csharp
// File: Update{Entity}Response.cs
namespace AspireWorkspace.Domains.Features.{Entities}.Commands.Update{Entity};

public sealed record Update{Entity}Response(bool Success);
```

### Delete Command

```csharp
// File: Delete{Entity}Command.cs
using ISynergy.Framework.CQRS.Commands;

namespace AspireWorkspace.Domains.Features.{Entities}.Commands.Delete{Entity};

public sealed record Delete{Entity}Command(Guid {Entity}Id) : ICommand<Delete{Entity}Response>;
```

```csharp
// File: Delete{Entity}Response.cs
namespace AspireWorkspace.Domains.Features.{Entities}.Commands.Delete{Entity};

public sealed record Delete{Entity}Response(bool Success);
```

---

## Query Patterns

### Get By ID Query

```csharp
// File: Get{Entity}ByIdQuery.cs
using ISynergy.Framework.CQRS.Queries;

namespace AspireWorkspace.Domains.Features.{Entities}.Queries.Get{Entity}ById;

public sealed record Get{Entity}ByIdQuery(Guid {Entity}Id) : IQuery<Get{Entity}ByIdResponse>;
```

```csharp
// File: Get{Entity}ByIdResponse.cs
using AspireWorkspace.Models;

namespace AspireWorkspace.Domains.Features.{Entities}.Queries.Get{Entity}ById;

public sealed record Get{Entity}ByIdResponse({Entity}? {Entity});
```

### Get List Query

```csharp
// File: Get{Entities}ListQuery.cs
using ISynergy.Framework.CQRS.Queries;

namespace AspireWorkspace.Domains.Features.{Entities}.Queries.Get{Entities}List;

public sealed record Get{Entities}ListQuery(int Page, int PageSize) : IQuery<Get{Entities}ListResponse>;
```

```csharp
// File: Get{Entities}ListResponse.cs
using AspireWorkspace.Models;

namespace AspireWorkspace.Domains.Features.{Entities}.Queries.Get{Entities}List;

public sealed record Get{Entities}ListResponse(Models.{Entity}Page Page);
```

### Query with Optional Filters

```csharp
public sealed record GetDepositsTotalAmountQuery(
    Guid? {ChildEntity}Id = null,
    Guid? {Entity}Id = null,
    DateTimeOffset? StartDate = null,
    DateTimeOffset? EndDate = null
) : IQuery<decimal>;

// Usage with named parameters
var query = new GetDepositsTotalAmountQuery({ChildEntity}Id: id);
var query = new GetDepositsTotalAmountQuery({Entity}Id: id);
var query = new GetDepositsTotalAmountQuery(StartDate: start, EndDate: end);
```

---

## Handler Patterns

Handlers raise three kinds of failure, and they are kept apart (rule 32 in `.ai/reference/critical-rules.md`):

- **Missing target:** `throw new ResourceNotFoundException("{Entity} not found.")`. The endpoint answers 404.
- **Refusal the caller may read:** `throw new DomainRefusalException("...")`, with a message written for the caller. The endpoint answers 400 with that message.
- **Defect** (for example, an insert that affects no rows): `throw new InvalidOperationException(...)`. No endpoint catches it. The host logs it and answers a generic 500 without its text.

Never raise a refusal as `InvalidOperationException`, and never return an exception's message from an endpoint unless it is a `DomainRefusalException`.

### Create Handler

```csharp
// File: Create{Entity}CommandHandler.cs
using ISynergy.Data;
using ISynergy.Framework.CQRS.Abstractions.Commands;
using Microsoft.Extensions.Logging;

namespace AspireWorkspace.Domains.Features.{Entities}.Commands.Create{Entity};

public sealed class Create{Entity}CommandHandler(
    IDataContext dataContext,
    ILogger<Create{Entity}CommandHandler> logger)
    : ICommandHandler<Create{Entity}Command, Create{Entity}Response>
{
    public async Task<Create{Entity}Response> HandleAsync(
        Create{Entity}Command command,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Creating {entity} with description {Description}", command.Description);

        var entity = new Entities.{Entity}
        {
            {Entity}Id = Guid.NewGuid(),
            Description = command.Description,
            StartingDate = command.StartingDate,
            EndingDate = command.EndingDate
        };

        dataContext.{Entities}.Add(entity);
        var rowsAffected = await dataContext.SaveChangesAsync(cancellationToken);

        if (rowsAffected > 0)
        {
            logger.LogInformation("Successfully created {entity} {Id}", entity.{Entity}Id);
            return new Create{Entity}Response(entity.{Entity}Id);
        }

        logger.LogWarning("Failed to create {entity} - no rows affected");
        throw new InvalidOperationException("Failed to create {entity}");
    }
}
```

### Update Handler

```csharp
// File: Update{Entity}CommandHandler.cs
using ISynergy.Data;
using ISynergy.Framework.CQRS.Abstractions.Commands;
using Microsoft.Extensions.Logging;

namespace AspireWorkspace.Domains.Features.{Entities}.Commands.Update{Entity};

public sealed class Update{Entity}CommandHandler(
    IDataContext dataContext,
    ILogger<Update{Entity}CommandHandler> logger)
    : ICommandHandler<Update{Entity}Command, Update{Entity}Response>
{
    public async Task<Update{Entity}Response> HandleAsync(
        Update{Entity}Command command,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Updating {entity} {Id}", command.{Entity}Id);

        var entity = await dataContext.{Entities}.FirstOrDefaultAsync(e => e.{Entity}Id == command.{Entity}Id, cancellationToken);

        if (entity is null)
        {
            logger.LogWarning("{Entity} {Id} not found", command.{Entity}Id);
            throw new ResourceNotFoundException("{Entity} not found.");
        }

        entity.Description = command.Description;
        entity.StartingDate = command.StartingDate;
        entity.EndingDate = command.EndingDate;

        var rowsAffected = await dataContext.SaveChangesAsync(cancellationToken);

        if (rowsAffected > 0)
        {
            logger.LogInformation("Successfully updated {entity} {Id}", command.{Entity}Id);
            return new Update{Entity}Response(true);
        }

        logger.LogWarning("{Entity} {Id} not found or no changes made", command.{Entity}Id);
        throw new InvalidOperationException("{Entity} was not saved."); // a defect: the row was found above
    }
}
```

### Delete Handler

```csharp
// File: Delete{Entity}CommandHandler.cs
using ISynergy.Data;
using ISynergy.Framework.CQRS.Abstractions.Commands;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AspireWorkspace.Domains.Features.{Entities}.Commands.Delete{Entity};

public sealed class Delete{Entity}CommandHandler(
    IDataContext dataContext,
    ILogger<Delete{Entity}CommandHandler> logger)
    : ICommandHandler<Delete{Entity}Command, Delete{Entity}Response>
{
    public async Task<Delete{Entity}Response> HandleAsync(
        Delete{Entity}Command command,
        CancellationToken cancellationToken = default)
    {
        var entity = await dataContext.{Entities}.FirstOrDefaultAsync(e => e.{Entity}Id == command.{Entity}Id, cancellationToken);

        if (entity is null)
        {
            logger.LogWarning("{Entity} {Id} not found", command.{Entity}Id);
            throw new ResourceNotFoundException("{Entity} not found.");
        }

        dataContext.{Entities}.Remove(entity);
        var rowsAffected = await dataContext.SaveChangesAsync(cancellationToken);

        if (rowsAffected > 0)
        {
            logger.LogInformation("Successfully deleted {entity} {Id}", command.{Entity}Id);
            return new Delete{Entity}Response(true);
        }

        logger.LogWarning("Failed to delete {entity} {Id} - no rows affected", command.{Entity}Id);
        throw new InvalidOperationException("Failed to delete {Entity}.");
    }
}
```

### Get By ID Handler

```csharp
// File: Get{Entity}ByIdQueryHandler.cs
using ISynergy.Data;
using AspireWorkspace.Models;
using ISynergy.Framework.CQRS.Queries;
using Microsoft.Extensions.Logging;

namespace AspireWorkspace.Domains.Features.{Entities}.Queries.Get{Entity}ById;

public sealed class Get{Entity}ByIdQueryHandler(
    IDataContext dataContext,
    ILogger<Get{Entity}ByIdQueryHandler> logger)
    : IQueryHandler<Get{Entity}ByIdQuery, Get{Entity}ByIdResponse>
{
    public async Task<Get{Entity}ByIdResponse> HandleAsync(
        Get{Entity}ByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        try
        {
            logger.LogDebug("Retrieving {entity} {Id}", query.{Entity}Id);

            var entity = await dataContext.{Entities}.FirstOrDefaultAsync(e => e.{Entity}Id == query.{Entity}Id, cancellationToken);
            // TODO: map entity to {Entity} model
            var model = /* map entity */;

            if (model is null)
            {
                logger.LogDebug("{Entity} {Id} not found", query.{Entity}Id);
            }

            return new Get{Entity}ByIdResponse(model);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error retrieving {entity} {Id}", query.{Entity}Id);
            throw new InvalidOperationException($"An unexpected error occurred while retrieving the {Entity}");
        }
    }
}
```

### Get List Handler

```csharp
// File: Get{Entities}ListQueryHandler.cs
using ISynergy.Data;
using AspireWorkspace.Models;
using ISynergy.Framework.CQRS.Queries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AspireWorkspace.Domains.Features.{Entities}.Queries.Get{Entities}List;

public sealed class Get{Entities}ListQueryHandler(
    IDataContext dataContext,
    ILogger<Get{Entities}ListQueryHandler> logger)
    : IQueryHandler<Get{Entities}ListQuery, Get{Entities}ListResponse>
{
    public async Task<Get{Entities}ListResponse> HandleAsync(
        Get{Entities}ListQuery query,
        CancellationToken cancellationToken = default)
    {
        // One page per call. The bounds are applied here, so every caller gets the same limits.
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, PagingLimits.MaxPageSize);
        logger.LogDebug("Retrieving page {Page} of {entities} with {PageSize} rows", page, pageSize);

        var totalCount = await dataContext.{Entities}.CountAsync(cancellationToken);
        var skip = (int)Math.Min((long)(page - 1) * pageSize, int.MaxValue);

        var models = await dataContext.{Entities}
            .OrderBy(e => e.Description)
            .ThenBy(e => e.{Entity}Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(e => /* map e to {Entity} model */)
            .ToListAsync(cancellationToken);

        logger.LogDebug("Retrieved {Count} of {Total} {entities}", models.Count, totalCount);

        return new Get{Entities}ListResponse(new Models.{Entity}Page(models, page, pageSize, totalCount));
    }
}
```

### Complex Query with Filters

```csharp
public async Task<Get{Entities}ByFilterResponse> HandleAsync(
    Get{Entities}ByFilterQuery query,
    CancellationToken cancellationToken = default)
{
    var queryable = dataContext.{Entities}
        .Include(e => e.RelatedEntities) // Prevent N+1
        .AsQueryable();

    if (query.Filter1Id.HasValue)
        queryable = queryable.Where(e => e.Filter1Id == query.Filter1Id.Value);

    if (query.StartDate.HasValue)
        queryable = queryable.Where(e => e.CreatedDate >= query.StartDate.Value);

    if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        queryable = queryable.Where(e => e.Description.Contains(query.SearchTerm));

    // Filters narrow the rows; the same page bounds apply as in the list handler.
    var pageSize = Math.Clamp(query.PageSize, 1, PagingLimits.MaxPageSize);
    var skip = (int)Math.Min((long)(Math.Max(1, query.Page) - 1) * pageSize, int.MaxValue);

    var models = await queryable
        .OrderBy(e => e.Description)
        .ThenBy(e => e.{Entity}Id)
        .Skip(skip)
        .Take(pageSize)
        .Select(e => /* map e to {Entity} model */)
        .ToListAsync(cancellationToken);

    return new Get{Entities}ByFilterResponse(models);
}
```

---

## Model Pattern

Read models live in the `AspireWorkspace.Models` project, in the `AspireWorkspace.Models` namespace. Handlers return them; entities never leave the handler.

```csharp
// File: AspireWorkspace.Models/{Entity}.cs
using ISynergy.Framework.Core.Base;

namespace AspireWorkspace.Models;

/// <summary>
/// Read model of the {entity}. Derives from BaseModel so UI bindings receive change notification.
/// </summary>
public class {Entity} : BaseModel
{
    public Guid {Entity}Id { get => GetValue<Guid>(); set => SetValue(value); }
    public string Name { get => GetValue<string>(); set => SetValue(value); }

    public {Entity}(Guid {entity}Id, string name)
    {
        {Entity}Id = {entity}Id;
        Name = name;
    }
}
```

Key rules:
- No "Model" suffix (`{Entity}`, not `{Entity}Model`), and never a `Dto` suffix
- A project of its own. The entities project and the models project never reference each other; a type both need goes to `AspireWorkspace.Common`
- Derives from `BaseModel` when a head binds to it. Request bodies (`Create{Entity}Request`, `Update{Entity}Request`) are sealed records with Data Annotations instead
- Handlers project straight into the model with a constructor call in the query: `.Select(e => new Models.{Entity}(e.{Entity}Id, e.Name))`

---

## Data Access Patterns

### EF Core Primitives (Correct)

```csharp
// Create — named DbSet Add, SaveChanges
var entity = new Entities.{Entity} { {Entity}Id = Guid.NewGuid(), ... };
dataContext.{Entities}.Add(entity);
var rowsAffected = await dataContext.SaveChangesAsync(cancellationToken);

// Read single — named DbSet FirstOrDefaultAsync + map to model
var entity = await dataContext.{Entities}.FirstOrDefaultAsync(e => e.{Entity}Id == id, cancellationToken);
// TODO: map entity to {Entity} model
var model = /* map entity */;

// Read list — one page: named DbSet, OrderBy, then Skip and Take before the projection
var models = await dataContext.{Entities}
    .OrderBy(e => e.Description)
    .ThenBy(e => e.{Entity}Id)
    .Skip(skip)
    .Take(pageSize)
    .Select(e => /* map e to {Entity} model */)
    .ToListAsync(cancellationToken);

// Update — FirstOrDefaultAsync + property mutation (no .Update() needed — change tracker handles it)
var entity = await dataContext.{Entities}.FirstOrDefaultAsync(e => e.{Entity}Id == command.{Entity}Id, cancellationToken);
entity.Description = command.Description;
await dataContext.SaveChangesAsync(cancellationToken);

// Delete — named DbSet FirstOrDefaultAsync, Remove, SaveChanges
var entity = await dataContext.{Entities}.FirstOrDefaultAsync(e => e.{Entity}Id == command.{Entity}Id, cancellationToken);
dataContext.{Entities}.Remove(entity);
await dataContext.SaveChangesAsync(cancellationToken);
```

### NOT Used (Wrong)

```csharp
// WRONG - Extension methods are NOT used in handlers
await dataContext.AddItemAsync<TEntity, TModel>(model, ct);
await dataContext.GetItemByIdAsync<TEntity, TModel, TKey>(id, ct);
await dataContext.UpdateItemAsync<TEntity, TModel>(model, ct);
await dataContext.RemoveItemAsync<TEntity, TKey>(id, ct);

// WRONG - Repositories are NOT used
await _repository.Add(model);
```

---

## Response Patterns

### When to Use Each Response Type

| Scenario | Response Type | Example |
|-|-|-|
| Create | Return ID only | `Create{Entity}Response(Guid {Entity}Id)` |
| Update | Return success | `Update{Entity}Response(bool Success)` |
| Delete | Return success | `Delete{Entity}Response(bool Success)` |
| Get by ID | Wrap nullable Model | `Get{Entity}ByIdResponse({Entity}? {Entity})` |
| List query | Wrap one page of Models | `Get{Entities}ListResponse(Models.{Entity}Page Page)` |
| Aggregate | Return calculated value | `decimal` (total amount) |

---

## Service Registration

```csharp
// File: Extensions/ServiceCollectionExtensions.cs
using ISynergy.Framework.CQRS.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace AspireWorkspace.Domains.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection WithAspireWorkspaceDomainHandlers(
        this IServiceCollection services)
    {
        var assembly = typeof(ServiceCollectionExtensions).Assembly;

        // Register CQRS handlers
        services.AddCQRS().AddHandlers(assembly);

        return services;
    }
}
```

---

## Event-Sourced Domains

Some domains layer event sourcing on top of the standard CQRS pattern. These domains have `Aggregates/` and `Events/` folders alongside `Features/` and use `IAggregateRepository<TAggregate, TKey>` from `ISynergy.Framework.EventSourcing`.

### Project Structure (event-sourced domain)

```
src/AspireWorkspace.Domains/
  Aggregates/
    {Entity}Aggregate.cs           (extends aggregate base, raises events)
  Events/
    {Entity}Events.cs              (domain event records)
  Features/{Entities}/
    Commands/Create{Entity}/
      Create{Entity}CommandHandler.cs   (uses both aggregate repo + EF read model)
    ...
```

### Command Handler Pattern (event-sourced)

```csharp
public sealed class Create{Entity}CommandHandler(
    IDataContext dataContext,
    IAggregateRepository<{Entity}Aggregate, Guid> {entity}Repository,
    ILogger<Create{Entity}CommandHandler> logger)
    : ICommandHandler<Create{Entity}Command, Create{Entity}Response>
{
    public async Task<Create{Entity}Response> HandleAsync(
        Create{Entity}Command command,
        CancellationToken cancellationToken = default)
    {
        // 1. Create aggregate and apply domain method (raises domain event internally).
        var aggregate = new {Entity}Aggregate();
        aggregate.Create(Guid.NewGuid(), command.Prop1, command.Prop2);

        // 2. Append domain events to event store (append-only).
        await {entity}Repository.SaveAsync(aggregate, cancellationToken);

        // 3. Project aggregate state into EF Core read model.
        var entity = new Entities.{Entity}
        {
            {Entity}Id = aggregate.Id,
            Prop1 = aggregate.Prop1,
            Prop2 = aggregate.Prop2
        };
        dataContext.{Entities}.Add(entity);
        await dataContext.SaveChangesAsync(cancellationToken);

        return new Create{Entity}Response(aggregate.Id);
    }
}
```

### Delete Handler Pattern (event-sourced)

```csharp
// 1. Load aggregate from event store (replays history).
var aggregate = await {entity}Repository.LoadAsync(command.{Entity}Id, cancellationToken)
    ?? throw new ResourceNotFoundException("{Entity} not found.");

// 2. Apply delete method (raises domain event).
aggregate.Delete(DateTimeOffset.UtcNow);

// 3. Append event to event store.
await {entity}Repository.SaveAsync(aggregate, cancellationToken);

// 4. Remove from EF read model.
var entity = await dataContext.{Entities}.FirstOrDefaultAsync(e => e.{Entity}Id == command.{Entity}Id, cancellationToken);
if (entity is not null)
{
    dataContext.{Entities}.Remove(entity);
    await dataContext.SaveChangesAsync(cancellationToken);
}
```

### Key Rules for Event-Sourced Domains

- **Event store is append-only** — never update or delete event records.
- **Aggregate is the source of truth** — always load via `IAggregateRepository`, not from the EF read model.
- **EF read model is a projection** — it exists for query performance; it mirrors the aggregate state.
- **Query handlers** remain simple EF-only reads — they do NOT use the aggregate repository.
- **Domain services** (e.g., `{Entity}SchedulingService`) may be injected alongside the aggregate repo for side effects.

---

## Common Pitfalls

### Wrong: Passing Model Objects to Commands

```csharp
// WRONG
public sealed record Create{ChildEntity}Command({ChildEntity} {childEntity}) : ICommand<Create{ChildEntity}Response>;

// CORRECT
public sealed record Create{ChildEntity}Command(
    Guid {Entity}Id,
    string Description,
    decimal Amount
) : ICommand<Create{ChildEntity}Response>;
```

### Wrong: Using Extension Methods for Data Access

```csharp
// WRONG
await dataContext.AddItemAsync<{Entity}, {Entity}Model>(model, ct);
await dataContext.GetItemByIdAsync<{Entity}, {Entity}Model, Guid>(id, ct);
await dataContext.RemoveItemAsync<{Entity}, Guid>(id, ct);

// CORRECT — use named DbSet properties
dataContext.{Entities}.Add(entity);
await dataContext.{Entities}.FirstOrDefaultAsync(e => e.{Entity}Id == id, ct);
dataContext.{Entities}.Remove(entity);
await dataContext.SaveChangesAsync(ct);
```

### Wrong: Flat DTOs as Responses

```csharp
// WRONG - Response with flat properties
public sealed record {Entity}Response(Guid {Entity}Id, string Description, ...);

// CORRECT - Response wraps Model
public sealed record Get{Entity}ByIdResponse({Entity}? {Entity});
public sealed record Get{Entities}ListResponse(Models.{Entity}Page Page);
```

### Wrong: Handler Naming Without Suffix

```csharp
// WRONG
public sealed class Create{Entity}Handler : ICommandHandler<...>
public sealed class Get{Entity}ByIdHandler : IQueryHandler<...>

// CORRECT
public sealed class Create{Entity}CommandHandler : ICommandHandler<...>
public sealed class Get{Entity}ByIdQueryHandler : IQueryHandler<...>
```

### Wrong: Exposing Domain Entities

```csharp
// WRONG - Returns domain entity
public async Task<Entities.{Entity}> HandleAsync(...) { return entity; }

// CORRECT - Returns response wrapping model
public async Task<Get{Entity}ByIdResponse> HandleAsync(...)
{
    var entity = await dataContext.{Entities}.FirstOrDefaultAsync(e => e.{Entity}Id == query.{Entity}Id, ct);
    // TODO: map entity to {Entity} model
    var {entity} = /* map entity */;
    return new Get{Entity}ByIdResponse({entity});
}
```
