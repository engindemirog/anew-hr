# Security

> Baseline rules agents must honor in every plan and review. Sensitive areas S1–S7 are listed in
> `docs/domain.md`.

## Secrets
- Secrets never enter the repo, specs, prompts, or chat. `.env` is gitignored; provide `.env.example`.
- Agents never print secret values, even when debugging.
- Development secrets: `dotnet user-secrets` and `.env` (both outside git). The local database
  connection string, for example:
  `dotnet user-secrets set ConnectionStrings:AnewHr "Host=localhost;Port=5432;Database=anewhr;Username=…;Password=…" --project src/AnewHr.WebAPI`.
  No credential, not even a local placeholder, is committed. The access-token signing key likewise:
  `dotnet user-secrets set Auth:SigningKey "<at least 32 random bytes>" --project src/AnewHr.WebAPI`;
  in production an environment variable (`Auth__SigningKey`). The app refuses to start without one.
  The second-factor secret key (spec 0004) the same way, as 32 random bytes in base64:
  `dotnet user-secrets set Auth:SecretKey "$(openssl rand -base64 32)" --project src/AnewHr.WebAPI`;
  in production `Auth__SecretKey`. The app refuses to start without it. Keep it apart from database
  backups: with both, the authenticator secrets can be read. Losing it switches every second factor
  off in effect (codes can no longer be checked), so back it up like the database itself.
- **BYO-key LLM keys** (spec 0013, ADR-0004): each organization's Administrator sets up its own
  provider key (Administrator only; another organization never sees or uses it, S4, S5). It is stored
  **encrypted** in the database: AES-256-GCM under a subkey derived from `Auth:SecretKey` by HKDF
  (info `llm-provider-keys`), the organization id as authenticated data, as `k1.` + base64. A dump
  alone reveals no key; a value copied to another organization does not decrypt (a rejected key,
  without reaching the provider). Losing `Auth:SecretKey` loses the stored provider keys too: an
  Administrator enters them again. Not ASP.NET Data Protection (a second secret store); a KMS for
  SaaS and rotation are backlog B-76, B-19.
- A provider key never appears in a response, log line (any level, MVC Trace included), exception,
  audit entry or telemetry — only its last 4 characters are shown, and answers of the set-up carry
  `Cache-Control: no-store`. Means: `ToString` overrides on every carrier (`ProviderApiKey`,
  commands, requests), SDK exceptions rewrapped by reason only, the provider SDK's OpenTelemetry
  off, its HttpClient without logging handlers, no Microsoft.Extensions.AI logging or telemetry
  middleware; proven by a Trace-level log capture (EngineProviderSecrecyTests).
- Secret scanning with **gitleaks** (container `zricethezav/gitleaks`, committed history) runs in
  `scripts/check` (full profile; it needs Docker, like the integration tests).
- Packages come only from nuget.org (`nuget.config` clears machine-wide sources).

## Input & output
- Validation at the boundary: every command/query that carries input has a FluentValidation validator (nArchitecture
  validation behavior). The current `TenantId` comes from the authenticated token, never from the
  request body.
- **File uploads (CVs):** size limit, type allow-list (PDF, DOCX, TXT) checked by content
  signature, stored outside the web root; parsing behind a service interface.
- **Prompt injection:** CV text enters the prompt as delimited *data*, separated from
  instructions. Engine output is read only through its schema (BR-05), and no engine output
  triggers an action (BR-01) — an injection can at most distort a label, whose evidence a human sees.
- **Prompt boundary (spec 0013, A9):** every engine call goes through the one gateway
  (`IEngineGateway`); its input is a prompt input type (`IPromptInput`) that may hold only
  `PromptText` (made by named factories for listed sources: posting text, criterion text, criterion
  note), numbers, `bool`, enums and lists of these. No `string`, date, id or entity, and no member
  named like identity data (name, e-mail, phone, consent, birth, age, gender, photo, …): the build
  fails. Name, age, gender, contact data and photo never reach the LLM (S2, S7). Instructions go as
  system text; the input as one delimited JSON data block; the answer is read only if it is exactly
  the task's schema (at most two re-asks, then *Engine unavailable*).
