# Conventions

> Only rules that are real: every rule here is either enforced by tooling (preferred) or checked
> in review.

## Language
<!-- Set at bootstrap (step 0) and mirrored in AGENTS.md. Changing it later is allowed — edit both
     places; existing documents are not translated retroactively. -->
- Chat language (interviews, sessions): Turkish (`tr`)
- Document language (docs/, specs, plans, ADRs, review and verify reports): English (`en`)
- Always English (protocol, not prose): ANEW core files, template headings and field labels,
  `Status:` values (Draft / Approved / In progress / Shipped), `Approved by / on:`, `Source:`.
- Code identifiers, database objects, enum values, branch names, commit messages: English, always.
  Product UI text is never in code: it comes from resource keys (`docs/domain.md`, BR-12).
- **Adding product text (spec 0006):** add the key to `web/src/i18n/locales/en.json` and `tr.json`
  (a test fails on a key missing in either). The English file is also the server's key catalogue,
  embedded at build time: a new key appears on every added language's translation screen as
  untranslated, and until it is translated it falls back to the organization's default, then English.
  A translation keeps the placeholders of its English text (`{{name}}`). Texts are rendered as text only.
- Agent messages (handoff summaries, refusals, `Next:` lines): chat language; command names, file
  paths and protocol fields verbatim.

## Language & framework versions

Majors are pinned here; exact versions live in lockfiles created by the walking skeleton
(`global.json`, `Directory.Packages.props` — central package management, `pnpm-lock.yaml`).

| Area | Version |
|---|---|
| .NET SDK / runtime | .NET 10 (LTS), C# 14 |
| Architecture template | nArchitecture (`NArchitecture.Core.*`) — .NET 10 compatibility to verify (backlog B-7) |
| ORM | EF Core 10 + Npgsql |
| Database | PostgreSQL 18 + pgvector 0.8 |
| AI | Microsoft.Extensions.AI (`IChatClient`, `IEmbeddingGenerator`); Ollama for local dev |
| Telemetry | OpenTelemetry → Grafana |
| Front end | React 19, TypeScript 5, Vite, i18next; Node 24 LTS; pnpm |
| Packaging | Docker + docker compose |

## Naming

- C#: .NET conventions, enforced by `.editorconfig`. nArchitecture layout:
  `Features/<Module>/Commands/Create<X>/Create<X>Command.cs`, `…/Rules/<X>BusinessRules.cs`.
- Database: `snake_case`, plural tables (`match_assessments`), via the Npgsql naming convention.
- API: `/api/v1/<kebab-case-resource>`; JSON `camelCase`.
- TypeScript/React: components `PascalCase` (file name = component name), hooks `useX`.
- Resource keys: `<module>.<screen>.<element>`, e.g. `recruiting.pipeline.silentRejectionWarning`;
  error keys `errors.<module>.<reason>`.
- Tests: `<Unit>_<Scenario>_<Expected>`; business-rule tests name the rule (`BR04_...`).
- Commit scopes are module names: `feat(recruiting): …`, `fix(candidate-engine): …`.

## Error handling

- Business rule violations: nArchitecture `BusinessException` thrown from `*BusinessRules`;
  input validation: FluentValidation via the validation behavior; authorization:
  `AuthorizationException` via the authorization behavior.
- The API returns **ProblemDetails (RFC 9457)**. Messages carry a resource key and are translated
  in the client's language (BR-12). Never leaked: stack traces, SQL, personal data, or the
  existence of another tenant's records (cross-tenant access returns 404).
- No swallowed errors: no empty `catch`, no log-and-continue.
- LLM calls: schema-invalid output → bounded retries → `EngineUnavailable`; never a guessed or
  defaulted value (BR-05).

## Data rules

1. **Ids:** database keys are `Guid` (v7, sortable). Business ids (`POZ-YYYY-NNN`, `A-NNNN`) are
   separate fields, unique per tenant.
2. **Time:** stored in UTC as `DateTimeOffset`; converted to the user's time zone in the front end.
   Never `DateTime.Now`/`UtcNow` — inject `TimeProvider`.
