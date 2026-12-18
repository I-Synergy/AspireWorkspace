# Session Context Template (CUSTOMIZE THIS)

**Instructions:** This file ships as a placeholder. Replace the bracketed values and the example
blocks with your project's context, then keep it updated at the end of every session.

# AspireWorkspace Session Context

**Last Updated:** 2026-12-18
**Updated By:** AI Workspace Manager
**Project Version:** [Version]

---

# Session Handoff - 2026-12-18

**Written By:** Claude Code
**Next Session May Use:** Any

## Task Summary
Reviewed the initial implementation on branch `feature/initial-implementation` (11 commits on top of `007563d`, not pushed; HEAD `60df38b`).
- Build of `AspireWorkspace.slnx`: 0 warnings, 0 errors.
- Tests per project: Core 35, Hosting 10, Tool 32 (77 passed, 0 failed).
- `scripts/Run-Sample.ps1` (two sample AppHosts + gateway on 8443, CA only via `--cacert`/own HttpClient): 17/17 PASS on PowerShell 7 and, after a one-line fix, on Windows PowerShell 5.1.
- `ci.yml` read through, not run on GitHub. `scripts/Set-VersionVariables.ps1` and `scripts/New-GitTag.ps1` exist and are tracked.
- Product: per-machine YARP gateway + local endpoint directory (`<name>/<pid>.json`); AppHosts publish Aspire's dynamic endpoints and consumers use stable `https://<service>.dev.localhost` names. Packages: `AspireWorkspace.Core`, `.Hosting` (namespace `Aspire.Hosting`), `.Tool` (`aspire-workspace`: init, start, stop, list, doctor, trust).

## Decisions Made
- **CRL over loopback http** (`http://127.0.0.1:<crlPort>/ca.crl`, default 18443, served by the gateway)
  - **Rationale**: Schannel revocation of the leaf must succeed without `--ssl-no-revoke`.
  - **Alternatives considered**: disabling revocation checks (rejected).
- **CA name-constrained, RSA 3072, 5 years; leaf RSA 2048, 1 year.**
- **Settings precedence**: env > `settings.json` (next to the endpoint directory) > defaults.
- **Liveness** = pid + process start time; newest live entry per name wins.
- **trust / untrust / init --trust ask for confirmation**; nothing was ever run against a real trust store.
- **System.CommandLine 2.0.12.**

## Open Questions
- **OPEN**: make `test-linux` a required check?
- **OPEN**: reviewers on the GitHub environment `production`; optional secret `RELEASE_TOKEN` (PAT, Contents + Workflows) for tagging.
- **OPEN**: review the uncommitted template files (`.ai/`, `.claude/`, `AGENTS.md`, `.gitattributes`) and the `.gitignore` additions; commit them only on the owner's instruction.
- **ASSUMED**: nuget.org trusted publishing policy (owner I-Synergy, glob `AspireWorkspace*`, workflow `ci.yml`, environment `production`) and secret `NUGET_USER` are correct; unverified until the first release run. Prefix reservation on nuget.org not ruled out as an obstacle.
- **ASSUMED**: the template installation once rewrote tracked files (net10.0 -> net11.0, `MSTest.TestFramework` removed from `Directory.Packages.props`, `src/Directory.Build.props`); the implementation agent restored them and the tree is clean now. Re-check after any template upgrade.
- **BLOCKED**: nothing.

## Files Modified
- `scripts/Run-Sample.ps1:128` - `@(Get-Entries 'identity').Count`: a single entry has no `.Count` on Windows PowerShell 5.1, which made check 2 fail there. Uncommitted.
- `.ai/session-context.md` - this handoff.

## Conditional Branches
- **If the tool package still ships `.pdb` files and `System.IO.Hashing.dll` (transitive via Yarp)**: decide whether to strip them before the first release.
- **If the gateway certificate is renewed**: the gateway loads it once; restart the gateway.
- **If the first CI run on GitHub fails at `NuGet/login`**: check the nuget.org policy fields against `ci.yml` and the `NUGET_USER` secret.

## Cross-Document Relationships
- `ci.yml` depends on `global.json` (SDK pin), `scripts/Set-VersionVariables.ps1` and `scripts/New-GitTag.ps1`.
- Version scheme `yyyy.1MMdd.1HHmm` is produced in `ci.yml` and fed to `Set-VersionVariables.ps1`.
- Samples depend on the Hosting extensions; `Run-Sample.ps1` is the only end-to-end test (CI does not run samples: no Aspire CLI/DCP on hosted runners).

## Next Actions (Priority Order)
1. Owner decides: commit the `Run-Sample.ps1` fix and the template files; push the branch / open a PR (never without explicit instruction).
2. First run of `ci.yml` on GitHub (PR), then verify the release path on `main` (environment `production`, trusted publishing).
3. Not verified yet: Linux/macOS, graceful-shutdown cleanup (unit test only), fallback to an older live entry at runtime, `::1` binding, WebSocket/gRPC through the gateway, gateway on port 443 (e2e used 8443), dashboard UI on a Direct-mode failure, the 30 s Direct-mode timeout, `AddDotnetProject` vs `AddProject`. Dashboards are not proxied.
4. Mobile/emulator route (not supported now), cookies across names (theory only).
5. Tidy the Tool package contents; VS Code extension later.

