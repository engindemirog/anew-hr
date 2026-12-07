# Testing

> Filled at bootstrap (2026-12-04).

## The contract
- Every acceptance criterion maps to at least one test (criterion ↔ test map lives in the plan).
- Tests assert **behavior**, not implementation details or mere status codes.
- The whole suite runs inside `scripts/check` — one command, everywhere.

## Frameworks & layout

| Layer | Tools | Location | Profile |
|---|---|---|---|
| Unit (Domain, BusinessRules, handlers) | xUnit v3 + Shouldly + NSubstitute | `tests/AnewHr.UnitTests` | `[fast]` |
| Architecture (A1–A7, default-deny) | ArchUnitNET (rules + planted-violation self-tests) | `tests/AnewHr.ArchitectureTests` | `[fast]` |
| Integration (API + real PostgreSQL/pgvector, tenant isolation, migrations) | xUnit + Testcontainers (`pgvector/pgvector` image) + `WebApplicationFactory` | `tests/AnewHr.IntegrationTests` | full |
| Engine evaluation set (synthetic candidates, **replayed** LLM responses) | xUnit | `tests/AnewHr.EngineEvaluation` | full |
| Front-end components | Vitest + React Testing Library + MSW | `web/src/**/*.test.tsx` | `[fast]` |
| Lint / format / types | `dotnet format --verify-no-changes`, ESLint, `tsc --noEmit` | — | `[fast]` |

- **Split selector** (Two speeds, rule 4): integration and engine-evaluation tests carry
  `[Trait("Category","Integration")]`; the fast step runs `--filter-not-trait "Category=Integration"`, the full-only
  step `--filter-trait "Category=Integration"` (xUnit v3 on Microsoft Testing Platform; exit code 8,
  "a module ran zero tests", is expected per module and ignored, nothing else is).
- Test names: `<Unit>_<Scenario>_<Expected>`; rule tests start with the rule id (`BR04_…`, `A3_…`).
- **Engine replay:** LLM responses are replayed from recorded files; check never calls a real LLM.
  When the model or a prompt changes, responses are **re-recorded** (Ollama or BYO-key) as an
  authoring action outside check; the recording diff is reviewed in the PR.
- **Deterministic mode:** `FakeTimeProvider` for time; fixed culture per test (every BR-12 test
  runs in `en` and `tr`); fixed random seeds; `IChatClient`/`IEmbeddingGenerator` are always stubs
  or replays; a fresh database per integration run (Testcontainers, cleaned up by Ryuk). The
  container is started with a random administrator password and creates the two database identities
  of spec 0012 with random per-run passwords: `anewhr_owner` (`LOGIN CREATEDB`, migrates) and
  `anewhr_app` (`LOGIN`). `PostgresFixture.NewInstallation()` and `ConnectionString` are the
  **application** identity's, so every test's product runs on the split; `AnewHrApiFactory` sets the
  owner connection of the same database (`TestIdentities.OwnerOf`; `migrationsConnectionString: ""`
  sets none). Tests of an append-only trigger run their statement as the owner
  (`PersistenceBed.AsOwnerAsync`), which holds every right, so only the trigger refuses; tests of a
  refused right run as the application identity; setup no product identity may do (a role, a
  database) uses `TestIdentities.AdminOf` or `PostgresFixture.AdminConnectionString`. Front-end
  test build: `prefers-reduced-motion` + the app's own `animations: off` switch; i18next
  missing-key warnings fail the test.
- **UI evidence screenshots** (Evidence for UI criteria): Playwright, headless, run by VERIFY
  outside the repo and outside check.

## What must be tested
- Every business rule BR-01…BR-12 (`docs/domain.md`) by at least one test.
- Every forbidden dependency A1–A7 (`docs/architecture.md`) and default-deny authorization by an
  architecture test.
- Tenant isolation (two tenants; cross-reads return nothing / 404) and "the engine cannot change
  an application's state" are also proven at the integration layer (S4, S1).