3. **Calendar dates** (leave entitlement, retention end) use `DateOnly`.
4. **Tenancy:** every tenant-owned entity has a required `TenantId` (architecture A7). The current
   tenant comes from the token, never the request body.
5. **Deletion:** soft delete by default. KVKK deletion/anonymization is a **hard delete or
   irreversible masking** — soft delete never counts as KVKK deletion (S3).
6. **Data minimization:** no national ID, no health data, no raw photo storage. A new personal
   data field needs a written justification in its spec.
7. **Enums** are stored as strings (`Met`, `NotMet`, `Uncertain`); display text comes from
   resource keys.
8. **No money fields** in v1 (payroll is out of scope). Introducing one requires an ADR
   (`decimal` + currency).
9. **Append-only tables** (records of changes, the audit log) carry a row trigger named
   `<table>_append_only` (`BEFORE UPDATE OR DELETE`) and a statement trigger `<table>_no_truncate`.
   The migration run limits the application identity to read and add on every table carrying a
   trigger of that exact name (spec 0012); another name leaves the table writable by the product.

## Visual design
The reference is the domain brief's mockups: `docs/brief/anew-hr-domain-brief.pdf` v1.0, §6
(pp. 4–5). Every screen looks like it belongs there; a screen nobody has drawn follows the same
frame, cards and badges. Visuals are never invented apart from the reference.
- **Tokens.** Colours, type, spacing, radius and the focus ring are CSS custom properties in
  `web/src/styles/tokens.css`. Components use tokens, never literal colours.
- **Styling.** Plain CSS in `web/src/styles/app.css` over stable, semantic class names in the
  markup. No CSS framework, no component library, no icon package (icons are our own inline SVGs
  in `web/src/shell/icons.tsx`, `aria-hidden`).
- **Frame.** Signed-in screens use `AppFrame`: skip link, dark sidebar (mark, navigation by role,
  footer with version and organization), white top bar (screen title, language, the person, sign
  out). Setup and Sign in use `AuthLayout`, the centred card. Below 768 px the sidebar sits behind
  the menu button.
- **Badges.** Pill badges by meaning: green met / healthy, amber uncertain / degraded, red not
  met / error, violet the Administrator role and process states. Status badges keep sentence
  case; role and verdict badges are upper case (`text-transform`, so Turkish "i" becomes "İ").
- **Contrast.** `contrast.test.ts` proves three things:
  - every pair declared in `web/src/styles/contrast.ts` meets WCAG AA (4.5:1, large text 3:1);
  - every text colour token `app.css` uses appears in at least one declared pair;
  - `app.css` holds no literal colour (hex, `rgb()`, `hsl()`, named): only `var(--…)`,
    `transparent`, `currentColor` and `inherit`.

  It does not see which background a rule actually paints a text on. Declaring a token with every
  background it is drawn on is a hand-made list, checked in review, and the real combinations are
  proved by the VERIFY screenshots. Where a reference colour falls short on its background, use
  the nearest compliant shade and say so in `tokens.css`.
- **State never by colour alone.** The selected language is bold and filled, the other outlined;
  a badge always carries its text.

## Known traps
<!-- "<trap> — <what to do instead> — from <spec/finding>". Builders read this section before the
     first plan step. A trap that tooling can catch moves to "Enforced by tooling". -->