- **Error responses** (ProblemDetails) never contain stack traces, SQL, personal data, or the
  existence of another tenant's data — cross-tenant access returns **404**, not 403.
- **Translations (spec 0006)** are untrusted input from a privileged user. They are stored as
  given and rendered **as text only**: React escapes them, there is no `dangerouslySetInnerHTML` (an
  ESLint rule refuses it) and no `<Trans>` with markup. The server checks the length (at most 1000)
  and that the placeholders equal those of the English original.
- **Logs** contain no personal data; candidates appear by business id (`A-NNNN`) only. The audit
  log (S6) is separate from application logs.

## AuthN / AuthZ
- **Staff (spec 0002):** e-mail + password; one login per e-mail across the installation.
  - **Passwords:** 12–128 characters, no composition rules; hashed with ASP.NET Core
    `PasswordHasher<T>` (PBKDF2-HMAC-SHA512, salted, versioned). nArchitecture `HashingHelper` (one
    HMAC pass) is not used for passwords. A password is never returned, logged or stored readable.
  - **Lock:** 5 consecutive failed sign-ins per e-mail address (whether or not it exists) lock it
    for 15 minutes; a wrong password and an unknown e-mail get the same answer and the same work.
  - **Access token:** HS256 JWT, 15 minutes, claims `sub`, `tid` (tenant), `sid` (session), `role`;
    held in memory by the web app only.
  - **Session token:** 32 random bytes, stored only as a SHA-256 hash, sent only in an `HttpOnly;
    Secure; SameSite=Strict` cookie scoped to `/api/v1/auth`. Single-use: continuing the session
    replaces it; presenting a replaced token ends the whole session (theft signal). A session
    unused for 7 days has ended. Signing out ends this device's session only.
  - **Second factor (spec 0004):** time-based one-time codes (RFC 6238: HMAC-SHA-1, 6 digits,
    30 s) from a standard authenticator app. **Mandatory for `Admin` and `HrManager`**, optional for
    the other roles (My security).
    - After the password, a person whose second step is due gets a **pending session**: no session
      cookie, a 5-minute limit, and an access token that reaches only the requests marked
      `ISecondFactorStepRequest` for its stage (the code step or enrolment, and sign-out); everything
      else answers 403 `auth.second-factor-required`. The stage is read from the stored session.
    - A code is accepted at its time step or one either side, and **once**: the newest accepted
      step is stored and only a newer one passes (one conditional update).
    - **Wrong codes count on the sign-in lock** (5 failures, 15 minutes, per e-mail). A correct
      password whose code is due takes back its own attempt but does not end the series; only a
      completed sign-in does.
    - **Secret at rest:** AES-256-GCM with `Auth:SecretKey` (outside the database), the user id as
      authenticated data, stored as `k1.` + nonce, ciphertext and tag. The secret is shown once,
      during enrolment (`Cache-Control: no-store`), and never again.
    - **Recovery codes:** 10 per enrolment, 50 random bits each (Crockford base32), shown once,
      stored as HMAC-SHA-256 under a key derived from `Auth:SecretKey` (HKDF-SHA-256, info
      "recovery-codes") over user id ‖ code — 50 bits are too few for a plain hash, so the database
      alone must not reveal them — single-use (one conditional update). After losing the phone they are the person's own way back
      in; without them, an Administrator's reset is (spec 0007).
    - Switching off needs a current code, counts wrong codes toward the lock, deletes the recovery
      codes, and is refused for the mandatory roles.
    - **Enrolment is trust on first use:** whoever first signs in with an Admin or HR Manager password
      enrols the second factor, so a password leaked before that first sign-in is enough to claim it.
    - Known risk (backlog B-21): switching the second factor on needs only a live session, not the
      password again, so a hijacked session of an optional role could enrol its own authenticator.
      An Administrator's reset (spec 0007) removes such an authenticator after the fact.
    - **Administrator reset (spec 0007):** only an Administrator resets another user's second factor,
      never their own; a user of another organization answers 404 `not-found`. One transaction takes
      the organization lock, re-checks that the actor is still an active Administrator, deletes the
      second factor only while it is on (one conditional statement; off or pending answers 409
      `second-factor.off`, so two parallel resets reset once), then the recovery codes, then holds
      the user row and ends every session of the user, and appends one `SecondFactorReset` change
      record. Its lock order is organization, second factor, recovery codes, user, sessions. An
      Administrator or HR Manager enrols again at the next sign-in, which reopens the trust-on-first-use
      window above: reset when the person is ready to sign in. No fresh code of the Administrator is
      asked (a reset lets nobody in without the person's password). An organization's only
      Administrator who lost both phone and codes has no way back in the product yet (backlog B-37). A code step in flight during a reset may count one wrong code toward the 15-minute sign-in lock, and its session ends anyway.
- **User management (spec 0005):** only an Administrator adds users, changes roles, deactivates,
  reactivates and issues setup links; any other role gets 403, and a user id of another
  organization answers 404 `not-found` exactly as an unknown id does (BR-09).
  - **Invited and deactivated users** cannot sign in: they get the wrong-password answer, the same
    dummy-hash work, and count toward the lock.
  - **Setup link:** 32 random bytes (base64url), stored only as a SHA-256 hash, shown once to the
    Administrator (`Cache-Control: no-store`). The secret travels in the URL **fragment**
    (`/set-password#t=…`), which reaches no server log, and in the POST body. One conditional update
    uses it at most once: unused, not replaced, under 72 hours old, and its user still invited. A
    new link, or a deactivation, replaces the unused ones. Every failure answers the same
    `setup-link.invalid`.
  - **Role change and deactivation end every session** of that user at once (one statement); the
    session-live check of every request refuses them, and the next sign-in carries the new role.
  - **Last Administrator:** a role change or deactivation takes the organization's row lock
    (`SELECT … FOR UPDATE` on the tenant) before it reads the user, then counts the other active
    Administrators and re-checks that the actor is still one. Two Administrators acting at once are
    serialized, so the organization never loses its last one.
  - **Record of changes (S6):** adding a user, issuing a link, setting a password through a link,
    a role change, a deactivation, a reactivation and a second-factor reset (spec 0007) each append one `user_change_records` row
    (actor, time, user, kind, old and new role) in the same transaction. The code can only append,
    and a database trigger refuses `UPDATE`, `DELETE` and `TRUNCATE` on the table. No record holds a
    password or a link. The trigger does not stop the table owner, which can disable it; the app connects as that owner
    today, and a separate least-privilege app role is the remedy (backlog B-35).
  - Forgotten passwords of active users have no flow yet (backlog B-25).
- **Candidates:** a separate flow from staff authentication; its shape is decided in the ATS spec
  (backlog B-1, recommended: form + one-time magic link, no password).
- **Default deny:** every command/query declares its roles/operation claims (`ISecuredRequest`);
  an architecture test fails on a handler that declares none. Explicitly marked anonymous
  endpoints (application form, login) are the only exception.
- Authorization is enforced in the **Application pipeline** by our own
  `SecuredRequestAuthorizationBehavior`: no session → 401, role not listed → 403, neither secured nor
  anonymous → refused. **No role is a superuser**: nArchitecture `AuthorizationBehavior` (which lets
  the claim `Admin` pass every request) is not registered. Controller attributes are a second line only.
- **Languages (spec 0006):** two requests are anonymous on purpose, because Setup and Sign in
  show them: the organization's languages (`GET api/v1/languages`) and an added language's texts
  (`GET api/v1/languages/{tag}/texts`). They return language names and product texts only, nothing
  personal. Before sign-in they read the installation's organization, the one setup made, through
  `Persistence/Tenancy/PublicLanguageDirectory` (A7). Everything else about languages is for
  Administrators only, and an architecture test pins each request's roles.
- **Positions (spec 0008):** HR Specialists and HR Managers write positions up, edit drafts and open,
  close and reopen them; a Hiring Manager only reads; Administrators and Employees get 403.
  `PositionRolesTests` pins each request's roles. The **Hiring Manager row rule** sits in the
  repository query (`PositionVisibility` → `PositionScope`): a Hiring Manager reads only positions
  naming them, and every other position answers 404 `not-found`, exactly as an unknown id or one of
  another organization does. An architecture test makes every handler that reads positions go
  through `PositionVisibility`.
  - **Lost updates:** edits and status changes carry the `version` (PostgreSQL `xmin`) the screen was
    loaded with; an older one answers 409 `positions.changed` and changes nothing.
  - **Business ids** come from one atomic upsert on `position_number_counters` inside the creating
    transaction, tenant written explicitly (raw SQL skips the tenant filter); a rollback gives the
    number back.
  - **Record of changes:** creating, editing, opening, closing and reopening each append one
    `position_change_records` row (actor, time, position, kind, old and new status) in the same
    transaction; no free text. A trigger refuses `UPDATE`, `DELETE` and `TRUNCATE` (B-35 applies).
  - **Posting text** is kept exactly as written and shown as a text node, never as markup.
- **Criteria (spec 0009):** HR Specialists and HR Managers add, edit, move and remove the criteria of
  a **draft** position; a Hiring Manager reads the criteria of own positions only through
  `GetPosition` (the same `PositionVisibility` row rule, so no second query to guard); Administrators,
  Employees and Hiring Managers get 403 on every write. `CriteriaRolesTests` pins each command's roles.
  - **Lookups** go through the loaded position: a criterion of another position, another
    organization, or one already removed answers 404 `not-found` like an unknown id, and nothing changes.
  - **Lost updates and races:** each change carries the position `version`, takes the position row
    with `SELECT … FOR UPDATE` (tenant written explicitly), checks the version, and saves in one
    transaction with `criteria_revision + 1` under the `xmin` check. A criteria change, a position
    edit and opening therefore serialize on that one row; the loser answers 409 `positions.changed`
    or `positions.not-draft`. Lock order: position `FOR UPDATE` → criteria → record. The inserts also
    take `FOR KEY SHARE` on the rows their foreign keys reference: adding a criterion on the
    organization's `tenants` row, and every record on the actor's `users` row. So the full order is
    position `FOR UPDATE` → tenant `KEY SHARE` → user `KEY SHARE`. A criteria change waits while an
    organization or user row is held `FOR UPDATE` (AdministratorGuard, languages), but it cannot cycle:
    key-share locks are compatible with each other, and no path that holds an organization or user row
    `FOR UPDATE` then waits for a position or criteria row (spec 0009, review round 1, Low-2; review
    round 2, Info-A).
  - **Record of changes:** every change appends one `criterion_change_records` row (actor, time,
    position, criterion, kind, type and place before and after) in the same transaction; no free
    text. A trigger refuses `UPDATE`, `DELETE` and `TRUNCATE` (B-35 applies).
  - **Criterion text and note** are shown as text nodes, never as markup.
- **Candidates and applications (spec 0010):** HR Specialists and HR Managers record candidates, record
  consent changes, add candidates to positions and read candidates; Hiring Managers, Administrators
  and Employees get 403 on every candidate request, before any lookup. A position's applications
  (`GET positions/{id}/applications`) are for HR and Hiring Managers, read through
  `PositionVisibility`: a position not naming the Hiring Manager answers 404 exactly as an unknown
  one. `CandidateRolesTests` pins the roles.
  - **Masking is server-side, for every role (S2, BR-04):** the applications query projects straight
    into `MaskedApplicationView` (id, candidate business id, stage, masked, applied time); only the
    business id is read from the candidate row. `MaskedViewTests` refuses a member named like a name,
    e-mail, phone or other contact data in the view or anything it holds (planted self-test), and an
    integration test checks the raw JSON for HR and the Hiring Manager.
  - **Personal data** (name, e-mail, phone) lives only in the `candidates` row. Change records hold
    ids, kinds, consent statuses and the stage: no string and no date the candidate gave. Logs name a
    candidate by business id only; requests, commands and answers carrying personal data or the
    consent date override `ToString`, so MVC's Trace log of action arguments prints no value. A 400
    names the refused fields with codes and never echoes a value.
  - **Business ids** come from one atomic upsert on `candidate_number_counters` inside the creating
    transaction, tenant written explicitly; a rollback gives the number back.
  - **Lost updates:** a consent change carries the candidate's `version` (`xmin`); an older one
    answers 409 `candidates.changed` and changes nothing.
  - **Add vs close:** adding takes `SELECT status … FOR SHARE` on the position (tenant explicit),
    refuses unless `Open`, then runs `INSERT … ON CONFLICT (tenant, candidate, position) DO NOTHING
    RETURNING` (no row: 409 `applications.already-applied`). A close waits for the share lock, and a
    waiting add re-reads a committed close. `FOR SHARE` does not change `xmin`, so an add never
    invalidates an open position view. Lock order: position `FOR SHARE` → insert (`FOR KEY SHARE` on
    tenant, candidate, position, user) → record. No path locks a candidate and then a position.
    A status change (open, close, reopen) holds the position `FOR UPDATE` first and reads the clock
    only then, so a close that waited for an add is never stamped before that application's time
    (plan 0010, A-8).
  - **Record of changes:** recording a candidate and each consent change append one
    `candidate_change_records` row, adding an application one `application_change_records` row, in
    the same transaction. Triggers refuse `UPDATE`, `DELETE` and `TRUNCATE` (B-35 applies).
  - **Names and titles** are shown as text nodes, never as markup.
- **Pipeline and audit log (spec 0011, S1, S6):** moves, archives and restores are for HR Specialists
  and HR Managers; the pipeline (`GET positions/{id}/pipeline`) and an application
  (`GET applications/{id}`) are for HR and Hiring Managers, read through `PositionVisibility` (another
  position's answers 404 exactly as an unknown one). Administrators and Employees get 403 before any
  lookup; another organization's ids answer 404 to every role and action. `PipelineRolesTests` pins
  the roles.
  - **One write path:** `PipelineDecisions` is the only caller of `JobApplication.Move/Archive/Restore`
    (through the three handlers) and the only user of `IAuditLog`; `NoSilentStageChangeTests` proves it
    with a planted self-test. In one transaction it locks the application row
    (`SELECT … FOR UPDATE`, tenant explicit), finds it in the person's scope, checks the version the
    screen sent (`xmin`; 409 `applications.changed`), reads the clock, decides, appends one
    `audit_log_entries` row and its `audit_rationales` row, and saves; the `xmin` check on save is the
    backstop. A refusal writes nothing. Lock order: application `FOR UPDATE` → inserts (`FOR KEY SHARE`
    on tenant, actor user, application). Audit entries have no foreign key to the candidate or the
    position, so a decision never waits on a position's status change.
  - **Append-only:** triggers refuse `UPDATE`, `DELETE` and `TRUNCATE` on both audit tables (B-35
    applies). Entries are ordered by an identity `sequence`, so two in the same instant keep their order.
  - **No free text or personal data in an entry:** ids, the candidate business id (a `CHECK` against
    `^A-[0-9]{4,10}$`), action, stages, reason and time. The rationale is user content: kept in its own
    row, never logged (requests, commands and views override `ToString`), rendered as a text node. The
    decision log line names the candidate by business id only.
  - **Masking (S2):** the pipeline and application views carry the business id and "masked" only;
    moving to *Interview* unmasks nothing. `MaskedViewTests` covers the new views (the history's actor
    is a member of staff, allowed by name).
- **Row-level rules:** a Hiring Manager sees only own positions (spec 0008, above); an Employee only own record —
  written in BusinessRules and tested.
- **Unmask** requires its own permission and is audited (BR-04).

## Dependencies
- A new NuGet or npm dependency is listed **with its justification in the spec's plan** and is
  accepted with the plan approval.
- **Licenses:** MIT, Apache-2.0, BSD, MPL-2.0 accepted; GPL, AGPL and commercial licenses rejected
  (e.g. FluentAssertions 8+ is commercial — use Shouldly).
- **Maintenance:** a release within the last 12 months.
- **CVEs:** `dotnet list package --vulnerable --include-transitive` and `pnpm audit --audit-level high`
  run in the full profile; a high/critical finding turns check red.
- **Dependabot** is enabled; its weekly PR goes through normal triage.

## Review lens
Security is a mandatory dimension of every independent review (see `prompts/review.md`), not a
separate afterthought phase.