- Engine behavior by the evaluation set: an engine/prompt change passes check like any code.
- **e2e: none in v1.** Critical journeys (no silent rejection, masking, decision package) are
  proven at API-integration and component level. Introducing e2e needs an ADR with journeys and
  a budget.

## Test layers
1. **The cheapest test that proves the criterion.** Unit first, then component or integration
   (UI states render in component tests), and a browser end-to-end test only for what no lower
   layer can prove. A test sits at the lowest layer that fails for the right reason.
2. **e2e is optional, and budgeted.** ANEW does not require end-to-end tests. A project that
   has them names at bootstrap the few critical journeys they cover and a budget (journeys and
   minutes, under "What must be tested"). Over budget, no e2e test is added: the next test goes a
   layer down, or an existing one moves down.
3. **What exists runs in check.** Every test, e2e included, is a check step — slow suites
   full-only (Two speeds). A suite outside check costs its upkeep and proves nothing: it is never
   evidence, and nobody sees it break.
4. A UI criterion also needs a screenshot against the spec's User experience (Evidence for UI
   criteria). The agent captures it and the human judges it at SHIP. The screenshot is no reason
   for an e2e test: the states are tested at the lowest layer that can (rule 1).

## Protected-tests rule
Weakening asserts, deleting, or skipping tests to reach green is forbidden. A red test triggers
`prompts/recovery/red-test.md` (R-02) — first decide what is wrong: code, test, or spec.

**Lists that grow.** A list that later work extends (navigation, menus, report columns):
- its test asserts what its criterion needs — the items it adds, in order where order matters —
  not the whole list, unless the exact list is the behavior;
- when a shipped test pins an exact list and a criterion of the new spec adds an item, adding
  that item to the expected list is an allowed edit: it removes no expectation. It is on the
  plan's file list and named in the commit message; no spec revision is needed;
- except where the list's exactness is itself the behavior — an allow-list (roles, permissions,
  accepted values: "nothing else is accepted") or any list in a sensitive area (`docs/domain.md`).
  There an added item removes the expectation that it is refused, so that change is its own
  mini-spec (CHANGE lane, `workflows/change-request.md`) — even when a feature spec needs it —
  with `Supersedes: <NNNN>/AC-x` naming the shipped criterion; the shipped spec stays as it is;
- removing or loosening an expectation stays forbidden, and reordering an exact list changes
  behavior — it needs the criterion that orders it.

## Characterization tests
Before refactoring untested code (`workflows/refactor.md`) and for brownfield change requests
(`workflows/change-request.md`, Preserved behavior), pin the current behavior first — warts
included. They are written from observation, not from what the code "should" do.

## Evidence for UI criteria
A screenshot is evidence for a UI criterion; for change requests, before/after screenshots that
also show the preserved behavior. Tests prove the states (Test layers 1); the screenshot is the
human's visual sign-off.

**The agent captures, the human looks.**
1. **Capture.** The session running VERIFY captures one screenshot per screen and state listed in
   the spec's User experience:
   - with a scripted, headless browser (the tool is the project's choice);
   - with the app in its deterministic mode (Determinism) and its data stubbed;
   - with the script and the images outside the repo and outside check, in a temporary directory
     that is deleted after the SHIP gate. They are never stored in the repo (Evidence policy).
2. **Look.** The SHIP gate shows them as one gallery (state → image). The ship approval covers
   looking at them; it is not a separate decision. The evidence table records `S-1…S-n
   agent-captured, judged by <name> at SHIP, <date>`.
3. **PR.** With a PR, the human may attach the screenshots before the gate closes; without one,
   the gate is enough.
4. **Fallback.** A human captures a state only when the agent cannot reach it (a real device, an
   external system), and the table says so.

A screenshot proves a criterion only against the spec's "User experience": every state it lists
(empty, loading, error, success, no permission), compared with the linked design if there is one.
Until a spec links its own design, the linked design is the brief's §6 mockups (conventions,
Visual design): a screenshot that does not look like it belongs there is a finding, not a pass.
Narrow navigation is also captured at 360 px wide.