- EF `IgnoreQueryFilters()` also drops the tenant filter — use it only in `Tenancy`, with a rationale comment — from bootstrap.
- EF `FromSqlRaw`/`ExecuteSqlRaw` bypass global query filters — use `FromSqlInterpolated` and write the `TenantId` condition explicitly — from bootstrap.
- `DateTime.Now`/`UtcNow` makes tests nondeterministic — use the injected `TimeProvider` — from bootstrap.
- Npgsql accepts only UTC offsets for `timestamptz` — normalize `DateTimeOffset` to UTC before saving — from bootstrap.
- Changing the embedding model changes the pgvector dimension — plan a migration + re-embedding, never a silent swap — from bootstrap.
- MEAI cache keys must include prompt template and engine version — otherwise stale assessments are reused silently (`MatchAssessment.engine_version`) — from bootstrap.
- Unmasked personal data reaching the prompt (S2, S7) — build prompt input only from a dedicated masked DTO — from bootstrap.
- "Almost valid" structured-output JSON — schema validation rejects and retries; never default a missing field (BR-05) — from bootstrap.
- Double caching — nArchitecture `ICachableRequest` is never applied to engine requests — from bootstrap.
- i18next shows the raw key when a translation is missing — configure the fallback chain; missing-key warnings fail tests (BR-12b) — from bootstrap.
- Mixed Windows/Linux contributors — line endings via `.gitattributes`, no `\` in script paths, treat file names as case-sensitive — from bootstrap.
- `dotnet test` on Microsoft Testing Platform forwards unknown flags (`-nr:false`, `--disable-build-servers`) to the test app, which refuses them — put build switches on the build step and run tests with `--no-build` — from spec 0001.
- ArchUnitNET `Types()` holds only loaded assemblies; a rule about an external package (an SDK) finds nothing — use `Types(true)` (referenced types) and plant the self-test violation in an assembly the architecture does not load — from spec 0001, review round 1 (H-1).
- EF Core read-modify-write without a concurrency token loses updates under parallel requests: counters and single-use tokens need one atomic SQL statement (`INSERT … ON CONFLICT … DO UPDATE … RETURNING`, or `UPDATE … WHERE <expected value>` and check the affected rows) or a concurrency token. `SqlQuery` with `RETURNING` must run uncomposed (`ToListAsync` without operators) — from spec 0002, review round 1 (H-1, M-1).
- ArchUnitNET `MethodMembers()` (and `NotCallAny`) also holds only loaded assemblies; a call into EF Core or another package is never seen — check `MethodCallDependency` targets with `FollowCustomCondition`, and prove it with a planted call — from spec 0002, BUILD (A7 self-test).
- nArchitecture `AuthorizationBehavior` lets the role claim `"Admin"` pass every request (a hidden superuser) — register `SecuredRequestAuthorizationBehavior` instead and list Admin explicitly where it is allowed — from spec 0002, PLAN.
- A single-use token exchanged twice at start-up (React StrictMode runs effects twice) ends the session as a replay — run the start-up exchange once and share one in-flight exchange between callers — from spec 0002, BUILD.
- A feature folder named `System` shadows the `System` namespace — name it after the capability (`SystemStatus`) — from spec 0001.
- The same holds for a domain type: a namespace segment named like an entity (`Features.SecondFactor`) hides the type `SecondFactor` inside it — use the plural (`SecondFactors`) — from spec 0004, BUILD.
- A fast unsalted hash protects only high-entropy secrets (≥128 bits, like the session token); short random codes (a 50-bit recovery code) are enumerated from a dump — store them under a keyed hash (HMAC with a key outside the database) — from spec 0004, review round 1 (M-1).
- A sign-in step after the password must not end the failure series early: reset the lock count only when the whole sign-in completes, or a guesser re-enters the password to wipe out wrong codes — from spec 0004, BUILD.
- The secrets scan covers all fetched branches — an allowlist entry must reach every open branch (ADR-0002) — from 0003 A-5.
- A narrow-screen media rule of the same specificity overrides an earlier modifier class on the same element (`.app-main` beat `.auth-main`): give the modifier two classes — from spec 0004, review round 5 (B-26).
- Ending a user's sessions with one statement misses a session being created in parallel — the creator re-checks the user's state under a shared lock, and every continuation re-checks it — from spec 0005, review round 1 (H-1).
- An explicit row lock added at the start of a transaction changes its lock order: every path that updates the same rows takes them in one order (organization, dependent rows, user) or the database answers a deadlock as a 500 — from spec 0005, review round 2.
- i18next also interprets `$t()` nesting, `{{x, format}}` and `{{- x}}` in resource text — validate admin-entered translations against the strict `{{name}}` grammar and disable nesting — from spec 0006, review round 1 (M-1).
- Two autocommit writes to dependent rows of one parent leave a gap a concurrent delete can land in — write them in one transaction, and have the deleter first lock the row without its state condition (under READ COMMITTED a conditional `UPDATE`/`DELETE` skips a row whose committed version does not match, without waiting) — from spec 0007, review round 1 (M-1).
- A lock on a referenced user (e.g. a position's hiring manager) must come after the organization row: AdministratorGuard locks tenant then user; the reverse deadlocks — from spec 0008, review round 1 (I-3).
- An entity named `Application` is hidden by the `AnewHr.Application` namespace inside the solution — name it `JobApplication` (table `applications`) — from spec 0010, BUILD.
- MVC logs every action's arguments at Trace through the record's generated `ToString`, so a request record with personal data puts it in the logs — override `ToString` on requests, commands and answers that carry personal data, and assert the captured log lines — from spec 0010, BUILD (AC-9).
- An INSERT with a foreign key takes FOR KEY SHARE on the referenced row (tenant, user), which waits for a FOR UPDATE there — count FK targets in the lock order (spec 0009, review round 1).
- A parallel race test can pass without hitting the race — assert the race was hit (the other side observed waiting) and pair it with a deterministic PostgreSQL test — from spec 0004 (L-a/F-1).
- A generated EF migration can silently miss a column (spec 0009: the record's get-only `int?` `PlaceBefore`/`PlaceAfter` were left out) — read every generated `CreateTable` against the outline and map such properties with an explicit `builder.Property(...)` — from spec 0009, BUILD step 3.
- `dotnet ef migrations remove` needs a reachable database — to redo a migration not yet pushed, delete its two files, `git checkout` the snapshot and generate again; never edit the snapshot by hand — from spec 0009, BUILD step 3.
- Focus moved while a modal keeps the page `inert` is silently dropped, and jsdom doesn't implement `inert` — move focus after the dialog unmounts, and test for it (spec 0009, VERIFY round 1).
- System.Text.Json escapes non-ASCII and `+` by default, so a raw-body ShouldNotContain on such text proves nothing. Check the decoded values (walk the JSON and collect every string), and a phone also as its digits. MVC's output formatter relaxes the escaping today, which a changed encoder or another serializer undoes. From spec 0010, review round 1.
- A provider SDK or Microsoft.Extensions.AI can put the key or the prompt where no one looks: the Anthropic SDK has its own OpenTelemetry switch (on unless `OpenTelemetry = false`), IHttpClientFactory adds logging handlers to every named client (`RemoveAllLoggers()`), MEAI's `UseLogging`/`UseOpenTelemetry` log messages, and an SDK exception's message can echo the request — switch each off, rewrap failures by reason only, and prove it with a Trace-level log capture and an ActivityListener — from spec 0013, BUILD.
- The Anthropic .NET SDK (13.17) sends `ApiKey` as `Authorization: Bearer`, not `x-api-key`, and `AsIChatClient` maps `ChatResponseFormat.ForJsonSchema` to `output_config.format` — check such wire details offline with a capturing handler before trusting them — from spec 0013, BUILD step 4.
- `SELECT … FOR UPDATE`/`FOR SHARE` needs the `UPDATE` right — the application identity has it on ordinary tables only; never lock rows of an append-only table — from spec 0012, PLAN.
- An append-only trigger raises SQLSTATE 42501, the same code as a missing right — a test that means one of them asserts the message too (`permission denied for table …` vs `<table> is append-only`) and runs as the identity it means (the owner for the trigger) — from spec 0012, BUILD.
- C# `string.Length` and JS `.length` count UTF-16 units; PostgreSQL `char_length` and `varchar(n)` count code points, so "Uygun 👍👍" passes a length validator and then fails the database check with a 500 — count runes (`EnumerateRunes().Count()`, JS `[...s].length`) where a database check enforces a length — from spec 0011, review round 1 (M-1).
- System.Text.Json's `JsonStringEnumConverter` reads enum names without case and reads `"a, b"` as a combination, even with a naming policy and `allowIntegerValues: false`, so `"STRONG"` passes a schema listing `"strong"` — read a value that must be exactly one listed name (an engine answer) with an own converter matching the names ordinally — from spec 0013, review round 1 (L-1).
- A focused button made `disabled` while it works drops focus to the page body — keep it focusable with `aria-disabled` and ignore a second press with a synchronous in-flight guard (a ref, not state) — from specs 0011 and 0013, VERIFY round 1.
- An answer cut off at the output limit (Anthropic `stop_reason: "max_tokens"`, MEAI `ChatFinishReason.Length`) is not a passing glitch: asking again spends the same limit on the same input, and on Claude Opus 5.5 / Sonnet 5.5 thinking counts against that limit — end the call on Length, and set the task's effort explicitly — from spec 0014, review round 1 (M-1).
- A route element stays mounted when only its parameters change (back, forward): state and running requests of `/positions/p-1` live on under `/positions/p-2` — key the screen by the id — from spec 0014, review round 1 (L-3).
- A generated EF migration and its Designer are written with CRLF on Windows, so a script that appends SQL by matching `\n` text lands it after the class or not at all — normalize the three migration files to LF first (`.gitattributes` keeps them LF) and put hand-written SQL inside `Up`/`Down` — from spec 0015, BUILD.
- A generated EF migration missed a get-only column again (spec 0015: the record's `At`) — map every get-only property explicitly in its configuration and read the `CreateTable` against the entity — from spec 0015, BUILD (as spec 0009).
- jsdom's `FormData`, `File` and `Blob` are not the ones Node's fetch and its multipart parser accept: a form sent in a test fails before a handler sees it, and `request.formData()` throws in the handler — tests write the form out as multipart before the mock server's fetch (`web/src/test/formDataFetch.ts`), handlers read the body as text, and a test answer's body is a string, not a jsdom `Blob` — from spec 0015, BUILD.
- PdfPig has no decompression or depth limit: a 5 MB PDF is not a 5 MB parse (a 1 MB file of compressed spaces became 1 GB, 2.5 GB peak) — inflate and count every Flate stream under a budget, and limit nesting, before the parser sees the file (`PdfStreamScan`) — from spec 0015, review round 1 (M-1).
- .NET's `ZipArchive` stops an entry's stream at its declared size, so a zip header that lies low truncates the part instead of expanding it — a test meaning the product's own streaming count must feed it a stream that does not stop, or it passes on the library's behaviour — from spec 0015, VERIFY round 1 (F8).
- MVC's form value providers read the whole request form during model binding, before the action and its access check, and turn a body over the limit into a framework validation 400 — switch them off for an upload action (`NoFormBinding`) and read the form after the check — from spec 0015, VERIFY round 1 (F1), review round 1 (L-3).
- A server that answers before reading an over-limit body and then closes the connection makes the client see a reset, not the answer — read the rest into nothing (bounded) before answering, and refuse an over-size file in the client before sending — from spec 0015, VERIFY round 1 (F1).
- `string.Normalize` throws on text that is not well-formed UTF-16 (a lone surrogate an engine answer can carry) — normalize for a comparison inside a guard, and never store the normalized form in place of what was sent — from spec 0014, review round 1 (L-4).
- A PDF dictionary's text is the attacker's: a filter name inside a string, under `/DecodeParms`, written with a `#xx` escape, or data after a lone CR all hid a Flate bomb from a scan that read the dictionary — measure the data after every `stream` keyword whatever the dictionary says, tokenize strings and names when walking structure, and refuse what cannot be measured (an encrypted file) — from spec 0015, review round 2 (M-1, I-2).
- PdfPig's `BaseFilterProvider` methods are not virtual, so a subclass cannot intercept a decode — implement `IFilterProvider` and wrap a lookup over your own counted filters (`PdfDecodeGuard`); PdfPig may swallow an exception thrown in a decode, so keep the first refusal and ask for it after every page — from spec 0015, fix round 2 (M-1).
- A .NET regex that can start a match at every position of a long run backtracks quadratically: an unanchored `[...]+@`, `\p{Lu}\p{L}{2,}…` without a lookbehind, and `[\s:]+$` took 5–51 s on one 100,000-character line — put a lookbehind that forbids starting inside the run, trim in code instead of matching to `$`, anchor tail searches to the line's end, and give every pattern a match timeout — from spec 0015, review round 2 (M-3).
- A masking rule that fires on a word is an evidence-destroying rule: `Health`, `Sağlık`, `Visa`, `Photo`, `road`, `St.`, `Daire` and `nee` inside `need` all start ordinary CV lines — require a value-shaped tail or a separator for a label that is also a word, whole words for triggers, and the address's shape rather than its word, and pair every "masked" test with "stays" tests — from spec 0015, VERIFY round 2 (R2-F1), review round 2 (L-1, M-2).
- PdfPig allocates from `/DecodeParms` (predictor `/Columns`, CCITT `/Columns` × `/Rows`) before any output exists, so counting a decode's output bounds nothing (a 681-byte PDF allocated 564 MB; `/Columns 0` with a predictor looped forever) — bound the parameters before the decode, refuse filters the text path never needs, and assert the allocation (`GC.GetAllocatedBytesForCurrentThread`) over every hostile shape, not only the refusal code — from spec 0015, review round 3 (M-1).
- Widening a masking rule for precision silently costs recall: heading words that also name institutions (`Teknik`, `Open`, `Work permit`) ended a references block and let the referee through — a word that ends a block must not form an institution's name or a label (check the label first), and every "stays" test of a block end is paired with a "masked" corpus of institutions and labels inside the block — from spec 0015, review round 3 (M-2).
- Inside a block of third-party or personal data, never guess where it ends: a "share of heading words" rule let `Training Manager`, `Faculty of Education` and `Eğitim Fakültesi` end a references block after three rounds of patching words — end such a block only at an exact listed heading (normalised) or a line made only of heading words, list the real section names generously instead, and generate the recall corpus from the code's own word list (every word × title and institution nouns) so a word added to the list fails a test — from spec 0015, review round 4 (M-1, R-06).
- Removing a cap makes the completeness of whatever ends the block unbounded: an uncapped references block ending only at listed headings lost every later section when the CV wrote `Deneyimlerim`, `İş Tecrübeleri` or `Experiences` — before uncapping, normalise the end condition (one plural or possessive suffix off the last word, matched against the list as written, never inflecting the list), list the core-section synonyms, open the uncapped block only at a section-level heading (not a `Referans:` label under a job), and test it with a corpus of real heading variants each followed by evidence that must be kept — from spec 0015, review round 6 (M-1, R-06).
- A line count is not a block end: a job's `Referans:` label reusing the 12-line cap of a personal block masked the next two jobs — give every block an end that describes its content (a job label's referee ends at the next line with a work-date range, a listed heading, or the few lines a referee takes), and test it with the content that follows it in real CVs, not with filler lines — from spec 0015, VERIFY round 5 (R5-F2, R-06).
- Measure a text's length after the same normalization used to compare or show it, never on the raw input: a passage `"    .NET    "` passed a 10-character lower bound measured on the engine's raw text and was compared as 4 characters — normalize (NFC, white-space runs as one space, trim) first, then bound what is compared and shown, and test padded inputs on both sides of each bound — from spec 0016, review round 1 (M-1).
- Compare engine text with CV text in the same fold that masking uses (compatibility forms): an explanation check reading words in NFC only let `fi` pass for the CV's `ﬁ` and a full-width word — fold both sides with the shared `CompatibilityFold`; keep a passage match (shown as the CV's own words) exact and document where the two folds differ — from spec 0016, review round 2 (L-1).
- A format character that stands between words must not join them: an invisible character (every `Cf` and the other default-ignorable code points) is a joiner inside a word or a separator between words, and each single reading patched in turn (drop it: a zero-width space joins two words; split on it: a soft hyphen splits one) let a quote escape — mark the whole set before the fold and read product-side reference text (the CV) under both global readings; untrusted text holding the set is refused (next trap) — from spec 0016, review round 3 (L-1, R-06), corrected by review round 4 (M-1).
- Don't search every interpretation of ambiguous untrusted text; refuse the ambiguity at the boundary you control (fail closed), and time the adversarial input: searching every reading of an engine explanation's invisible characters closed every disguise but cost seconds and gigabytes per row on a crafted CV, without a budget or a deadline — an explanation holding any such character is now an invalid answer (re-asked, then *invalid answer*), the check is one linear pass, and a unit test times the adversarial input against a stated bound — from spec 0016, review round 4 (M-1, R-06).
- Date inputs compared with the server's today use utcToday()/shiftDate() (UTC calendar), never the local Date getters: at 22:30 UTC a browser east of UTC (Istanbul, 01:30) already offers tomorrow, which the server refuses — take today, `min` and `max` from `utcToday()`/`shiftDate()` in `candidateApi.ts` and test with a faked late-evening UTC time in a zone east of UTC — from spec 0018, review round 1 (M-2).
- Don't let two white-space quantifiers take the same run (`\s*(?:sep)?\s*`, `[ \t]*[:]?[ \t]*`): on a long run that then fails, .NET's backtracking tries every split — one match quadratic, cubic with a third run — and the 1 s match timeout refuses the file on a loaded machine; make each run atomic (`(?>\s*)`), and time a pattern by the ratio against a four times shorter input (fastest of several runs), never by one wall-clock run — from B-141 (spec 0015's tail patterns).
- EF Core orders one table's inserts by primary key, not by the order the entities were added: a bulk move added its audit entries oldest application first, but random-order Guid keys gave them an identity `sequence` in key order — when rows of one table must take an order from the database (an identity, a trigger), hand out keys that sort in that order (ascending Guid v7 drawn in advance, then assigned in the intended order) and test the stored order — from spec 0020, BUILD step 4.
- A ratio of two millisecond timings is noise under the parallel test load: a linear pattern measured 2 ms and 15–18 ms (8–10×) for a four times longer run, and the quote check's one-pass join 3.5 ms and 97 ms (×25–27) for eight times the pieces — judge the ratio only above an absolute floor the bug would far exceed (prove it by reverting the fix), keep a timeout for the worse case, and put the timing class in an xUnit collection with `DisableParallelization = true` — from B-144 (and spec 0016's quote-check timing case, found with it).
- .NET `ToLowerInvariant` keeps `İ` (U+0130) while PostgreSQL `lower()` under a libc or ICU locale maps it to `i`, so a byte-identical e-mail was not found on file — never compare a .NET-folded key with a database-folded one: compute a key by one rule both sides share by construction (`EmailKey.Of` folds A–Z only, as `lower(email COLLATE "C")` does whatever the locale), use the same expression in the query and its index, and test with `İ`, `ı` and `I` against the real database — from spec 0022, VERIFY round 1 (F-1), review round 1 (M-1).
- Query-string scrubbing must not rely on a single decode: a key dropped by a filter that decoded the address once still reached the host's "Request starting" line double-encoded (`%2561nhr_…`), without its marker, and in a path segment, where MVC also logs it among the action's arguments at Trace — judge every query name, value and path segment as sent and after each of a bounded number of percent-decodings (treat one that still decodes further as a match), look for the secret's shape as well as its marker, rewrite the request before the host logs it (an `IHttpContextFactory` decorator), keep only the parameters an endpoint reads, and prove it with a Trace-level capture — from spec 0023, review round 1 (L-2) and VERIFY round 1 (F-1).

## Enforced by tooling
<!-- Wired into scripts/check (scripts/check.conf); review does not re-litigate these. -->
- Compiler warnings are errors (`Directory.Build.props`, and `-warnaserror` in the build step).
- Code style: `.editorconfig`, checked by `dotnet format --verify-no-changes`.
- Architecture rules A1, A2, A3 and default deny: ArchUnitNET tests with planted-violation self-tests.
- Front end: ESLint (`--max-warnings 0`), `tsc --noEmit`, and i18n tests that fail on a missing key.
- Secrets: gitleaks (full profile). Vulnerable packages: NuGet and pnpm audits (full profile).
- Package versions: central management (`Directory.Packages.props`), packages from nuget.org only (`nuget.config`).
