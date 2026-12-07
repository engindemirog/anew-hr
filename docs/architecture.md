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
| Localization | Languages and translations (BR-12); in use since spec 0006. Since spec 0021 the server writes product texts too (the CSV export): `IProductTexts` resolves a key through the person's language, the organization's default, then English (BR-12b), over the bundled en/tr texts (`IBundledTexts`) and the organization's translations | Language, Translation, tenant default language |
| Workforce | Core employee record and org chart | Employee, Unit |
| Leave | Leave types, entitlement, requests, approvals, team calendar | LeaveType, LeaveRequest, LeaveBalance |
| Recruiting | Positions, criteria, candidates, applications, stages, decisions | Position, Criterion, Candidate, Application, DecisionPackage |
| CandidateEngine | Criteria extraction, match matrix, interview kit generation (via `IChatClient`) | MatchAssessment, HumanOverride, InterviewKit, Rubric |
| TalentPool | Semantic search, duplicate detection, consent/retention tracking, anonymization | Embeddings, pool membership |
| Reporting | Funnel metrics, transparency report | Read models only — owns no source data |
| Audit | Append-only audit log | AuditLog |
| Integrations | Spec 0024: outbound webhooks — endpoints an Administrator registers, the events queued by the recruiting actions, their delivery by a background worker. The recruiting commands reach it only through the `IWebhookOutbox` port (it adds to their unit of work; the caller saves); only `WebhookDispatcher` (Infrastructure) sends, through the one `IWebhookSender` | WebhookEndpoint, WebhookEvent, WebhookDelivery, endpoint change and attempt records |

## Communication rules

- Inside a module: handlers use their own repositories and business rules.
- Across modules: only through the other module's Application commands/queries (MediatR) or its
  published service interfaces — never its repositories or entities.
- **Identity's published port `IStaffDirectory`** (spec 0008): Recruiting asks whether a user is an
  active Hiring Manager, lists them, and reads full names (id and name only, no e-mail) through it,
  never through `IUserRepository` or the `User` entity.