## Files to Load Next Session
- `README.md`, `docs/` - architecture notes and changelog
- `scripts/Run-Sample.ps1` - e2e checks
- `.github/workflows/ci.yml` - build, pack, release

## Work Type for Next Session
Release preparation / verification

## Reason for Session End
Task complete (review of the implementation agent's work); awaiting owner decisions.

## Session Notes
Run the sample with `pwsh` or Windows PowerShell; builds use `MSBUILDDISABLENODEREUSE=1 -nodeReuse:false -p:UseSharedCompilation=false`; run `dotnet test` per project without `--nologo`. Sample run output lands in `.tmp/sample-run/` (gitignored). Nothing was added to any trust store, hosts file or firewall.

---

## Project Overview

**Application Name:** AspireWorkspace
**Purpose:** [What this application does]
**Current Phase:** [Development / Testing / Production]
**Team Size:** [Number of developers]

---

## Architectural Patterns Established

### CQRS Pattern (Updated: YYYY-MM-DD)

- **Commands:** [How commands are structured in this project]
- **Queries:** [How queries are structured]
- **Handlers:** [Handler patterns followed]
- **Reason:** [Why this specific approach]

**Example:**
- **Commands:** Individual parameters only (NOT model objects)
- **Queries:** Named parameters for optional filters
- **Handlers:** Inject DataContext directly (no repository layer)
- **Reason:** Reduces abstraction layers, improves performance, clearer intent

### Data Access Pattern (Updated: YYYY-MM-DD)

- **Pattern:** [How data access is done]
- **Technology:** [ORM/framework used]
- **Transactions:** [How transactions are managed]
- **Reason:** [Why this pattern]

**Example:**
- **Pattern:** EF Core primitives (Add, FirstOrDefaultAsync, Remove, SaveChangesAsync)
- **Technology:** Entity Framework Core 10 with PostgreSQL
- **Transactions:** Implicit per SaveChanges, explicit for multi-operation
- **Reason:** Direct EF Core, no abstraction layers, consistent patterns

---

## User Preferences

### Development Workflow

- **Autonomy level:** [Full autonomy / Ask before major changes / etc.]
- **Progress tracking:** [Real-time updates / Status on request]
- **Testing approach:** [TDD / Tests after implementation / Mixed]
- **Documentation level:** [Comprehensive / API docs only / Minimal]

**Example:**
- **Autonomy level:** Full autonomy - agents have full repo access, execute without asking
- **Progress tracking:** Real-time updates to progress files required
- **Testing approach:** MSTest + Moq + Reqnroll, comprehensive test coverage
- **Documentation level:** XML docs on all public APIs, architecture diagrams for complex flows

### Communication Style

- **Formality:** [Direct and concise / Detailed / Encouraging]
- **Clarifications:** [Ask before starting / Proceed with assumptions / etc.]
- **Status updates:** [Automatic / On request / etc.]
- **Error reporting:** [Immediate with context / Summary at end]

**Example:**
- **Formality:** Direct and matter-of-fact, no sycophancy
- **Clarifications:** Ask before starting major work if ambiguous
- **Status updates:** Automatic real-time progress tracking
- **Error reporting:** Report all issues immediately with context

### Code Style Preferences

- **Immutability:** [Records preferred / Classes / Mixed]
- **Expression-bodied members:** [Use extensively / Sparingly]
- **Null handling:** [Nullable reference types enabled / Optional]
- **Comments:** [For complex logic only / Extensive / Minimal]

---

## Domain-Specific Knowledge

### {Domain} (Reference Implementation)

**Status:** [Complete / In Progress / Planned]
**Location:** [`src/AspireWorkspace.Domains/Features/{Entities}/`]
**Use As Template:** [Yes / No]

**Key Learnings:**
- [Pattern or decision 1]
- [Pattern or decision 2]
- [Pattern or decision 3]

**Example:**

### {Domain} (Reference Implementation)

**Status:** Complete and production-ready
**Location:** `src/AspireWorkspace.Domains/Features/{Entities}/`
**Use As Template:** Yes - all future domain implementations should follow this pattern

**Key Learnings:**
- Command handlers validate at entry, use guard clauses
- Queries use named parameters for flexible filtering
- Manual entity-to-model mapping in handlers
- Integration tests cover all endpoints
- BDD scenarios document complex business rules

---

## Known Issues & Workarounds

### Issue 1: [Description]

- **Issue:** [What the problem is]
- **Status:** [Working / Blocked / Resolved]
- **Workaround:** [How it's currently handled]
- **Long-term solution:** [Planned fix]

**Example:**

### Issue 1: EF Core Eager Loading Performance

- **Issue:** N+1 queries when loading an {entity} with its {childEntities}
- **Status:** Resolved
- **Workaround:** Added explicit `.Include(b => b.{ChildEntities})` to all {entity} queries
- **Long-term solution:** Consider projection to DTOs with specific includes per use case

---

## Blocked Paths (Do Not Retry)

**Document approaches that were tried and don't work:**

### [Technology/Approach Name]

- **❌ WRONG:** [What doesn't work]
- **✓ CORRECT:** [What works instead]
- **Reason:** [Why the wrong approach failed]
- **Documented:** [Date]

**Example:**

### FluentValidation for Command Validation

- **❌ WRONG:** Using FluentValidation for command validation
- **✓ CORRECT:** Use Data Annotations + IValidatableObject
- **Reason:** Data Annotations integrate better with ASP.NET Core model binding, simpler approach, one less dependency
- **Documented:** 2025-02-01

---

## Reference Implementations

**Which implementations serve as templates:**

### Feature Implementation Patterns

1. **{Domain}.{Entity}** - [What pattern it demonstrates]
2. **{Domain}.{Entity}** - [What pattern it demonstrates]

**Example:**

### Feature Implementation Patterns

1. **{Domain}.{Entity}** - Complete CRUD with all operations, full test coverage, comprehensive documentation
2. **{Domain2}.{Entity}** - Demonstrates soft-delete pattern and audit logging
3. **{Domain3}.{Entity}** - Shows aggregate root with child entities (`{ChildEntities}`)

**Pattern to Follow:**
Copy {Domain}.{Entity} structure exactly - proven and working in production.

---

## Decisions Made

**Document significant decisions for reference:**

### Decision: [Decision Name] (Date: YYYY-MM-DD)

**Context:** [What was the situation]
**Options Considered:**
1. [Option 1] - [Pros/Cons]
2. [Option 2] - [Pros/Cons]

**Decision:** [What was chosen]
**Rationale:** [Why it was chosen]
**Impact:** [How it affects the project]

**Example:**

### Decision: Use Mapster Over AutoMapper (Date: 2025-01-15)

**Context:** Need object mapping between DTOs and entities

**Options Considered:**
1. AutoMapper - Widely used, mature, convention-based
2. Mapster - Performance-focused, explicit configuration
3. Manual mapping - Full control, most verbose

**Decision:** Use Mapster for all object mapping

**Rationale:**
- Better performance (compile-time code generation)
- Explicit configuration makes mappings testable and discoverable
- Smaller dependency footprint

**Impact:**
- All domains must use Mapster
- Mapping configurations in {Entity}MappingConfig.cs
- Team needs to learn Mapster (documentation added to wiki)

---

## Current Sprint/Iteration

**What we're working on now:**

**Sprint:** [Sprint number/name]
**Dates:** [Start - End]
**Goals:** [Sprint goals]

**Completed:**
- [x] [Completed item 1]
- [x] [Completed item 2]

**In Progress:**
- [ ] [In progress item 1]
- [ ] [In progress item 2]

**Planned:**
- [ ] [Planned item 1]
- [ ] [Planned item 2]

---

## Recent Changes

**Track recent significant changes:**

### [Date] - [Change Description]

**What Changed:** [Specific changes]
**Why:** [Reason for change]
**Impact:** [How it affects development]
**Migration Required:** [Yes/No - if yes, what]

**Example:**

### 2025-02-15 - Switched from Swashbuckle to Microsoft.AspNetCore.OpenApi

**What Changed:** Replaced Swashbuckle with Microsoft's official OpenAPI package
**Why:** Microsoft's package is now mature and officially supported
**Impact:** All existing Swagger configurations need updating, documentation approach unchanged
**Migration Required:** Yes - update all endpoint WithOpenApi() calls

---

## Integration Points

**External services and how we integrate:**

| Service | Purpose | Auth Method | Error Handling |
|---------|---------|-------------|----------------|
| [Service] | [What it does] | [How we auth] | [How we handle errors] |

**Example:**
| Service | Purpose | Auth Method | Error Handling |
|---------|---------|-------------|----------------|
| SendGrid | Email delivery | API Key | Retry 3x exponential backoff, fallback to SMTP |
| Stripe | Payment processing | OAuth2 | Circuit breaker, log failures, manual retry |

---

## Next Session Checklist

**For the next session (Claude Code or GitHub Copilot) to read:**

1. **Current Focus:** Issue #53 is fixed on the working tree (orchestrator.md no longer pins an agent inventory; validate-adapters TEST 9 and validate-upgrade-script TEST 13 guard it). Next: review and commit it.
2. **Blockers:** None.
3. **Recent Decisions:** The agent inventory belongs to the project, not to a template-owned file, so `agents:` is omitted rather than generated.
4. **Patterns Changed:** None.
5. **Written By:** GitHub Copilot on 2026-11-19

**Example:**

1. **Current Focus:** Implement {Domain2} domain following the {Domain} reference pattern
2. **Blockers:** Waiting for {Domain2} API schema approval from the product team
3. **Recent Decisions:** Decided to use soft-delete for {Domain2} (see Decision log above)
4. **Patterns Changed:** None - continue following established patterns
5. **Written By:** Claude Code on 2026-04-19

---

**Remember:** Update this file at the end of every session with new learnings, decisions, and context. This is the shared AI context — readable and writable by Claude Code and GitHub Copilot.
