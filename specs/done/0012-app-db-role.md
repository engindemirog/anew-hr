# Spec 0012 — Least-privilege application database role

- Status: Shipped
- Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), 2026-12-05
- Mode: lite
- Plan: `specs/plans/0012-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0012)
- Branch / worktree: `feature/0012-app-db-role` · `anew-hr-0012`
- Source: backlog B-35 (spec 0005, review round 1, I-2)

## Intent

Every record of changes (users, positions, criteria, candidates, applications) and, from spec 0011,
the audit log are append-only: a database trigger refuses to update, delete or empty them. Today the
running product connects to the database as the identity that owns those tables, and an owner can
switch the trigger off or drop the table — so one bug or one injected statement in the product could
rewrite the history that "every decision has evidence" rests on (S6, BR-08). The operator of an
installation needs the running product to hold only the rights it uses: read and write business data,
only read and add to the append-only records, and never change the structure of the database. Schema
changes run under a separate owner identity. Success means: the running product cannot switch off a
trigger, rewrite or empty an append-only record, or change any table, and a misconfiguration that hands
it the owner identity is refused at start instead of silently undoing this protection. Setting up a
developer machine or a demo stays a one-time, documented step. It deliberately does not add tenant
isolation inside the database, a read-only reporting identity, packaged deployment files, or a way to
redact append-only records.

Clarify decisions — agent (delegated, ADR-0001), 2026-12-05 (sensitive area S6, with S4 and S5
touched: answered by the agent and written here, as ADR-0001 allows):
- **Two identities.** The **application identity** (the running product) and the **owner identity**
  (migrations). The application identity may read, add, change and remove rows of ordinary tables;
  on append-only tables it may only read and add. It owns nothing, is no superuser, cannot create
  databases or roles, belongs to no other role, cannot create anything in the schema, and has no
  right to empty a table, create triggers, or alter, drop or re-own any object. The owner identity
  owns the schema objects and applies migrations. Rejected: a single identity with the trigger alone
  (the owner disables it); revoking only update/delete but keeping the owner connection (the owner
  bypasses revokes).
- **Which tables are append-only.** Every table that carries the append-only trigger — today the five
  change-record tables, and spec 0011's audit log entries and rationales once it ships. A later spec
  that adds an append-only table is covered by giving it the same trigger; nothing else to remember.
- **Where migrations run.** Under the owner identity, through its own connection setting, never the
  application's. Two ways, one code path: (a) **at start-up**, as today, when start-up migration is on
  (the default — local development and the demo stay one command); (b) a **migrate-only run** of the
  same program that applies migrations and rights, then exits without serving, for deployments that
  keep the owner credential out of the serving process (recommended for SaaS). Without an owner
  connection setting the product does not migrate at start-up, says so in its log, and never falls
  back to migrating with the application identity. Rejected: only a separate tool (the demo and a
  developer would need a second command every time); EF migration bundles (a second toolchain, and
  they would not set the rights).
- **Rights are part of every migration run.** After applying migrations, the run (re)grants the
  application identity its rights on every table and sequence, withholds change, removal and emptying
  on the append-only tables, and sets default rights so a table added later by the owner is usable by
  the application without another step. Re-running changes nothing. The application identity's name
  is the user of the application's connection setting, or an explicit setting when the migrate-only
  run is not given the application's connection. This needs **no schema migration**: rights live
  outside the migration history (ADR-0002's migration slot is not taken).
- **Fail closed.** At start, when the database is reachable, the product checks its own identity and
  refuses to start, naming the cause (never a secret), when that identity is a superuser, owns any
  object in the schema, can create in the schema, belongs to another role, holds the migration
  identity's name, or can change, remove or empty an append-only table. When the database is
  unreachable it starts degraded exactly as today (spec 0001, AC-2) and the check waits for the next
  start (backlog B-71). Rejected: a warning only (a pointed-back owner connection would silently
  re-open B-35).
- **Who creates the identities.** The deployment, once, as a database administrator: the two login
  identities and the database owned by the owner identity. The product never creates roles and never
  holds an administrator credential. `docs/security.md` gives the steps, the development secrets for
  both connection settings and the production environment variables. An existing installation keeps
  its current login as the owner identity (it already owns everything), adds an application identity,
  and points the application setting at it: no data moves.
- **Tests and CI.** The integration suite's database container creates both identities, so every
  integration test runs the product as the application identity with migrations applied by the owner
  identity: the split is exercised by the whole suite, in CI's existing full run, with no CI change.
  Dedicated tests prove each refusal against the real database.

## Requirements

1. The running product connects only as the application identity; schema changes run only as the
   owner identity.
2. The application identity can read, add, change and remove rows of ordinary tables, and use the
   sequences behind generated numbers; every existing feature works unchanged.
3. The application identity can only read and add rows on every append-only table; changing, removing
   and emptying are refused by the database for lack of rights, before any trigger runs.
4. The application identity cannot alter, drop, empty or re-own any table, switch off or create a
   trigger, create objects in the schema, create roles or databases, or act as another role.
5. The append-only triggers keep refusing change, removal and emptying for every identity that has the
   rights, the owner included, as today.
6. A migration run (at start-up or migrate-only) applies pending migrations, then sets the
   application identity's rights and default rights; a second run with nothing pending changes nothing
   and succeeds.
7. A table added later by the owner identity is usable by the application identity without a further
   step; a later append-only table is limited to read and add by the next migration run.
8. The migrate-only run serves nothing and ends with success when migrations and rights are applied,
   with failure otherwise.
9. Start-up migration uses the owner connection setting only; without it, no migration is attempted
   and the log says so.
10. The product refuses to start when its own identity holds more than Requirement 2 and 3 allow
    (Clarify, Fail closed); the refusal names the cause and contains no credential.
11. Operators find, in `docs/security.md`, how to create both identities and the database, how to set
    both connection settings for development and production, how to run migrate-only, and how to
    upgrade an existing installation.

## User experience

none — no user interface. Operators see one new connection setting, one migrate-only run, and a
start-up refusal message when the application identity is over-privileged.

## Constraints & out of scope

- Sensitive area: S6 — audit log (BR-08): the append-only records become unchangeable by the running
  product at the rights level, not only by trigger.
- Sensitive area: S5 — access control: a database-level access boundary is introduced for the product
  itself; no user role changes.
- Sensitive area: S4 — tenant isolation (BR-09): touched, not changed: the tenant filter stays in the
  product; isolation inside the database (row-level rules) is out of scope (backlog B-72).
- No schema migration: rights and default rights are applied by the migration run, outside the
  migration history. BUILD waits until spec 0011 has merged (plan, step 0), so its audit tables and
  their generated sequence are covered and proven.
- Out of scope: redacting or anonymizing append-only content (the application identity cannot, by
  design; B-66 and backlog B-70 decide the path); a read-only reporting identity; credential rotation;
  packaged deployment files that create the identities (backlog B-73); database extensions a future
  migration may need (the deployment pre-creates them if the owner identity may not).
- Unchanged: the status endpoint, start-up degraded mode when the database is unreachable, secret
  handling of every other setting.

## Acceptance criteria

- [x] AC-1 — With the product connected as the application identity and migrations applied by the owner identity, setup, sign-in and every existing feature work: the whole integration suite passes in that configuration, and the product's own connection reports the application identity's name, not the owner's.
- [x] AC-2 — As the application identity, each of these is refused by the database with a permission error and changes nothing, on every table of the schema: altering a table (switching off its trigger included), dropping it, emptying it, changing its owner, creating a trigger on it; and creating a table in the schema.
- [x] AC-3 — As the application identity, on every append-only table (the five change-record tables, and spec 0011's audit log entries and rationales): reading and adding rows succeed; changing, removing and emptying are refused with a permission error and the rows are as before. As the owner identity, the trigger still refuses changing, removing and emptying each of them with its append-only message.
- [x] AC-4 — The application identity is no superuser, cannot create databases or roles, belongs to no role, owns no object in the database, and holds no right to empty, reference or create triggers on any table.
- [x] AC-5 — After a migration run, a table the owner identity adds afterwards is readable and writable by the application identity with no further step; a table that carries the append-only trigger is limited to read and add after the next migration run. A second migration run with nothing pending succeeds and leaves every right as it was.
- [x] AC-6 — Start-up migration with an owner connection setting on an empty database applies every migration and the rights, and the product then serves requests; without an owner connection setting the product attempts no migration, logs that it skipped it, and the database stays as it was.
- [x] AC-7 — The migrate-only run applies migrations and rights and exits with success without listening for requests; with an unreachable database or a failing migration it exits with failure, and a log line names the failure without a credential.
- [x] AC-8 — The product refuses to start when its own identity is a superuser, owns an object in the schema, can create in the schema, belongs to another role, is the migration identity, or can change, remove or empty an append-only table; the message names the cause and holds no credential. With the database unreachable it starts degraded as before (spec 0001, AC-2).
- [x] AC-9 — `docs/security.md` gives the one-time provisioning of both identities and the database, the development secrets for both connection settings, the production environment variables, the migrate-only run and the upgrade of an existing installation; no credential, not even a placeholder password, is committed.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 1 (fix-1 re-reviewed clean) + the ship-time docs sentence for VERIFY round 2 Info-1; review 2 rounds, VERIFY 2 rounds |
| Review findings: real / noise / deferred | 9 / 1 / 2 (review rounds 1–2 and VERIFY rounds 1–2 per the plan's triage; VERIFY L-1 merged with review L-1, counted once; deferred: review I-2 → B-72, VERIFY Info-2 → B-84. Builder and cross-branch rows not counted: B-82, B-83 deferred, the 0013 secrets allowances real) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (not deployed yet) |