- AI (spec 0013, ADR-0004): every engine call goes through **one gateway**, `IEngineGateway`
  (`Application/Common/Engine`): the signed-in organization's own set-up and key, instructions as
  system text, the input (`IPromptInput`) as one delimited JSON data block, the answer's JSON schema
  as the response format, at most three attempts of at most 120 s, strict reading, and one audit
  entry per call with no content. The provider is an adapter behind `IEngineProviderAdapter`
  (`Infrastructure/Engine`; Anthropic's official SDK, `AsIChatClient`), per organization (BYO-key).
  No MEAI middleware in this slice: `UseLogging` and `UseOpenTelemetry` can carry prompts; caching
  (`UseDistributedCache`) is its own decision (backlog B-8).
- **The gateway is called outside any database transaction and with no unsaved change pending**
  (spec 0014, B-85): `EngineGateway.RunAsync` refuses at run time (`IUnitOfWork.HasOpenTransaction`,
  `HasPendingChanges`, and an ambient `System.Transactions.Transaction.Current`), so a call of up to
  3 × 120 s never holds a row lock or a connection's transaction. A caller reads what it needs, calls,
  then stores the answer in its own short transaction and re-checks what may have changed meanwhile
  (the converter re-reads the position's status under its row lock). An answer stopped at the output
  limit ends the call without a re-ask (spec 0014, review round 1, M-1).
- **The posting-to-criteria converter lives in Recruiting** (spec 0014): suggestions are proposed
  criteria of a position (`Features/Criteria/Suggestions`, tables `criteria_suggestion_runs`,
  `criteria_suggestions`, `criteria_suggestion_decisions`), because accepting one creates a Recruiting
  criterion (A5). The engine part is only the task (`Common/Engine/Tasks/CriteriaSuggestionTasks`, purpose
  `CriteriaSuggestion`) and its prompt input and answer shape. Storing an answer, accepting, dismissing and
  opening the position queue on the position's row.
- **The match matrix lives in CandidateEngine** (spec 0016): `Domain/CandidateEngine` (`MatchAssessment`,
  `MatchAssessmentRow`, `MatchAssessmentEvidence`, `HumanVerdict`, `HumanVerdictNote`) and
  `Application/Features/MatchAssessments`, tables `match_assessments`, `match_assessment_rows`,
  `match_human_verdicts`, `match_human_verdict_notes` (append-only), `match_assessment_evidence` (sealed
  words, `ON DELETE CASCADE` from `candidate_cvs`) and `match_assessment_runs` (the "already running" claim,
  8-minute takeover). It reads Recruiting only through a read port (`IMatchSubjectReader`, the row rule of
  spec 0008 in its query) and Recruiting's published `IMaskedCvTextReader` (`CvReading.MaskedPagesAsync`);
  the asker's language through Identity's `GetCurrentUserQuery` (A5). **One write path**, `MatchAssessmentRun`:
  conditions → claim → gateway (outside any transaction) → passage check → seal → store in one short
  transaction that holds the application (`FOR SHARE`) and the current CV (`FOR KEY SHARE`) and re-checks
  conditions, criteria revision and CV id → release. Human verdicts: `MatchHumanVerdicts` only. The gateway
  gained an answer check (`IAnswerCheck<TInput>`): an answer type that must also fit its input (coverage,
  lengths) is re-asked like a wrong shape (BR-05).
- **The interview kit lives in CandidateEngine** (spec 0018): `Domain/CandidateEngine` (`InterviewQuestionRun`,
  `InterviewQuestionSuggestion`, `InterviewQuestionSuggestionText`, `InterviewQuestionDecision`, `InterviewKitQuestion`,
  `InterviewKitQuestionRemoval`, `InterviewScorecard`, `ScorecardFinding`, `ScorecardNote`) and
  `Application/Features/InterviewKits`; all tables append-only except `interview_question_suggestion_texts` (sealed
  words, never updated, `ON DELETE CASCADE` from `candidate_cvs`) and `interview_question_claims` (the "already
  running" claim, 8-minute takeover). It reuses the matrix's read port (`IMatchSubjectReader`) and reads the matrix
  only through `MatchAssessmentReading.OpenNewestAsync`. **Write paths:** `SuggestQuestionsFlow` (conditions → claim →
  gateway outside any transaction → filter → seal → short transaction holding the application and the current CV and
  re-checking archive, retention, status, newest assessment and CV → release); `InterviewKitEditing` (decisions and kit
  changes) and `InterviewScorecards`, each under the application's row lock (`FOR NO KEY UPDATE`). Nothing changes a
  stage (A4).
- **The candidate summary is a CandidateEngine read** (spec 0019): `Application/Features/CandidateSummaries`
  (`CandidateSummaryReading`, the pure `SummaryComposer`, `GetCandidateSummaryQuery`); no table, no migration, no write
  path. It reads through the matrix's port (`IMatchSubjectReader`: subject, position, column),
  `MatchAssessmentReading.ViewOfAsync` and the kit repository's `KitQuestionsAsync` / `ShownScorecardsAsync`, and staff names through
  `IStaffDirectory`. It references no gateway, audit log, unit of work, pipeline write path or kit suggestion member
  (`NoSilentStageChangeTests`).
- **CVs live in Recruiting** (spec 0015): `Features/CandidateCvs`, tables `candidate_cvs` (one current CV
  per candidate, unique `(tenant_id, candidate_id)`) and `candidate_cv_records` (append-only). Reading a
  file is `ICvTextExtractor` (`Infrastructure/Documents`, PdfPig and the BCL); sealing is `ICvSealer`
  (`Infrastructure/Security`). **One write path**, `CvAttachment`, reads, masks, seals, stores and records
  a CV, for an upload and for a later import (B-95) alike; reads go through `CvReading`. **Replace deletes
  and inserts:** a replacement is a new `candidate_cvs` row with a **new id**, and the old row is deleted in
  the same transaction; remove deletes the row. So a table that depends on a CV (the match matrix, spec
  0016) references `candidate_cvs.id` with `ON DELETE CASCADE` and its rows go with the CV they were
  made from — such a dependent table therefore cannot itself be append-only (a cascade is a delete); keep
  its history in a separate append-only record without content. Since spec 0016 one engine call reads a CV:
  the match matrix, and only its masked evidence text.
- **Caching:** LLM responses are cached **only** by MEAI `UseDistributedCache` (key includes
  candidate + criterion + prompt template + engine version); nArchitecture's caching behavior is
  not applied to engine requests. To be recorded as an ADR (backlog B-8).
- Engine evaluation runs asynchronously (recommended: Postgres outbox + background worker;
  backlog B-4).
- **The first background worker (spec 0024; B-4 decided for webhooks only):** a Postgres outbox — the event and one
  delivery row per subscribed *Active* endpoint are added in the action's own transaction (`IWebhookOutbox`, reading
  the endpoints `FOR SHARE`), so an action that rolls back queues nothing. `WebhookWorker` (a hosted service, a
  `PeriodicTimer` of 5 s on `TimeProvider`; `Webhooks:Worker:Enabled`, default on) runs `WebhookDispatcher` passes:
  claims under a transaction-scoped advisory lock with a 2-minute lease and a token (at most 8 endpoints and 10
  deliveries per endpoint per pass, 60 attempts per endpoint per minute counted from the shared attempt records; an
  endpoint with a held delivery claimed by no other lane in any process; at most 2 lanes per organization at any time
  across every process, with no exception; endpoints taken in turns per organization, least recently served first,
  1 delivery per pass after a timeout), the sends outside any transaction in one
  lane per endpoint (each only while its lease outlasts one more attempt), and a finish that applies only while the
  token still holds.
  Any number of processes may run it. Engine evaluation keeps B-4 open.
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
- **A3:** LLM provider SDKs (Anthropic, OpenAI, Azure.AI.OpenAI, Ollama clients, …) are referenced **only** from `Infrastructure.Engine` (narrowed by spec 0013: the rest of `Infrastructure` neither); everything else goes through the gateway.
- **A4:** `CandidateEngine` never calls `Recruiting`'s stage-changing commands nor writes `Application.Stage` (BR-01).
- **A5:** No module changes another module's entities or repositories directly.
- **A6:** The audit log is written only via `IAuditLog.Append`; no update/delete path exists (BR-08). Four overloads: a decision with its rationale, appended only by the pipeline's write path; an engine call or set-up change with its engine details, appended only by the gateway and the set-up's management (spec 0013); an export with its counts, appended only by the pipeline's CSV export (spec 0021); an import with its count, appended only by the candidate import (spec 0022). The CSV formula rule (`CsvFormula`) is shared: the export guards a cell with it, the import removes that guard and refuses a name or e-mail that starts with a formula character. Each table is append-only by a trigger named `<table>_append_only` (and `<table>_no_truncate`).
- **A7:** Every tenant-owned entity passes the EF global tenant query filter; `IgnoreQueryFilters` only inside `Tenancy`, with a rationale comment (BR-09). Enforced by `TenantFilterTests` (with a planted self-test); the allowed bypasses, as that test lists them, are four directories in `Persistence/Tenancy`: `SignInDirectory` (sign-in and session lookup, before an organization is known), `SetupLinkDirectory` (setting a password through a one-time setup link, before its user is signed in), `PublicLanguageDirectory` (the anonymous language list and texts, before anyone is signed in) `IntegrationKeyDirectory` (spec 0023: an integration key looked up by its public identifier, unique across the installation, before its organization is known; it answers the key's organization, hash, permissions and dates only) and `WebhookDeliveryDirectory` (spec 0024: the delivery worker, which runs for no organization, claims and finishes due deliveries of every organization; each claim carries its own organization, and every row it reads or writes is named by id with its tenant).
- **A8:** `web/` reaches the backend only via WebAPI (reviewed; no direct DB or service access exists to test).
- **A9 (spec 0013):** the prompt boundary is a type. A prompt input (`IPromptInput`) is sealed and holds only `PromptText`, numbers, `bool`, enums, other prompt inputs and lists of these — no `string`, date, id or domain type, no member named like identity data (an identity stem anywhere in the lower-cased member name, such as name, mail, phone, birth, dob, yob, age, gender, photo, address, national, passport, citizen, idnumber, postcode, postal, zip, religio(n), ethnic, race, marital, marri(ed), pregnan(t), disab(ility), health — the authoritative list is `PromptBoundaryTests.IdentityStems` — apart from ordinary words such as stage, language, usage, trace). An engine task's instructions are fixed product text: `EngineTask`'s constructor is internal and a product task is a `static readonly` field of a static class in `Application/Common/Engine/Tasks`, whose static initializer builds it from literals and calls or reads nothing else — no task is built from interpolated or looked-up text. These rules stop ordinary construction, not deliberate reflection (an internal constructor called through `System.Reflection` is outside what a build rule sees; review catches it). Only the gateway and the adapter port reach Microsoft.Extensions.AI; only the key protector and the adapter reveal a provider key. Enforced by `PromptBoundaryTests`, with planted violations.
- **A10 (spec 0015):** every request, answer and view of the CV feature declares its own `ToString` (no file, file name or text is printed by a log); only `CvAttachment` takes the CV record port or the text extractor; the CV record holds no string or byte member; a Hiring Manager's application view carries the evidence state and its date only. Enforced by `CandidateCvRulesTests`, with planted violations.
- Every command/query declares its roles/operation claims (`ISecuredRequest`), is explicitly marked anonymous (`IAnonymousRequest`), or — since spec 0023 — is an integration request (`IIntegrationRequest`, declaring one `IntegrationPermission`, living in `Features/IntegrationApi`); all three live in `Application/Common/Security` (`docs/security.md`). A request is exactly one kind (`IntegrationRequestTests`, with planted violations). At runtime `IntegrationRequestAuthorizationBehavior` runs first and decides integration requests from the presented key alone (it alone reads `IIntegrationCredential` and sets the scoped `IIntegrationCaller`); then `SecuredRequestAuthorizationBehavior` enforces the staff kinds, with no superuser role, and refuses an integration request whose caller was not verified. `AnewHrDbContext` takes the tenant from the verified integration caller whenever there is one, else from the staff token — never from a route, query or header; and the integration behaviour refuses an integration request that also carries a staff principal (fix round 1, review L-3).

## Deliberately out of scope

Payroll, timekeeping, SGK/official filings (integration point only), shift/overtime planning,
fringe benefits, automatic screening-out/rejection, national ID and health data, emotion
analysis and video interview scoring (`docs/domain.md`, Product). No microservices, no separate
message broker in v1. No e2e browser test suite in v1 (`docs/testing.md`).
