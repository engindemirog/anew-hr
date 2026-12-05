# Architecture

> The architecture decided at bootstrap (2026-12-04). Agents read this file before planning.

## System overview

ANEW HR is a **modular monolith** on **.NET 10**, built on the **nArchitecture** template
(Kodlamaio's open-source Clean Architecture + CQRS: pipeline behaviors for validation, caching,
logging, transaction and authorization; repository and dynamic query infrastructure). One
deployable backend, a **React** front end, **PostgreSQL + pgvector**, shipped as **Docker**
images for both multi-tenant SaaS and self-host. The whole AI layer goes through
**Microsoft.Extensions.AI** (MEAI) abstractions — never a provider SDK directly.
Why: the contributor pool already knows nArchitecture; its pipeline behaviors keep cross-cutting
concerns central instead of repeated per PR; one deployable keeps self-host simple.

```
src/
  Core/                    NArchitecture.Core.* (NuGet) — template infrastructure, not modified here
  AnewHr.Domain/           entities, value objects, domain rules — depends on nothing
  AnewHr.Application/      Features/<Module>/{Commands,Queries,Rules,...} + service interfaces
  AnewHr.Persistence/      EF Core, repositories, migrations, tenant query filters
  AnewHr.Infrastructure/   MEAI provider registration, e-mail, CV parsing, embeddings, files
  AnewHr.WebAPI/           controllers, authentication, DI composition
web/                       React application
tests/                     see docs/testing.md
```

## Modules / components and ownership

Each module is a folder under `Application/Features/` (and matching Domain/Persistence parts).

| Module | Single responsibility | Owns |
|---|---|---|
| Tenancy | Tenant lifecycle and isolation | Tenant, tenant settings (retention policy, LLM provider config) |
| Identity | Authentication, users, roles, operation claims | User, Role, OperationClaim, refresh tokens, OTP |
| Localization | Languages and translations (BR-12); in use since spec 0006 | Language, Translation, tenant default language |
| Workforce | Core employee record and org chart | Employee, Unit |
| Leave | Leave types, entitlement, requests, approvals, team calendar | LeaveType, LeaveRequest, LeaveBalance |
| Recruiting | Positions, criteria, candidates, applications, stages, decisions | Position, Criterion, Candidate, Application, DecisionPackage |
| CandidateEngine | Criteria extraction, match matrix, interview kit generation (via `IChatClient`) | MatchAssessment, HumanOverride, InterviewKit, Rubric |
| TalentPool | Semantic search, duplicate detection, consent/retention tracking, anonymization | Embeddings, pool membership |
| Reporting | Funnel metrics, transparency report | Read models only — owns no source data |
| Audit | Append-only audit log | AuditLog |

## Communication rules

- Inside a module: handlers use their own repositories and business rules.
- Across modules: only through the other module's Application commands/queries (MediatR) or its
  published service interfaces — never its repositories or entities.
- **Identity's published port `IStaffDirectory`** (spec 0008): Recruiting asks whether a user is an
  active Hiring Manager, lists them, and reads full names (id and name only, no e-mail) through it,
  never through `IUserRepository` or the `User` entity.
- AI: `IChatClient` / `IEmbeddingGenerator` come from DI and enter Application through service
  interfaces; engine calls live in handlers. MEAI middleware: `UseDistributedCache`,
  `UseOpenTelemetry`, `UseFunctionInvocation`, `UseLogging`. Provider (Azure OpenAI / OpenAI /
  Ollama) is configuration, per tenant (BYO-key).
- **Caching:** LLM responses are cached **only** by MEAI `UseDistributedCache` (key includes
  candidate + criterion + prompt template + engine version); nArchitecture's caching behavior is
  not applied to engine requests. To be recorded as an ADR (backlog B-8).
- Engine evaluation runs asynchronously (recommended: Postgres outbox + background worker;
  backlog B-4).
- `web/` talks to the backend only through the WebAPI (`/api/v1/...`).
- **Database identities (ADR-0003, spec 0012):** the serving product connects only as the
  **application identity** (`ConnectionStrings:AnewHr`): data rights on ordinary tables, read and add
  only on append-only tables (a trigger named `<table>_append_only`), no ownership, no schema change.
  Schema changes run only as the **owner identity** (`ConnectionStrings:AnewHrMigrations`) in the
  migration run (`Persistence/Services/DatabaseMigrator`): pending migrations, then
  `DatabaseRights` re-applies the application identity's rights and default rights, outside the
  migration history. The run happens at start-up (`Database:MigrateOnStartup`) or alone as
  `dotnet AnewHr.WebAPI.dll migrate`. `DatabaseIdentityCheck` refuses the start when the product's
  identity holds more (`docs/security.md`, Database identities).

## Forbidden dependencies (make them testable)

Asserted by ArchUnitNET (rules in `tests/AnewHr.ArchitectureTests/ArchitectureRules.cs`, fast profile). Each rule also has a self-test that plants a violation and expects it reported, so a rule that cannot fail is caught.

- **A1:** `Domain` references no other project layer (`Application`, `Persistence`, `Infrastructure`, `WebAPI`).
- **A2:** `Application` references neither `Persistence`, `Infrastructure` nor `WebAPI` — interfaces only.
- **A3:** LLM provider SDKs (OpenAI, Azure.AI.OpenAI, Ollama clients, …) are referenced **only** from `Infrastructure`; everything else uses `IChatClient` / `IEmbeddingGenerator`.
- **A4:** `CandidateEngine` never calls `Recruiting`'s stage-changing commands nor writes `Application.Stage` (BR-01).
- **A5:** No module changes another module's entities or repositories directly.
- **A6:** The audit log is written only via `IAuditLog.Append`; no update/delete path exists (BR-08).
- **A7:** Every tenant-owned entity passes the EF global tenant query filter; `IgnoreQueryFilters` only inside `Tenancy`, with a rationale comment (BR-09). Enforced by `TenantFilterTests` (with a planted self-test); the allowed bypasses, as that test lists them, are three directories in `Persistence/Tenancy`: `SignInDirectory` (sign-in and session lookup, before an organization is known), `SetupLinkDirectory` (setting a password through a one-time setup link, before its user is signed in) and `PublicLanguageDirectory` (the anonymous language list and texts, before anyone is signed in).
- **A8:** `web/` reaches the backend only via WebAPI (reviewed; no direct DB or service access exists to test).
- Every command/query declares its roles/operation claims (`ISecuredRequest`) or is explicitly marked anonymous (`IAnonymousRequest`, `Application/Common/Security`; `docs/security.md`). At runtime `SecuredRequestAuthorizationBehavior` enforces the same, with no superuser role.

## Deliberately out of scope

Payroll, timekeeping, SGK/official filings (integration point only), shift/overtime planning,
fringe benefits, automatic screening-out/rejection, national ID and health data, emotion
analysis and video interview scoring (`docs/domain.md`, Product). No microservices, no separate
message broker in v1. No e2e browser test suite in v1 (`docs/testing.md`).
