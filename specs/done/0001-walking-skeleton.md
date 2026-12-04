# Spec 0001 — Walking skeleton

- Status: Shipped
- Mode: lite
- Plan: `specs/plans/0001-plan.md`
- Self-critique: done
- Tracking: https://claude.ai/artifact/JvdJAh2WujpcxMYCfdbXjk (row 0001)

## Intent

The team needs the smallest end-to-end slice of ANEW HR that runs: a backend on the chosen
architecture, a database, and a web front end. It also needs the single verification command,
`scripts/check`, to prove all three. Success means a contributor clones the repository, meets
the stated prerequisites, and gets a green check. A person opening the web app sees the product
shell in English or Turkish, with a live status of the system behind it. This slice exists to
create the toolchain and switch on every planned `check.conf` step, so later features only add
behavior. It deliberately adds no business feature: no tenants, users, login, candidates or leave.

## Requirements

1. The system reports its own status: whether it is up, its version (the build's product version), and whether its database is
   reachable.
2. When the database is unreachable, or does not answer within 3 seconds, the system still answers within 5 seconds. It reports itself as degraded and
   reveals no internal detail: no connection data, no error text, no stack trace.
3. Anyone can open the web app and see the product name and the system status.
4. The web app's texts are available in English and Turkish. A person switches between them, and
   the choice is remembered on that device. English is the default. A text missing in the chosen
   language falls back to English. A raw resource key is never shown (BR-12b).
5. The web app shows a loading state while it asks for the status, and an error state when the
   backend cannot be reached.
6. The architecture rules that can exist with this little code are enforced by the verification
   command: A1 (Domain depends on nothing), A2 (Application does not depend on Persistence,
   Infrastructure or WebAPI), A3 (no LLM provider SDK outside Infrastructure), and default deny
   (every request declares its access or is explicitly anonymous).
7. Every planned verification step runs in `scripts/check`, fast and full profiles. The steps
   leave nothing running, and CI runs the full profile.

## User experience

- Flow: the person opens the web app → the shell shows "ANEW HR" and a status panel → the status
  panel fills in → the person uses the language switch (English / Türkçe) → every shell text
  changes language → after a reload the chosen language is still active.
- States of the status panel:
  - loading: "Checking system status…"
  - success, healthy: system up, version, database reachable
  - success, degraded: system up, version, database unreachable
  - error: the backend could not be reached, with a retry action
  - empty / no permission: not applicable (anonymous, always returns one status)
- Design reference: none. The flow above is the design. No visual polish in this slice.
- Accessibility: the language switch and the retry action work from the keyboard and have
  accessible names. The status is announced through a live region. Text meets WCAG AA contrast.

## Constraints & out of scope

- Out of scope: tenants, identity/login, roles, any business entity, database-managed languages
  (a later Localization spec makes languages tenant-managed, BR-12b/e), Docker packaging for
  self-host, LLM calls, OpenTelemetry export, automatic refresh of the status panel (it asks once
  per page load and on retry).
- The status is anonymous by explicit marking. It is the documented exception to default deny,
  and it returns no data beyond Requirement 1.
- Stack, versions and layout as in `docs/conventions.md` and `docs/architecture.md`.
- No sensitive area is touched (`docs/domain.md`): no personal data, no tenant data, no access
  control beyond the default-deny guard itself.

## Acceptance criteria

- [x] AC-1 — With the database reachable, the status reports the system up, its version and the database reachable.
- [x] AC-2 — With the database unreachable or not answering within 3 seconds, the status still answers within 5 seconds, reports the database unreachable, and its body contains no connection string, host name, exception message or stack trace.
- [x] AC-3 — The web app's status panel shows the loading, healthy, degraded and error states, as listed in User experience. The error state offers a retry that asks again.
- [x] AC-4 — The web app shows every shell text in English by default. After the switch to Türkçe it shows them in Turkish, and after a reload it is still in Turkish.
- [x] AC-5 — A text missing in the chosen language is shown in English. The rendered page never contains a raw resource key.
- [x] AC-6 — The language switch and the retry action can be reached and operated from the keyboard and have accessible names. The status panel is a live region.
- [x] AC-7 — Verification fails when Domain references another layer (A1), when Application references Persistence, Infrastructure or WebAPI (A2), when a project other than Infrastructure references an LLM provider SDK (A3), or when a request type neither declares its access nor is marked anonymous (default deny).
- [x] AC-8 — `./scripts/check` runs every planned step (fast and full profiles). Each test step runs the same number of tests with and without the resource-hygiene switches. The residue test is clean for both profiles, and CI runs the full profile on every push.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale, deferred ones in `specs/backlog.md`
- [x] Docs / ADRs updated if behavior or architecture changed
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 after approval |
| Fix rounds | 2 |
| Review findings: real / noise / deferred | 10 / 2 / 5 (review 9 / 2 / 1; VERIFY 1 / 0 / 4; deferred as B-9..B-12) |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (not deployed) |