## Evidence policy
1. **Evidence is referenced, not stored.** Each acceptance criterion's evidence is a pointer: the
   test's name and the command that reproduces it (`./scripts/check`). The criterion ↔ evidence
   table in the spec/plan is the only evidence artifact that lives in the repo.
2. **Reproducible evidence is never filed.** No saved check output, console dumps, coverage reports
   or log copies in the repo — git history and CI runs already archive every execution.
3. **Non-reproducible evidence** (a human-captured screenshot, a one-off measurement, an
   external-system confirmation) goes into the pull request (description or attachment), or,
   with no PR, is shown at the SHIP gate; the evidence table links to it or names it. It is the
   exception, not the rule. Agent-captured screenshots follow Evidence for UI criteria.
4. **Never clone or copy the repository inside its own working tree.** Clean-clone verification
   runs in a temporary directory outside the repo; only the one-line result (command + green/red)
   is recorded in the evidence table. The clone is always deleted, never kept.
5. **There is no `evidence/` (or `.evidence/`) directory in this workspace.** An agent that feels
   the need to create one is about to violate rule 1. `scripts/doctor` warns on both violations.

## Resource hygiene
1. **A check run leaves nothing running.** No survivors of any kind: build/compile daemons,
   package-manager services, test hosts and parallel workers, watch modes, browsers, the application
   under test, containers or emulators started for the run. Agents run check an order of magnitude
   more often than humans; per-run residue compounds into machine starvation.
