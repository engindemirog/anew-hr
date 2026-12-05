# ADR 0003 — Least-privilege database identities: the product connects for data, migrations run as the owner

- Status: Accepted
- Date: 2026-12-05
- Decided by: agent (delegated by Engin Demiroğ, ADR-0001), in spec 0012's Clarify

## Context

Every record of changes (specs 0005–0010) and the audit log (spec 0011) are append-only: a trigger
refuses `UPDATE`, `DELETE` and `TRUNCATE`. Until now the product connected with one connection string
whose login owned every table, and it applied EF migrations at start-up with that same login. A table
owner can `ALTER TABLE … DISABLE TRIGGER`, drop the table, or revoke and re-grant its own rights, so one
bug or one injected statement in the serving process could rewrite the history the product's claim
"every decision has evidence" rests on (S6, BR-08). Backlog B-35 (spec 0005, review I-2) deferred the
fix because it needs a deployment-time role setup. The product is self-hosted as well as SaaS, so the
setup must stay a short, documented step, and a developer machine and the demo must stay one command
to start.

## Decision

The product uses **two database identities**. The **application identity** — the one in
`ConnectionStrings:AnewHr` — owns nothing and holds only data rights: read, add, change, remove on
ordinary tables, read and add only on append-only tables (those carrying the append-only trigger),
use of sequences. The **owner identity** — `ConnectionStrings:AnewHrMigrations` — owns the schema and
applies migrations. One code path, the migration run, applies pending migrations and then (re)applies
the application identity's rights and default rights; it runs at start-up when
`Database:MigrateOnStartup` is on and an owner connection is set, or alone as a migrate-only run of the
same program that exits without serving. The product refuses to start when its own identity holds more
than data rights. The deployment creates both logins and the database once; the product never creates
roles.

## Consequences

- **Benefits.** The serving process cannot switch off a trigger, empty or rewrite an append-only table,
  or change the schema, whatever SQL it is tricked into running: append-only becomes a database rights
  guarantee, not only a trigger. A misconfiguration that points the product back at the owner fails at
  start instead of silently re-opening B-35. Rights need no EF migration (they are re-applied by every
  migration run), so they never take ADR-0002's single migration slot, and a later table — append-only
  or not — is covered by the next run without anyone remembering a grant. Existing installations
  upgrade without moving data: their current login becomes the owner identity.
- **Costs.** Two credentials to provision, store and rotate instead of one, and a one-time SQL step
  before the first start (development, demo, every deployment). With start-up migration on, the owner
  credential sits in the serving process's configuration: a compromise of the process itself (not only
  of its SQL) still reaches the owner — deployments that care run migrate-only and give the serving
  process the application credential alone. A future feature that must redact an append-only row
  (anonymization, B-66) cannot do it as the application identity and needs its own narrowly granted
  path (backlog B-70). Every integration test now starts from a container with two identities, a little
  more fixture code.

## Alternatives considered

- **Keep one owner connection, rely on the trigger.** Rejected: the owner disables the trigger; this is
  the finding itself.
- **Revoke `UPDATE`/`DELETE` from the owner on append-only tables.** Rejected: an owner can grant its
  rights back; revocation means nothing against the owner.
- **Migrations only in a separate tool or step (EF bundle, `dotnet ef database update`, a CI job).**
  Rejected as the only way: the demo and every developer would need a second command per start, and an
  EF bundle would not apply the rights. Kept as an option: the migrate-only run gives deployments the
  separate step without a second toolchain.
- **The product creates the application role itself (migrator with `CREATEROLE`).** Rejected: role
  passwords would pass through the product, and the owner identity would need cluster-wide rights.
- **Rights in an EF migration.** Rejected: migrations are static SQL, the application identity's name
  is deployment configuration, a later table would need another migration, and the slot is shared
  (ADR-0002).
- **Row-level security per tenant as part of this.** Deferred (backlog B-72): a larger, separate
  decision about S4; this ADR is about who may change structure and history.

## Revisit triggers

- A packaged deployment (compose file, Helm chart) is added: it should create both identities itself
  (backlog B-73) and probably default to migrate-only.
- Anonymization or KVKK deletion needs to change append-only rows (B-66, B-70).
- A read-only reporting identity or row-level security is introduced (B-72).
- The owner credential in the serving process is judged unacceptable for self-host too: make
  migrate-only the default and start-up migration the opt-in.