2. **The residue test** (the rule's definition, not advice): run `./scripts/check` twice back to
   back; after each run, no process that check started is still alive. `./scripts/residue` runs
   it (`--fast` for the fast profile) and judges every new survivor by its parent chain:
   - an orphan (parent gone, or handed to init or a subreaper) is check's, named with its
     command line;
   - a process under a live parent from before the first run (another session, an OS service)
     is listed as "not from check" with its parent and never fails the test, so no idle machine
     is needed. The known limit: work a step hands to a process that ran before the first run
     (an earlier daemon, a browser a URL opener reuses) counts as not from check too.
   Memory is reported, not judged. Kernel threads (`[kworker/…]` on Linux) are left out: no step
   can start one. Zombies still count. The agent runs both profiles whenever `scripts/check.conf`
   changes. That is part of BUILD's Done, never an acceptance criterion. The gate shows one line,
   `Residue: clean (fast + full)`. A human decides only on RESIDUE FOUND, given the leaking step
   and a proposed fix.
3. Warm-process caches trade memory for speed for humans who build rarely; with an agent, trade the
   seconds back for a flat memory profile.
4. Interactive modes (watchers, dev servers, REPLs) never belong in check. e2e, where a project
   has it, runs single-worker and headless by default; one component owns the app-under-test
   lifecycle — started for the run, stopped at the end, including on failure and timeout.
5. **Data counts too.** Every run starts from a known state: what a run writes — database rows,
   files, queues, uploaded objects — never reaches the next run, also after a run killed halfway.
   Use a fresh database (or schema) per run, or seed and clean up inside the same step, keeping its
   exit code. The residue test measures processes and memory only; tests that pass on a clean state
   and fail on a used one are this rule failing, not the code (R-02, environment first).

## Two speeds, one contract
1. `./scripts/check` is still the one way to ask "is this good?"; `--fast` is a speed of the
   contract, not a second contract.
2. **Fast green is a working state; only full green is evidence.** Per step, per finding, per
   iteration → `--fast`. Segment exits, PROVE steps, recovery-ramp exits, the verify table and CI
   → `CHECK GREEN (full, …)`. `scripts/doctor` warns when a shipped spec, or in CI the pull
   request description, shows `CHECK GREEN (fast, …)` and no `(full, …)`.
3. Fast: compile and the quick tests (unit, lint). Full only: long integration suites, e2e, and
   any single step over ~a minute — the minute is a per-step threshold, not a total for the fast
   profile; fast has no fixed total. Bootstrap decides per stack and tags the steps `[fast]` in
   check.conf. When fast grows too long to iterate with, take steps out in this order: lint
   first, then formatting, then unit tests; compilation stays longest.
4. **Split a test step by a selector, never by a list.** The fast step selects with a filter
   (a category, trait, tag or namespace) and the full-only step runs the same filter inverted,
   so "fast ∪ the rest = every test" holds by construction: a test added later still runs in
   one of them. Splitting by naming projects or files leaves a silent hole — a new one that is
   not added to check.conf runs in neither profile while check stays green.
5. Durations come from check itself (`<== <step> (n s)` per step, the total in the green line).
   Decide a split, or report a profile's duration, on the median of at least 3 runs — single
   runs vary too much to decide on.
6. **A full green is evidence for its commit — run it once.** When `CHECK GREEN (full, …)` exists
   for the exact commit at hand (the builder's handoff, or a CI run), review, verify and the gates
   cite it — the line, plus the CI run link and its commit SHA, which must equal HEAD — instead of
   running full again. A new commit needs a new full run — with one exception: a commit whose
   diff against the commit with the cited full green touches only `specs/` (the ship commit:
   spec moved to done/, criteria ticked, evidence table, scorecard) inherits that green — once
   `./scripts/doctor --strict` has judged the ship itself before it is committed, output shown
   (the inherited green never saw the move or the ticks). The evidence names both SHAs and the
   proof: `git diff --name-only <green-sha> HEAD -- . ':!specs/'` prints nothing (a tree diff;
   the green commit need not be an ancestor, e.g. after a squash-merge).
7. **Writing one test runs that test.** While writing or fixing a single test, run it alone with
   the test tool's own filter, without the suites that depend on it. That is authoring, never
   evidence; `scripts/check` stays the way to ask "is this good?". Repeat runs are for the
   flaky-test hunt only (R-03).
8. **Before a push, run the touched area.** `--fast`, plus the full-only tests that cover what
   changed (the touched module's integration tests; the touched journey's e2e test, if there is
   one), selected with the test tool's own filter. Failures that only show against real
   infrastructure or in a real browser then surface in minutes, not after a CI round, a review
   and a triage. Like rule 7 this is authoring, never evidence. When CI runs the full profile on
   the pushed commit, that run is the full green (rule 6): do not also run full locally before
   pushing.
9. **A step states what it needs of the machine.** A step that needs a toolchain version, a
   container runtime or a service gets `requires <step>: <command>` in check.conf — a command the
   project writes, exit 0 = met; ANEW names no tool (ANEW-0011). check runs them before the first
   step (unmet → red, never skipped); doctor says which profile this machine can run. A profile
   that cannot run here is decided at bootstrap or plan time, not found at BUILD's end (R-13).

## Determinism
Flaky tests are fixed, not retried or skipped — see R-03. Evidence of a fix: 5 consecutive green runs.
An infrastructure failure outside the tests (mirror timeout, lost runner) is not a flake: rerun
only the failed jobs and write the cause down (R-03 tells the two apart).

**The app under test runs in a deterministic mode.** Animations and transitions are off; the
clock, time zone, locale and random seeds are fixed; third-party services are replaced by stubs.
A test that measures or asserts while an animation runs is waiting on time, not on state — its
result depends on the machine's speed. Turn motion off in both places the stack offers: the test
tool's setting (e.g. a reduced-motion preference) and the app's own switch for test builds.
Bootstrap records how this stack does it under "Frameworks & layout"; a decision that is not
obvious gets an ADR.

## The engine provider in tests (spec 0013)
- **No test reaches a real provider.** Unit tests use `FakeEngineProvider` (scripted answers, failures
  and hangs; it records whose key each call used, by its last four). Every integration host's
  `anthropic` HttpClient runs over `RefusingProviderHandler`, which refuses and counts every request
  before it leaves the process (`AnewHrApiFactory.ProviderNetwork`); a self-test proves a real-adapter
  call is refused. Integration tests use `FakeProviderAdapter` unless they ask for the real adapter. A test
  that needs a provider's answer (a 401 echoing the key, spec 0013 review L-6) sets the handler's `Answer`:
  it then answers in process, offline, and records each request; nothing leaves the process either way.
- **The request shape is proven offline**: `AnthropicProviderAdapterTests` capture what the SDK would
  send (one `POST /v1/messages` with the model, the system text, the data block and the schema as
  `output_config.format`; the connection test as one `GET /v1/models/{id}` with no body), map every
  status, count retries and time the 15 s limit.
- **Test keys are plainly fake** (`test-key-…`), never shaped like a real provider key, so the
  secrets scan never mistakes one.
- **Manual real-key check** (not automated, never in CI, never with a key in the repository or the
  chat): an Administrator of a local installation sets up a real key on the Engine provider screen and
  runs **Test connection** for each model; expected: *Connected*, then *Key rejected* after replacing
  the key with a revoked one. The first real structured answer is checked by the converter (below).

## Engine evaluation (spec 0014)
- **The evaluation set** is `tests/AnewHr.EngineEvaluation` (trait `Integration`, so it runs in the full
  profile): synthetic postings in English and Turkish (`Postings/`, no real person, organization or contact)
  and replayed answers (`Replays/*.json`), each with its expected outcome — whether the answer is read at all,
  which suggestions are kept, in order, and how many are set aside. The replays are authored, not recorded
  (B-88): they prove the converter's handling of answers, not a model's quality. No test reaches a provider.
- **The match matrix's evaluation set** (spec 0016) is in the same project: synthetic masked CVs in English and
  Turkish (`MaskedCvs/`, markers where a person would be named or reached) and replayed answers
  (`MatchReplays/*.json`), each with its expected outcome — read at all (`readable`), covering the criteria
  (`covers`), accepted by the gateway's whole answer check `MatchAssessmentAnswer.Satisfies` on an input built
  from the replay's pages (`satisfies`: coverage and the explanation quote rule of AC-7; `false` = asked again,
  then invalid), and per row the verdict shown, the pages kept and the passages dropped. Replays include an
  explanation quoting the CV outside its passages (invalid), one echoing its own accepted passage (valid) and
  one echoing a passage one character off the CV (the passage dropped, so the echo is a quote: invalid) —
  review round 2, L-2.
- **The interview kit's evaluation set** (spec 0018) is in the same project: replayed answers (`KitReplays/*.json`)
  over the same masked CVs, each naming the criteria sent with their accepted passages and the expected outcome —
  read at all, the criteria of the kept suggestions in order, and the counts set aside by the rules and as protected.
  Replays cover a typical answer (en, tr), protected words (incl. Turkish, and a word that only starts like one),
  an unknown criterion, over-long texts, repeats and the per-criterion limit, a CV quote outside the passages, an
  empty answer and an unreadable one.
- **Converter tests elsewhere:** the offline request shape (`AnthropicProviderAdapterTests`), the handlers on a
  scripted engine (`SuggestionCommandTests`), and the endpoints on PostgreSQL with `FakeProviderAdapter`'s
  `Script` (answers or failure reasons in order), `DuringCall` (hold a call open or wait for a cancellation)
  and `MessagesSeen` (what reached the provider).
- **Manual real-key check of the converter** (not automated, never in CI, never with a key in the repository or
  the chat): on a local installation with a real key set up, create a Draft whose posting text is
  `tests/AnewHr.EngineEvaluation/Postings/backend-en.txt` and press **Suggest from posting**; expected: a list
  in English whose every passage is a sentence of the posting, few or none set aside, and an audit entry with
  purpose *Criteria suggestion*, outcome *Succeeded*. Repeat with `muhasebe-tr.txt` (Turkish suggestions). The
  result also decides spec 0013's 400 `invalid_request_error` mapping (B-88).
  **Long posting** (review round 1, M-1): repeat with a synthetic posting of about 20,000 characters in English
  and one in Turkish (the two postings above repeated with numbered sections until they reach that length — no
  real name, organization or contact); record for each the duration, the output tokens and the stop reason
  (the provider console or a local debugger on the adapter, never a log of the answer). Expected: stop reason
  `end_turn` well within the 16,000-token limit at medium effort. A `max_tokens` stop ends the call at once as
  *Engine unavailable* (invalid answer, one attempt on the audit entry, no re-ask); if it happens, lowering the
  effort or raising the limit with streaming is decided with these figures (B-88).
- **Manual real-key check of the match matrix** (spec 0016; not automated, never in CI, never with a key in the
  repository or the chat): on a local installation with a real key set up, open an Open position with three or
  four criteria, add a synthetic candidate (no real person) with a synthetic CV (for example spec 0015's
  `SyntheticCvs.EnglishPdf`) and press **Assess against criteria** on the application. Expected: one row per
  criterion in order; every Met / Not met with a passage that is a sentence of the masked CV text and its page;
  absent facts *Uncertain*; explanations in the asker's language; nothing about age, gender, nationality or
  family; an audit entry with purpose *Match assessment*, outcome *Succeeded*. Repeat in Turkish with a
  Turkish CV and the user's language set to Turkish. Record duration and stop reason as for the converter,
  and the **attempt count on the audit entry** of every assessment (1 = accepted at once; 2 or 3 = the answer was
  asked again — for coverage or an explanation quoting the CV, AC-7; *Invalid answer* with 3 = all three refused):
  over the runs, the share of entries with more than one attempt is the re-ask rate, the cost of the AC-7 rule
  (review round 2, L-2). A high rate is a reason to revisit the instructions, never to loosen the rule.
- **Manual real-key check of interview questions** (spec 0018; not automated, never in CI, never with a key in the
  repository or the chat): on the application of the match matrix check, record a human *Uncertain* verdict on one
  row so two or three rows are seen as *Uncertain*, and press **Suggest interview questions**. Expected: one to three
  questions per Uncertain criterion, each with a listen-for line, in the user's language; none about age, family,
  health, beliefs, origin or other protected characteristics; few or none set aside; an audit entry with purpose
  *Interview questions*, outcome *Succeeded*. Repeat in Turkish. Record the duration, the attempt count and the
  set-aside counts; a high protected count is a reason to revisit the instructions, never to loosen the check.

## Webhooks in tests (spec 0024)
- **The worker is off in every test host** (`Webhooks:Worker:Enabled=false`, set by `AnewHrApiFactory`); tests drive
  `WebhookDispatcher.RunOnceAsync` pass by pass on the installation's `FakeTimeProvider` (retries, leases and the
  minute budget follow it; the 5 s connect and 10 s attempt bounds run on the wall clock). One test starts the hosted
  `WebhookWorker` itself to prove it ticks.
- **No real DNS:** the factory registers `TestHostResolver` (`hooks.example.test` → `93.184.215.14`, a public address
  outside every refused range; tests map more names or rebind one). The real `DestinationPolicy` judges what it
  answers.
- **The stub receiver** (`Support/WebhookReceiver.cs`) is an HTTPS server on loopback with an in-memory test CA. The
  production policy refuses loopback, so `MappingWebhookConnector` maps the checked public address to the stub's port
  (it records what it was asked to connect), and the test CA is trusted through `WebhookTlsTrust`
  (`X509ChainPolicy.CustomTrustStore`) — never a certificate validation callback, which the architecture tests forbid
  in `src/`. The stub records each request's headers and raw body and answers what the test scripts (status, delay,
  `Location`, body bytes). `WebhookDeliveryBed` bundles installation, stub, connector and dispatcher.
- **Synthetic data only:** receivers are on `.example.test` or the local stub; secrets in web fixtures are plainly fake
  and marked `gitleaks:allow`.
