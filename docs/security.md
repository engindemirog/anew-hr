# Security

> Baseline rules agents must honor in every plan and review. Sensitive areas S1–S7 are listed in
> `docs/domain.md`.

## Secrets
- Secrets never enter the repo, specs, prompts, or chat. `.env` is gitignored; provide `.env.example`.
- Agents never print secret values, even when debugging.
- Development secrets: `dotnet user-secrets` and `.env` (both outside git). The two database
  connection strings (Database identities, below), for example:
  `dotnet user-secrets set ConnectionStrings:AnewHr "Host=localhost;Port=5432;Database=anewhr;Username=anewhr_app;Password=$APP_PASSWORD" --project src/AnewHr.WebAPI`
  and
  `dotnet user-secrets set ConnectionStrings:AnewHrMigrations "Host=localhost;Port=5432;Database=anewhr;Username=anewhr_owner;Password=$OWNER_PASSWORD" --project src/AnewHr.WebAPI`.
  No credential, not even a local placeholder, is committed. The access-token signing key likewise:
  `dotnet user-secrets set Auth:SigningKey "<at least 32 random bytes>" --project src/AnewHr.WebAPI`;
  in production an environment variable (`Auth__SigningKey`). The app refuses to start without one.
  The second-factor secret key (spec 0004) the same way, as 32 random bytes in base64:
  `dotnet user-secrets set Auth:SecretKey "$(openssl rand -base64 32)" --project src/AnewHr.WebAPI`;
  in production `Auth__SecretKey`. The app refuses to start without it. Keep it apart from database
  backups: with both, the authenticator secrets can be read. Losing it switches every second factor
  off in effect (codes can no longer be checked), so back it up like the database itself. Since
  spec 0015 it also seals every stored CV (a subkey derived with HKDF, info `cv-documents`): losing
  it loses every stored CV and its evidence text for good. Spec 0016 seals the match matrix's quoted passages and
  explanations with a second subkey (info `match-evidence`, bound to tenant, assessment and criterion). Spec
  0018 seals interview question suggestions with a third (info `kit-suggestion`, bound to tenant, answer and suggestion).
  Spec 0024 seals webhook signing secrets with another (info `webhook-signing-secrets`, bound to tenant and
  endpoint): losing the key makes every endpoint's secret unreadable — its deliveries fail unsent; delete and add
  the endpoints again.
- **Database identities (spec 0012, ADR-0003).** The product uses two PostgreSQL logins:
  - the **application identity** (`ConnectionStrings:AnewHr`, e.g. `anewhr_app`) — the only one the
    serving product connects as. It owns nothing, is no superuser, cannot create roles or databases,
    belongs to no role, and cannot create anything in the schema. It may read, add, change and remove
    rows of ordinary tables and use their sequences; on **append-only tables** (every table carrying a
    trigger named `<table>_append_only`: the change records and the audit log) it may only read and
    add. It has no right to empty, reference or put a trigger on any table, and none on
    `__EFMigrationsHistory`. So the serving process cannot switch a trigger off, rewrite or empty a
    record, or change the schema, whatever SQL it is tricked into running (S6, BR-08);
  - the **owner identity** (`ConnectionStrings:AnewHrMigrations`, e.g. `anewhr_owner`) — owns the
    database and its objects and runs the **migration run**: pending EF migrations, then the
    application identity's rights and default rights, in one code path. The rights are re-applied on
    every run (idempotent) and live outside the migration history, so a table added later is usable
    by the application identity at once, and a later append-only table is limited to read and add by
    the next run. Default rights cover only tables the owner identity creates: change the schema
    only through the product's migration run.
  - **Fail closed.** At start the product checks its own identity and **refuses to start** when it is
    a superuser, may create roles or databases, belongs to a role, owns an object, may create in a
    schema, is the migration identity, may change, remove or empty an append-only table, or holds
    `TRUNCATE`/`REFERENCES`/`TRIGGER` on a table. It logs one Critical line, "Refusing to start: …", and
    exits with code 1 without serving. The line names the role and the causes
    (`superuser`, `create-role-or-database`, `member-of-role`, `owns-objects`, `can-create-in-schema`,
    `is-migration-identity`, `append-only-writable`, `structural-rights`), never a credential. A
    database that is not ready yet (starting up, too many connections, connection refused or timed
    out) is tried again for about 30 seconds. The check is skipped — the product starts degraded as
    before and checks at the next start (backlog B-71) — only when the database stays unreachable for
    that whole time ("unreachable"), or when it refuses the login or the database, or the setting is
    unusable ("cannot connect", logged with the SQLSTATE and the server's text, e.g. `28P01:
    password authentication failed for user "anewhr_app"`).
  - **One-time provisioning** (development, demo, every deployment), as a database administrator. The
    passwords are generated here and stored only in your secret store. They reach psql as exported
    environment variables read with `\getenv` (psql 15 or later), never on its command line, where
    other users of the machine could see them in the process list:

    ```sh
    export OWNER_PASSWORD="$(openssl rand -hex 24)"
    export APP_PASSWORD="$(openssl rand -hex 24)"
    psql -h localhost -U postgres <<'SQL'
    \getenv owner_pw OWNER_PASSWORD
    \getenv app_pw APP_PASSWORD
    CREATE ROLE anewhr_owner LOGIN PASSWORD :'owner_pw';
    CREATE ROLE anewhr_app LOGIN PASSWORD :'app_pw';
    CREATE DATABASE anewhr OWNER anewhr_owner;
    SQL
    ```

    Grant the application identity nothing yourself: the migration run grants exactly its rights.
    The product never creates roles and never holds an administrator credential. A database extension
    a later migration needs (pgvector) is created by the administrator if the owner identity may not.
  - **Development:** set both user secrets (above) and start the product as usual
    (`dotnet run --project src/AnewHr.WebAPI`): start-up migration (`Database:MigrateOnStartup`, on by
    default) runs as the owner identity, then the product serves as the application identity. Without
    `ConnectionStrings:AnewHrMigrations` nothing is migrated and the log says so; the product never
    falls back to migrating with its own connection.
  - **Production:** environment variables `ConnectionStrings__AnewHr` (the application identity) and,
    where migrations run, `ConnectionStrings__AnewHrMigrations` (the owner identity). With start-up
    migration on, the owner credential sits in the serving process's configuration (ADR-0003, Costs).
    **Recommended for SaaS — migrate-only:** run the same program as a separate step before each
    release, `dotnet AnewHr.WebAPI.dll migrate` (from source: `dotnet run --project src/AnewHr.WebAPI --
    migrate`), with both variables set. It applies migrations and rights, listens on nothing, and
    exits `0` on success or `1` with a log line naming the failure (never a credential). The serving
    process then gets `ConnectionStrings__AnewHr` alone and `Database__MigrateOnStartup=false`. If the
    migrate-only step is not given the application connection string, name the application identity
    with `Database__AppRole` (lower-case letters, digits and underscores).
  - **Upgrading an existing installation** (any machine or deployment from before spec 0012, which used
    one connection string): its current login owns every table, so it **becomes the owner identity**;
    no data moves. Once, as a database administrator, create the application identity:

    ```sh
    export APP_PASSWORD="$(openssl rand -hex 24)"
    psql -h localhost -U postgres <<'SQL'
    \getenv app_pw APP_PASSWORD
    CREATE ROLE anewhr_app LOGIN PASSWORD :'app_pw';
    SQL
    ```

    Then move the old connection string to `ConnectionStrings:AnewHrMigrations`
    (`Migrations` added to the setting's name; in production `ConnectionStrings__AnewHrMigrations`),
    set `ConnectionStrings:AnewHr` to the new `anewhr_app` login, and start the product (or run
    migrate-only first): the migration run grants the rights, then the start-up check passes. A
    product started with only the old owner connection string refuses to start with
    `is-migration-identity`/`owns-objects` in its message — that is this step missing.

    **If the old login is the bootstrap superuser** (`postgres`, the login that created the cluster —
    common on a developer machine), choose one of two paths:
    - *Keep it as the owner identity* (the steps above, unchanged). Development may keep start-up
      migration; a deployment runs **migrate-only** with it and gives the serving process
      `ConnectionStrings__AnewHr` alone and `Database__MigrateOnStartup=false`, so the superuser
      credential never sits in the serving process.
    - *Move ownership to a dedicated owner login.* `REASSIGN OWNED BY postgres` does not work here (the
      bootstrap superuser owns the system's own objects, which cannot be reassigned), so run this once as
      that administrator, in the product's database (`-d anewhr`), after creating the application
      identity as above:

      ```sh
      export OWNER_PASSWORD="$(openssl rand -hex 24)"
      psql -h localhost -U postgres -d anewhr <<'SQL'
      \getenv owner_pw OWNER_PASSWORD
      CREATE ROLE anewhr_owner LOGIN PASSWORD :'owner_pw';
      ALTER DATABASE anewhr OWNER TO anewhr_owner;
      DO $$
      DECLARE
          change record;
      BEGIN
          FOR change IN
              -- Tables, views and free-standing sequences (a column's own sequence follows its table).
              SELECT format('ALTER %s %s OWNER TO anewhr_owner',
                            CASE c.relkind WHEN 'S' THEN 'SEQUENCE' WHEN 'v' THEN 'VIEW'
                                           WHEN 'm' THEN 'MATERIALIZED VIEW' WHEN 'f' THEN 'FOREIGN TABLE'
                                           ELSE 'TABLE' END,
                            c.oid::regclass) AS statement
              FROM pg_class c
              WHERE c.relnamespace = 'public'::regnamespace
                AND c.relkind IN ('r', 'p', 'v', 'm', 'f', 'S')
                AND c.relowner <> 'anewhr_owner'::regrole
                AND NOT EXISTS (SELECT 1 FROM pg_depend d
                                WHERE d.classid = 'pg_class'::regclass AND d.objid = c.oid AND d.deptype IN ('a', 'i', 'e'))
              UNION ALL
              -- Functions (the append-only triggers' functions among them).
              SELECT format('ALTER ROUTINE %s OWNER TO anewhr_owner', p.oid::regprocedure)
              FROM pg_proc p
              WHERE p.pronamespace = 'public'::regnamespace
                AND p.proowner <> 'anewhr_owner'::regrole
                AND NOT EXISTS (SELECT 1 FROM pg_depend d
                                WHERE d.classid = 'pg_proc'::regclass AND d.objid = p.oid AND d.deptype = 'e')
              UNION ALL
              -- Free-standing types: enums, domains, ranges (a table's row type follows the table).
              SELECT format('ALTER TYPE %s OWNER TO anewhr_owner', t.oid::regtype)
              FROM pg_type t
              WHERE t.typnamespace = 'public'::regnamespace
                AND t.typtype IN ('e', 'd', 'r')
                AND t.typowner <> 'anewhr_owner'::regrole
                AND NOT EXISTS (SELECT 1 FROM pg_depend d
                                WHERE d.classid = 'pg_type'::regclass AND d.objid = t.oid AND d.deptype = 'e')
          LOOP
              EXECUTE change.statement;
          END LOOP;
      END
      $$;
      SQL
      ```

      Then `ConnectionStrings:AnewHrMigrations` is the new `anewhr_owner` login (not the superuser's)
      and `ConnectionStrings:AnewHr` the `anewhr_app` login; run migrate-only (or start the product).
      Extension objects (`deptype = 'e'`) stay with the extension. On a re-run keep the password you
      stored the first time: the role already exists, so the newly exported `OWNER_PASSWORD` is not applied.

    An old login that is **not** the bootstrap superuser (a login created for the product, superuser
    or not) simply stays the owner identity; to move ownership to a dedicated login anyway,
    `ALTER DATABASE anewhr OWNER TO anewhr_owner;` and `REASSIGN OWNED BY <old login> TO anewhr_owner;`
    in that database work as written.
  - **Tests:** the integration fixture creates both identities with random per-run passwords
    (`docs/testing.md`), so the whole suite runs on the split.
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
- **File uploads (CVs, spec 0015):** HR Specialists and HR Managers only, decided before any lookup —
  and before the body is read: the secured pipeline's own check runs first (same session checks and
  codes; the upload and replace commands are still checked themselves), and MVC's form binding is off
  for the upload actions, so nobody else makes the server read a form. At most 5 MB: the request is
  capped at 5 MB + 64 KB; a longer body — declared by its length or streamed in chunks — is read to its
  end and discarded up to 64 MB (never kept) and answers 400 `cvs.too-large`, so the client receives the
  answer instead of a connection reset; past 64 MB the server stops reading and closes the connection
  (the web app never sends a file over 5 MB: it refuses it before sending). A malformed multipart body is
  `cvs.damaged`. PDF or DOCX recognized by content (magic bytes), never by name or declared type; the
  uploaded file name is never read, stored or logged (it often holds the person's name). Parsing is
  behind `ICvTextExtractor` (`Infrastructure/Documents`): a PDF with PdfPig (no script, no font fetch,
  at most 20 pages) after a pre-scan, since PdfPig has no decompression or depth limit (fix round 1,
  review M-1: a 1 MB file of compressed spaces inflated to 1 GB, 2.5 GB peak memory, 5.4 s). The pre-scan
  trusts no dictionary text (fix round 2, review M-1: a filter name inside a string, under `/DecodeParms`,
  written with a `#xx` escape or after a lone CR hid a bomb): the data after **every** `stream` keyword
  followed by an end of line is inflated into nothing as zlib and as raw deflate, layer after layer (at
  most 4), and counted against 50 MB for the whole file (`cvs.pdf-limits` past it); the scan is linear
  (at most 10,000 stream keywords, each one's input bounded) and a token pass — comments, literal and hex
  strings, names with their escapes decoded — refuses dictionaries and arrays nested deeper than 100 as
  `cvs.damaged`. PdfPig then decodes only through a guard (`PdfDecodeGuard`, its `FilterProvider`):
  Flate is inflated and counted before PdfPig inflates it, ASCII85 and hex output is counted after the
  decode (ASCII85 or hex around a bomb, a filter named through an indirect object), the whole reading at
  most 4 × 50 MB. Counting output alone does not bound memory: PdfPig allocates from a stream's
  `/DecodeParms` before any output exists (fix round 3, review M-1: a 681-byte file made it allocate
  564 MB for a Flate predictor's rows, a 646-byte file 364 MB for a CCITT bitmap of `/Columns` ×
  `/Rows`; a predictor row of 0 bytes made it loop forever). So the parameters are bounded before the
  decode: a Flate predictor's row, read as PdfPig reads it, must hold 1 byte to 64 KB and fit three
  times in what is left of the budget (`cvs.pdf-limits`), and Flate's output beyond what it inflated
  (the last row's padding) is counted too; LZW and run-length (expansion not measured), the image codecs
  CCITT, JBIG2, DCT and JPX (the text path never decodes an image: pictures stay undecoded, so a scanned
  page is still *No text found*), and filter names PdfPig does not know are `cvs.damaged` when PdfPig
  decodes them. Every hostile shape of review rounds 1–3 is asserted refused within 100 MB allocated on
  the reading's thread, and a test lists every filter PdfPig ships with its decision, so an upgrade that
  adds one fails until it is decided. Every encrypted
  PDF is refused as `cvs.protected` — a user password, and an owner password with only usage
  restrictions too (spec 0015 Revision 1: an encrypted stream cannot be measured before decryption); the
  message tells HR to ask the candidate for an unprotected copy. A failure of the scan itself is
  `cvs.damaged`, never an error answer. A DOCX with the BCL only — the archive is checked before any part is read (at most
  1,000 entries, 25 MB declared and really unpacked, each entry at most 100 times its compressed size;
  .NET's reader also stops an entry at its declared size, the product's own count does not rely on it),
  macros, ActiveX parts (by name, by content type, or through a `/control` relationship anywhere) and
  every external relationship but a hyperlink (fix round 2, review L-3: an external image, package or
  font too) refused as `cvs.macros`, a Word template is not a DOCX, a DTD refused (no entity is
  ever resolved), only `word/document.xml` read; at most 100,000 code points of text; a 10 s reading
  deadline. Every refusal has its own reason and stores nothing; these refusals are the CV commands'
  validation (they have no FluentValidation validator: the ids are route GUIDs, the file is checked here,
  on the path a later import takes too). **Residual (extraction):** objects inside compressed object streams are not walked for nesting (nesting up to 2,000,000 levels was
  measured harmless: refused or read in < 250 ms, < 100 MB); one pathological page can run past the
  deadline; extraction runs in the serving process (B-92, B-135). The original and the masked evidence text are stored
  **encrypted** in the database (AES-256-GCM, a subkey of `Auth:SecretKey`, bound to organization,
  candidate, CV and part, so a sealed value moved to another row does not open and is answered as an
  error, never as another person's file); no unmasked text is stored. Downloads go as an attachment
  named `A-NNNN-cv.pdf|docx`, `X-Content-Type-Options: nosniff`, every CV answer `no-store`. Replace
  and remove delete the stored file and text; after the retention end only removal is possible.
  Every upload, replace and remove appends one CV record (no file, name or text); logs name the
  candidate by business id only and no CV carrier prints its content (`ToString` overrides,
  `CandidateCvRulesTests`).
  - **Masked evidence text (rules, `EvidenceRedactor`).** Replaced: the recorded name in any case,
    diacritic or compatibility form (NFKD: ligatures, full-width letters), its parts written together
    (`AYŞENUR`), letter-spaced (`A Y Ş E`), a middle initial between its parts, and a maiden name after
    `née` / `kızlık soyadı` / `maiden name`; e-mails; phones (Turkish, international and United Kingdom
    forms, the recorded phone in any spelling, a number split across a line break); links with and
    without a scheme, `@handles`, a handle after a platform's name (`Instagram: x`, `Skype: live:x`),
    lower-case domains also under two-part endings (`.co.uk`, `.com.tr`) and any domain holding a part
    of the recorded name; Turkish national ids (11 digits, checksum) and UK National Insurance numbers
    anywhere; address lines; and whole lines holding a personal detail — date or place of birth, age,
    gender, pronouns, marital status, nationality, visa or work permit, military service, driving
    licence, religion, health, disability, blood type, smoking, parents' names, national id, photo —
    labelled with a separator, without one on a line or table cell of at most four words, as a label
    alone on its line (its value is the next line), or in a table row (a DOCX row is one line, cells
    joined by a tab); plain statements of family status (`doğumluyum`, `evliyim`, `annesiyim`,
    `mother of`, `parental leave`); every line under a personal-details or contact heading (at most 12
    lines) or a references heading (no cap since fix round 5; a singular `Referans:` label under a job keeps 12, fix round 6); a full date standing alone in the CV header (before the first section heading,
    at most 15 lines — employment dates are ranges or month and year and come later, so they stay).
    **Fix round 2 (precision; review L-1, M-2, M-3, I-3; VERIFY R2-F1…F5).** The masked text is the
    product's evidence, so a rule masks only text shaped like a personal detail. A label that is also an
    ordinary word (`Health`, `Sağlık`, `Visa`, `Photo`, `Age`, `Din`, `Military`, `Born`,
    `Licence`, …) counts without a colon only before a value-shaped tail (a number or date, yes / no / none,
    a state of service or health, a gender, a marital status, a religion, a nationality, a visa kind, a
    blood group, a licence class, a pronoun set) or, alone on its line, before such a value or another
    label; a personal block ends at a known heading or a heading-like line (`Open-source contributions`,
    `GÖNÜLLÜ ÇALIŞMALAR VE KATKILAR`); a family or birth statement masks its sentence only; an address needs its
    shape (a Turkish street word, an abbreviation after a capitalized name or number, a door or flat
    number, a house number before a street's name and street word, a postcode beside a city at the end of
    a segment — not `road map`, `St. Andrews`, `Daire Başkanlığı` or `ISO 27001`); `née` is a whole word
    (`need`, `Needham` stay). Also caught: labels alone in a column beside their value column, a label at
    the bottom of a page carrying to the next page's first line, a handle after a platform's name with only
    a space (`GitHub kedogruel`; `GitHub Actions` stays) or on the line after `Twitter:`, a letter-spaced
    name split by a wrap, unlabelled pronoun sets (`(she/her)`, `they/them`, `(o/onu)`), and a phone
    split by a line break inside a DOCX paragraph. Every pattern runs in linear time with a 1 s match
    timeout (measured: 100,000 capitals took 50.9 s before, 66 ms after) and masking runs under the
    reading's 10 s deadline; past either the file is `cvs.too-slow`.
    **Accepted over-masking:** a recorded name part inside an employer's or other name (an employer
    named like the surname becomes `[name] Otomotiv`); a section after a personal-details or contact block
    whose heading is neither a listed heading nor made only of heading words (`Sports and Clubs`,
    `Sosyal Kulüpler`) is masked up to the block's 12 lines (fix round 4); after a **references** block
    such a section is masked to the next listed heading or heading-words line, or to the end of the CV
    (fix round 5: the references block has no cap, so the over-masking widened from 12 lines to the
    rest of that section, and to the end of the CV when no listed heading follows; fix round 6 made the
    core sections safe: an experience, education, skills, certificates or languages section ends the
    block also when its heading is inflected or a common synonym — `Deneyimlerim`, `İş Tecrübeleri`,
    `Eğitim Bilgilerim`, `Sertifikalarım`, `Öğrenim Durumu`, `Experiences`, `Professional
    Background`, `Areas of Expertise` — so the over-masking is left to sections such as `Sosyal
    Kulüpler` or `Sports and Clubs`, or a heading inflected beyond one suffix); a singular `Referans:` /
    `Reference:` label directly under a job line masks up to 5 lines after it, ending earlier at the next
    line with a work-date range or a listed heading (fix round 7; fix round 6 masked 12) — a job whose
    employer stands on a line above its dates within those 5 lines is masked; a line in a personal block holding a label stays masked even when it reads as
    a heading; and a short line that reads exactly as a visa's validity or a degree of disability is
    masked whatever it meant (`Visa until 2025` for a job at a card company, `Vize 2026'ya kadar`,
    `Engelli 12` for a project with twelve participants; fix round 4). A year or range after `Visa`, `Health`, `Photo` or `Licence` without a colon is no longer
    over-masked; with a colon it is (`Visa: 2019 – 2022`). **Residual risk (not caught by rules; the screen says
    so):** identity and protected characteristics in free prose beyond the listed statements (`bir çocuk
    sahibiyim`, `I moved here with my wife`, health or religion told in a sentence), nicknames, referees'
    names in prose or in a table without a references or personal-details heading, the referees after
    a referee's department standing alone on its line in the exact words of a section heading, or in
    such words with one plural or possessive suffix (`Research`, `Training`, `Eğitim`, `Training &
    Education`, `Eğitimler`, `Projelerimiz`: the block ends there, as at a real heading; their phones,
    e-mails and links are still masked by their own rules; fix round 5, review round 5 L-1; fix round 6),
    a referee past the 5th line after a singular `Referans:` label directly under a job line, or after a
    line of it holding a work-date range (fix round 7; that dated line itself is kept too, so a
    referee written with a year range on their own line keeps name and title, review round 8 L-1) — also when that label is in fact the
    references section's heading: a singular title-case `Reference:` / `Referans:` directly after the
    last job, with no blank line before it, is read as the job's label, so the referees after its end
    are kept, their phones, e-mails and links still masked by their own rules (review round 7 Low-2,
    pinned by a test; a plural, a capitalised or a colon-less heading, or a blank line before it, opens
    the uncapped block), an unlabelled
    city, a birth date outside the header and away from its label (the longer heading list of fix round
    4 ends the CV header earlier, at the first listed heading, so a birth date after such a heading falls
    under this residual — review round 5 I-3), an ambiguous label before a value the
    lists do not know (`Health: fine` is caught by its colon, `Health fine` is not), a visa, health, photo or licence detail given only as a year or range without a colon and without a validity word (`Vize 2022 – 2025`; fix round 3), and a handle after a
    platform's name with only a space when it is capitalized or an ordinary word.
    **Fix round 3 (review M-2, L-1; VERIFY R3-F3).** A personal or references block ends only at a known
    section or personal heading, or at a line that is visibly a heading: starting with a capital or in
    capitals, one to five words of letters, at least half of them heading words, and not a label line
    (checked first). Words that also form an institution's name are not heading words (`teknik`, `open`,
    `work`, `community`, `research`, `açık`, `kaynak`, `ek`, `bilgiler`, `additional`,
    `information`); the headings they form are listed whole (`Additional information`, `Ek bilgiler`,
    `Research`, `Open source`). So `Orta Doğu Teknik Üniversitesi` and `Open University` under a
    references heading, and `Work permit` in a personal block, no longer end the block (round 2 had let the
    referee or value after them through). A number, a year, a range or a date is a value only of a label
    about birth, age or military service (`Born 1991`, `Askerlik 2014 – 2015`); after `Visa`, `Health`,
    `Photo` or `Licence` it is a project's or job's period and stays (`Visa 2019 – 2022`, `Health 2020
    Programme lead`); a licence's class counts only standing as one (`Licence B`, `Class B`, `B sınıfı`,
    `Full UK`; `Licence A2 English level` stays). A line saying references are given on request
    (`Available on request.`, `İstenildiğinde sunulacaktır.`) stays, also inside a references block.
    **Fix round 4 (R-06; review M-1, L-1, L-2, Info) — the exact block rule.** Inside a personal or
    references block no line is guessed to be a heading (round 3's "at least half heading words" let
    `Training Manager`, `Career Advisor`, `Faculty of Education`, `Eğitim Fakültesi` and `Kariyer
    Merkezi` end the block and the next referee through). A block ends only at (a) a line that,
    normalised — case folded (Turkish `İ`/`ı` included), diacritics dropped, a leading bullet and a
    trailing colon removed, a hyphen, dash, slash or underscore read as a space, `&` read as `and` /
    `ve` with or without spaces around it (`Courses&Seminars`, fix round 5, review round 5 I-4) — equals a listed section or personal heading (en + tr, about 190 section names: `Bilgisayar
    Bilgisi`, `Yabancı Dil Bilgisi`, `Teknik Bilgiler`, `Dil Becerileri`, `Kurs ve Seminerler`,
    `Computer Skills`, `Volunteer Work`, `Courses and Seminars`, …); (b) a line starting with a capital,
    one to five words of letters, not a label line, whose words — `and`, `of`, `the`, `ve`, `ile`
    aside — are **all** heading words (`Leadership Highlights`, `Mesleki Faaliyetler`); or (c) the
    block's 12 lines. A degree of disability is a value of `Disability` / `Engelli` / `Engellilik`
    without a colon (`Disability 40%`, `Engelli %40`, `Engellilik 40`, `Engellilik oranı %40`; a year
    or a number before other words stays: `Disability 40 staff trained`), and a validity is a value of
    `Visa` / `Vize` only (`Visa valid until 2027`, `Visa expires 2026`, `Vize 2026 sonuna kadar geçerli`,
    on a line of at most eight words; `Visa 2019 – 2022` and `Health valid until 2027` stay). Guards: a
    corpus generated from the heading-word list (each word × title and institution nouns, 2,072 lines
    between two referees) and every listed heading ending a block (570 cases).
    **Fix round 5 (review round 5 L-2, L-1, I-1…I-4; VERIFY R4-F1, R4-F2).** Rule (c) now holds for a
    personal-details or contact block only: a **references** block has no line cap and runs to the next
    listed heading, a heading-words line, or the end of the CV, across a page break (round 4's cap let a
    fourth referee, or the tail of a third of five lines, through after the 12th line). A personal or
    contact block keeps its 12 lines: its values carry their own labels or shapes (masked past the cap by
    those rules), and it usually opens the CV, so an uncapped block would mask the whole CV after an
    unlisted heading. Proven: four referees of four lines, six of five lines, numbered referees, a
    references block to the end of the text and across a page, all masked; the section after a listed
    heading kept.
    **Fix round 6 (R-06; review round 6 M-1).** The uncapped references block made an incomplete heading
    list cost every later section, and the list held canonical forms only. Rule (a) now also matches when
    the line's key, with **one** suffix removed from its **last word**, equals a listed key as written —
    Turkish plural and possessive `-ler/-lar`, `-lerim/-larım`, `-lerimiz/-larımız`, `-leri/-ları`,
    `-(ı/i/u/ü)m`, `-(ı/i/u/ü)mız`, `-(ı/i/u/ü)` after a consonant, `-m`, `-mız`, `-sı` after a vowel;
    English `-s`, `-es`; a stem of at least three letters (`Deneyimlerim` → `deneyim`, `Eğitim
    Bilgilerim` → `eğitim bilgileri`, `Experiences` → `experience`). The list is never inflected, so
    no new heading word appears (`Kurum`, `Deneyler` and `Kurs` stay in the block). The core-section
    synonyms are listed whole (`Öğrenim Durumu`, `Çalışma Deneyimi`, `Profesyonel Deneyim`, `Kişisel
    Yetenekler`, `Diğer`, `Professional Background`, `Employment Record`, `Areas of Expertise`,
    `Programming Languages`, `Licenses & Certifications`, …). A one-word value after a label waiting
    for it (`Cinsiyet` / `Diğer`) is the value, not a heading. **Opening the uncapped block:** a line
    whose whole key (with or without a trailing colon) is a references heading opens it, except a job's
    label — the singular `Referans:` / `Reference:` / `Referee:` with its colon, not in capitals, inside
    an experience section, directly after a line of it (no blank line before, not the first line of a
    page) — which opens a block of 12 lines (5 since fix round 7, below). `Referans: <name>` (a value on
    the same line) opens no block. Guard: References → each core-heading variant (54 names and inflected forms, title case and
    Turkish upper case, with and without a colon) → an employer line that is kept, beside fix round 4's
    title and institution corpus.
    **Fix round 7 (R-06; VERIFY round 5 R5-F1, R5-F2; review round 7 Low-1, Low-2).** Fix round 6's job
    label kept the 12-line cap — a line count, not a structural end — and masked the next two jobs of a
    Turkish CV. A job's label now ends at the first line holding a work-date range (`2017 – 2021`,
    `Mart 2017 – Mart 2021`, `03/2017 – 03/2021`, `Jan 2019 – Present`, `2021 – halen` / `günümüz` /
    `devam ediyor`; that line, the next job, is kept), at a listed heading, or after 5 lines (name,
    title, company, phone, e-mail), whichever comes first; a date range does not end a section-level
    references block. A references label with its value on the same line (`Referans: <name> —
    <title>, <phone>`, `Reference: <name>, <title> at <company>`) keeps the label and masks the whole
    value (`Referans: [personal detail]`); a line saying references are given on request stays. A
    personal or contact heading inside an uncapped references block (`Contact:`) keeps it uncapped.
    Spec 0016's engine instructions must forbid using
    protected characteristics; model-assisted redaction stays backlog B-3 and HR's manual marks B-97.
    `RedactionVersion` stays 1: nothing has shipped, so no stored masked text was made by the earlier rules.
- **Prompt injection:** CV text enters the prompt as delimited *data*, separated from
  instructions. Engine output is read only through its schema (BR-05), and no engine output
  triggers an action (BR-01) — an injection can at most distort a label, whose evidence a human sees.
- **Prompt boundary (spec 0013, A9):** every engine call goes through the one gateway
  (`IEngineGateway`); its input is a prompt input type (`IPromptInput`) that may hold only
  `PromptText` (made by named factories for listed sources: posting text, criterion text, criterion
  note; spec 0016: a masked CV page, made only from the page type that `CvReading` alone constructs, and
  a validated language tag), numbers, `bool`, enums and lists of these. No `string`, date, id or entity, and no member
  named like identity data (name, e-mail, phone, consent, birth, age, gender, photo, …): the build
  fails. Name, age, gender, contact data and photo never reach the LLM (S2, S7). Instructions go as
  system text; the input as one delimited JSON data block; the answer is read only if it is exactly
  the task's schema (at most two re-asks, then *Engine unavailable*); an answer stopped at the output limit is
  not asked again (spec 0014, review round 1, M-1).
- **First caller: the posting-to-criteria converter (spec 0014).** Its prompt input is one posting text
  (`CriteriaSuggestionInput.PostingText`); no title, unit, criterion, name, organization or id is sent
  (proven on the request the provider receives). The instructions treat the posting as data, ask for
  passages copied exactly and forbid criteria about protected characteristics. Every suggestion must rest
  on a passage found in the posting, else it is set aside; nothing it answers becomes a criterion without
  a human (BR-01), and each decision is recorded (BR-10). Only HR Specialists and HR Managers ask, read
  and decide suggestions; another organization's position or suggestion is not found, and each
  organization's request uses its own set-up only. Posting text, suggestions and edited criteria are
  never logged (`ToString` overrides on every carrier).
- **Third caller: interview questions (spec 0018).** Its prompt input is, per criterion a person sees as
  `Uncertain` on the newest assessment, the criterion (number, text, type, note), the row's explanation and its
  accepted passages — made only from the opened row type `MatchAssessmentReading` alone constructs (prompt source
  `MatchExplanation`; the passages stay `MaskedCvEvidence`) — and the question language tag. No other row, no
  masked CV page, no human-verdict note, no candidate, business id, application or position is sent. The
  instructions forbid asking about, referring to or hinting at a protected characteristic (named in the task) and
  copying five or more CV words outside the criterion's passages, and say the engine only suggests. **The server
  checks every suggestion and refuses rather than interprets:** an ambiguous or invisible character, a line break
  or a length outside the rules, five consecutive masked-CV words outside that criterion's passages
  (`ExplanationQuoteCheck`), a repeat or a fourth per criterion sets it aside by the rules; a listed
  protected-characteristic word or phrase (English and Turkish, whole words in the shared fold, words of the
  criterion's own text excepted — never its note, so a note warning against a question cannot let it through;
  spec 0018 Revision 1) sets it aside on its own count. Set-aside text is never stored or shown.
  Kept suggestions are sealed (`kit-suggestion`) and deleted with the CV upload the assessment read (`ON DELETE
  CASCADE`); decisions, kit questions and scorecards stay (the kit is the organization's own text). Only HR asks,
  decides and changes the kit; the position's Hiring Manager reads the kit (never a suggestion) and records their own
  scorecard; another position's Hiring Manager and another organization do not find it. Questions, listen-for lines
  and notes are never logged.
- **Second caller: the match matrix (spec 0016).** Its prompt input is the CV's **masked** evidence text by
  page (never the original file, never the unmasked text), the position's criteria (number, text, type,
  note) and the asker's language tag; no candidate, business id, application, position title or posting is
  sent (proven on the request the provider receives). The instructions forbid using, inferring or mentioning
  protected characteristics, treat the CV as data, ask for passages copied exactly, and say the engine only
  assesses — it does not rank, reject or recommend. An answer must cover every criterion once (checked by
  the gateway, re-asked like a wrong shape); a passage counts only when the server finds it in one page.
  **Explanations quote nothing outside the passages (AC-7).** The CV's own words reach a reader only inside
  passages the server found. After the passages of a row are checked, the gateway's answer check
  (`ExplanationQuoteCheck`, from `MatchAssessmentAnswer.Satisfies`) reads the explanation and the masked CV text
  as **words** in the same comparison form the masking uses (`CompatibilityFold`, shared with
  `EvidenceRedactor`; review round 2, L-1): compatibility forms unfolded (ligatures such as `ﬁ`, full-width
  letters), lower case, the Turkish `İ`, `I`, `ı`, `i` folded to one letter, diacritics dropped; then every
  maximal run of letters, digits and marks is a word, and white space, line breaks and punctuation only
  separate. **An explanation holding an invisible character is not a valid answer** (review round 4, M-1; fix
  round 5 under R-06). An invisible character — every format character (`Cf`: soft hyphen, zero-width space,
  joiner and non-joiner, word joiner, `U+FEFF`, `U+180E`, bidi controls, tags) and the other default-ignorable
  code points (combining grapheme joiner, variation selectors in and outside the BMP, Hangul fillers, Mongolian
  free variation selectors, the reserved default-ignorable ranges), looked for after NFC and before the fold —
  has no visible meaning, so it is ambiguous: a joiner inside a word or a separator between words. Every
  interpretation of it in engine text either let a disguise through (a single reading, fix rounds 2–3) or cost
  unbounded work (searching every reading, fix round 4: seconds and gigabytes per row on a crafted CV), so the
  product refuses it at the boundary it controls instead of interpreting it: such an explanation, or one with a
  control character (`Cc` other than tab `U+0009`, line feed `U+000A` and carriage return `U+000D` — e.g.
  `U+0001`, `U+0008`, `U+007F`, `U+0085`, `U+009F`; review round 5, Info-1, the simplest fail-closed rule: how a
  renderer would show one is not interpreted) or with an unpaired surrogate, fails the answer check and is
  asked again like a quote (below). A well-behaved engine
  writes none — the instructions say "Write explanations in plain text without invisible or formatting
  characters" — so a refusal costs a re-ask, and masking is at least as strict as before (every explanation the
  every-reading search caught because of an invisible character is now refused before any search). The
  explanation then has exactly one reading. The CV text and the accepted passages are product-side and may hold
  invisible characters: they are indexed in both global readings (every one a joiner; every one a separator), so
  a plain explanation still matches a CV word written with a soft hyphen or CV words separated by a zero-width
  space. Any run of **five consecutive words** of the explanation — the meaning of AC-7's
  "distinctive phrase" (triage round 2, Info-2) — that also stands as consecutive words in the masked text
  (all pages read as one, so a run across a page break counts) and does not stand inside one of that row's
  **accepted** passages is a quote; longer runs are caught by their five-word windows, and a window spanning
  two adjacent accepted passages stands inside neither and is a quote (conservative: a re-ask). Passages
  themselves are matched exactly (NFC, white-space runs as one space — the spec's rule, since a passage is shown
  as the CV's own words); the quote check folds wider on purpose, so a passage dropped for one character off
  makes its echo in the explanation a quote and the answer is asked again. An
  answer with a quote is an invalid answer: asked again within the three attempts, then *Engine unavailable
  — invalid answer*, nothing stored, one audit entry (BR-05). The instructions say so, so a re-ask is not
  blind. Four shared words or fewer are not a quote (a paraphrase naming a skill is allowed). Cost, linear in
  every case, no search and no budget: the masked text (≤ 100,000 characters) is indexed once per answer — as
  hashed five-word windows in both readings for this check, and as collapsed, position-mapped pages for the
  passage check (`PassageMatcher.Index`), both passed to every row (review round 2, L-3) — O(C), a CV word cut
  by any number of invisible characters included (joined with one builder per word, O(its length); review
  round 5, L-1: repeated concatenation was quadratic); then each
  explanation (≤ 500 code points) is scanned once for an invisible character, a refused control character or an
  unpaired surrogate, and its
  five-word windows (≤ 250) are one hash lookup each, O(E); each row's passages (≤ 3 × 500 characters) O(P); so
  the check is O(C + Σ(E + P)) per answer, worst case included: at most 30 rows × (500 + 1,500) characters
  after one pass over 100,000. A unit test times the adversarial input of review round 4 (a CV of about 99,000
  characters of runs of `a` of random lengths 1 to 10 plus a 250-letter word; an explanation of 250 `a` joined
  by `U+200B`, refused; a plain one of 250 one-letter words) against a 200 ms bound per check (measured: under
  1 ms each); a second times a 100,000-character masked CV of one word cut 50,000 times by a soft hyphen
  (`a`, `U+00AD`, repeated), indexed and checked once, against the same 200 ms bound (measured: 420 to 605 ms
  before L-1's fix, 28 to 32 ms after). Finding a row's passages adds at most three ordinal searches of the indexed pages (as the store
  does for the same answer).
  **Who:** HR Specialists and HR Managers assess and record human verdicts; the position's Hiring Manager
  reads verdicts, passages and explanations of their own positions' applications (closes B-96); Admins and
  Employees are refused; another position's or organization's application is not found. Every answer is
  `no-store` and names the candidate by business id only. **At rest:** passages and explanations are sealed
  (`match-evidence` subkey) in `match_assessment_evidence`, never updated, and deleted with the CV upload
  they came from (`ON DELETE CASCADE` on replace and remove); assessments, rows, human verdicts and notes
  are append-only. Nothing of a CV, a passage, an explanation or a note is logged. **Residuals:** an
  explanation may still paraphrase the masked CV or echo up to four consecutive words of it (inside the masked
  boundary, shown only to HR and the position's Hiring Manager); a word hyphenated across a line end in the CV
  (`devel-` / `oped`) is read as two words and is not joined, so an explanation writing `developed` there is not
  matched across that point (joining would merge real compounds and line-end dashes; the run either side of the
  break is still checked); a masked CV whose own text holds invisible characters of both meanings within five
  words (a soft hyphen inside one word and a zero-width space between two others) is indexed in its two global
  readings only, so an explanation writing those words plainly is not matched across that stretch (CV text is
  extracted from the uploaded document, not chosen by the engine; the explanation side has no such residual —
  it holds no invisible character or it is refused); an engine that keeps writing invisible characters costs
  up to three paid calls and ends as *invalid answer* (the intended outcome for an unusable answer); letters outside the BMP (mathematical
  alphanumerics such as `𝐀`) are not folded by `CompatibilityFold`, so an explanation written in them is not
  matched, as a name written in them is not masked (B-140); passages and explanations have no server guard against protected characteristics left in the masked
  prose (B-139) — the instructions forbid them, an evaluation baseline records today's outcome.
- **Comparison (spec 0017, S1, S2, S5; S3, S4 touched):** `GET positions/{id}/comparison?applications=…` reads two to four
  applications of one position side by side. **A pure read** of spec 0016's data: every column is read by
  `MatchAssessmentReading` itself (the card's code), so it holds exactly what the card holds — the shown verdict, the
  newest human verdict, accepted passages and explanations — and the comparison adds only the effective verdict (a
  person's over the engine's). No engine call, no write, no audit entry; `NoSilentStageChangeTests` proves the comparison
  never reaches the gateway, the audit log, the pipeline's write path or a unit of work (planted self-test).
  **Who:** HR Specialists and HR Managers on every position, the position's Hiring Manager on own positions (the same
  answer as HR); Administrators and Employees get 403 before any lookup or validation (`MatchAssessmentRolesTests`).
  **Not found, never partial:** the position and every named application are found through `PositionVisibility` before
  any assessment is read (tenant filter, row rule in each query; the position's criteria are read once); an unknown, malformed, another position's
  or another organization's id answers 404 with no grid. 1 or 5 ids, or one twice, is a 400 (`comparison.count`,
  `comparison.duplicate`, codes only). **Masking:** business ids only, for every role; `MaskedViewTests` (the one name
  is a human verdict's staff author) and raw-body tests over the decoded JSON strings. **Evidence after deletion or the
  retention end:** a column whose CV was replaced or removed carries its state and no verdict, passage or explanation; a
  column whose candidate's retention end has passed reads nothing of the assessment. **Not a ranking (BR-01):** no score,
  rank, weight or order member (`ComparisonNoRankingTests`, planted), columns in the order the applications were added.
  Every answer is `no-store`. **Residual:** reading evidence is not recorded (who read whose evidence is an open
  KVKK access-log decision, backlog B-116), as for the Application screen.
- **Candidate summary (spec 0019, S1, S2, S5; S3, S4 touched):** `GET applications/{id}/candidate-summary` composes one
  application's recorded evidence (`CandidateSummaryReading` → the pure `SummaryComposer`). **A pure read:** the matrix
  through `MatchAssessmentReading.ViewOfAsync` (the card's own code; cells as the comparison's `ComparisonCells.Of`), the
  kit through `IInterviewKitRepository.KitQuestionsAsync` and `ShownScorecardsAsync` only — never the suggestion reads, the
  kit-suggestion sealer or `OpenedMatchRow`, so no engine prompt is built and no engine text other than the card's
  accepted passages and explanations is shown. No engine call, no write, no audit entry: `NoSilentStageChangeTests`
  (S0019, planted) proves the summary never reaches the gateway, the audit log, a unit of work, the pipeline's write path
  or those kit members. **Who:** HR Specialists and HR Managers, and the position's Hiring Manager on own positions — the
  same answer for every allowed role (no per-reader member); Administrators and Employees get 403 before any lookup
  (`CandidateSummaryRolesTests`); another position's Hiring Manager, another organization or an unknown id get 404 with no
  body data. **Masking:** business ids only; the only names are staff authors (a human verdict's author, interviewers);
  `MaskedViewTests` and raw-body / log-capture tests (no passage, question, note or identity in logs). **Evidence after
  deletion or the retention end:** a CV replaced or removed leaves no verdict or passage (the state is said); from the day
  after the candidate's retention end only the head (business ids, stage, position) is read and shown. **Not a ranking
  (BR-01):** no score, rank, weight, order, recommendation, fit or tally member (`ComparisonNoRankingTests`, summary stems,
  planted). Every answer is `no-store`. **Residual:** reading the summary is not recorded (backlog B-116); no print or
  export (B-125); what a person saw when deciding is not stored (B-128).
- **Error responses** (ProblemDetails) never contain stack traces, SQL, personal data, or the
  existence of another tenant's data — cross-tenant access returns **404**, not 403.
- **Translations (spec 0006)** are untrusted input from a privileged user. They are stored as
  given and rendered **as text only**: React escapes them, there is no `dangerouslySetInnerHTML` (an
  ESLint rule refuses it) and no `<Trans>` with markup. The server checks the length (at most 1000)
  and that the placeholders equal those of the English original.
- **Logs** contain no personal data; candidates, applications and positions appear by internal id (GUID) only —
  never by name or business id (plan 0024, fix round 1). The framework's file-result line still names a download
  (`A-NNNN-cv.docx`, `<position id>_<date>.csv`) at Information (B-198). The audit log (S6) is separate from
  application logs.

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
    password or a link. Since spec 0012 the product connects as the application identity, which has no right to change,
    remove or empty the table, alter it or switch its trigger off; the trigger still refuses the owner
    identity (Database identities, above).
  - Forgotten passwords of active users have no flow yet (backlog B-25).
- **Candidates:** a separate flow from staff authentication; its shape is decided in the ATS spec
  (backlog B-1, recommended: form + one-time magic link, no password).
- **Default deny:** every command/query declares its roles/operation claims (`ISecuredRequest`);
  an architecture test fails on a handler that declares none. Explicitly marked anonymous
  endpoints (application form, login) are the only exception. Since spec 0023 an integration request
  (`IIntegrationRequest`) is the third kind: it declares one permission and is answered to an integration
  key only, never to a person's session (Integration keys and API, below).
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
    transaction; no free text. A trigger refuses `UPDATE`, `DELETE` and `TRUNCATE` (and the application identity lacks those rights, spec 0012).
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
    text. A trigger refuses `UPDATE`, `DELETE` and `TRUNCATE` (and the application identity lacks those rights, spec 0012).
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
    the same transaction. Triggers refuse `UPDATE`, `DELETE` and `TRUNCATE` (and the application identity lacks those rights, spec 0012).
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
  - **Append-only:** triggers refuse `UPDATE`, `DELETE` and `TRUNCATE` on both audit tables (and the
    application identity lacks those rights, spec 0012). Entries are ordered by an identity `sequence`, so two in the same instant keep their order.
  - **No free text or personal data in an entry:** ids, the candidate business id (a `CHECK` against
    `^A-[0-9]{4,10}$`), action, stages, reason and time. The rationale is user content: kept in its own
    row, never logged (requests, commands and views override `ToString`), rendered as a text node. The
    decision log line names the application by internal id only.
  - **Masking (S2):** the pipeline and application views carry the business id and "masked" only;
    moving to *Interview* unmasks nothing. `MaskedViewTests` covers the new views (the history's actor
    is a member of staff, allowed by name).
  - **Move reasons and bulk move (spec 0020):** a forward move records a move reason (a code) instead of
    a rationale; its optional note is kept in `audit_rationales` like one. Database checks pin a reason to
    moves only and to its own from → to step (`ck_audit_log_entries_move_reason_stage`), and a bulk
    reference to entries with a reason. *Move several* (`POST /positions/{id}/pipeline/moves`, HR roles
    only, the position's row rule) is the fourth handler of the one write path: it hands
    `PipelineDecisions.DecideManyAsync` the move as a lambda, so `NoSilentStageChangeTests` still finds
    `Move` only there. In one transaction it locks every requested application in **id order**
    (`SELECT 1 … WHERE id = ANY(…) AND tenant_id = … ORDER BY id FOR UPDATE`, one statement, so two batches
    cannot deadlock each other), checks each one (not found / other organization → `applications.not-found`
    with no business id; other position; version; archived; stage; retention end), and refuses the whole
    batch with 409 `applications.bulk-refused` listing every refusal — nothing is written. Otherwise each
    application gets its own entry (sharing one `bulk_move_id`) and note row, then one save. The refusal
    list carries ids, the business id of an application the person may see, and codes only
    (`MaskedViewTests`); the request's `ToString` omits the note. A single application's decision
    (0011, 0016, 0018) locks one row, so it cannot cycle with a batch's id-ordered locks.
  - **Pipeline CSV export (spec 0021) — data leaves the system:** `POST /positions/{id}/pipeline/export`
    (`{ separator: "Comma" | "Semicolon" }`) is for the HR roles only: the position's Hiring Manager, an
    Administrator and an Employee get 403 before any lookup; another organization's position and an unknown
    id answer the same 404 (the row rule, `PositionVisibility`); a missing, empty or blank separator is
    400 `validation.required`, any other value than the two exact names 400 `export.separator-invalid`.
    **Masking:** the file has nine columns — position business id and title, the application's business id,
    stage, Active/Archived, archive reason (a product text), and the applied, in-stage-since and archived
    dates (UTC, `YYYY-MM-DD`); no name, contact data, CV text,
    rationale, note, move reason, kit, scorecard or engine output. The handler reads the board's masked read
    (`IPipelineRepository.ListForPositionAsync`), never `ICandidateRepository`, the engine, a match or a kit
    (`PipelineExportRolesTests`). **Retention:** an application whose candidate's retention period ended
    (before today, UTC) is left out and only counted. **Formula guard (OWASP CSV injection):** a cell starting
    with `= + - @`, a tab, a carriage return or their full-width forms gets a leading `'`; a cell holding the
    separator, a quote or a line break is quoted with quotes doubled (RFC 4180), UTF-8 with BOM, CRLF rows.
    **Audit before send:** one `ApplicationsExported` entry (actor, time, position; no application,
    candidate or stage) with `audit_export_details` (rows written and left out, each 0–500, database-checked;
    append-only by trigger) is saved before the file is returned; a failed save sends no file. The answer is
    `Cache-Control: no-store`, `Pragma: no-cache`, `X-Content-Type-Options: nosniff`, an attachment named
    `<position id>_<UTC date>.csv`; the log line names the position by internal id and the two counts only,
    and the command and its answer override `ToString` (no bytes, no title). **Residuals:** once downloaded
    the file is outside the system's access rules and retention (the dialog says so); the position title is
    exported as written; the export is not rate-limited beyond the API's limits.
  - **Candidate CSV import (spec 0022) — identity created from an outside file:**
    `POST /positions/{id}/candidate-imports` (multipart: part `file`, field `confirmed`) is for the HR roles
    only, checked by `CheckCandidateImportAccessQuery` **before the body is read**: the position's Hiring
    Manager, an Administrator and an Employee get 403 for any id and any body (a 1 MB body from them is never
    parsed); another organization's position and an unknown id answer the same 404 to HR; a Draft or Closed
    position 409 `applications.position-not-open` (read under the position's share lock, so a close racing
    the import either waits for it or is seen). **Bounded reading:** no form binding; a body longer than
    1 MB + 64 KB (declared or streamed) is drained up to 64 MB and refused `import.too-large`; the part's
    file name and declared type are never read, stored or logged — content decides. **Parser (S3):** a
    hand-written single-pass state machine over the bytes (`CandidateCsvReader`, pure: no persistence, file
    system, network, clock or regex — `CandidateImportRolesTests`): strict UTF-8 (BOM allowed; a NUL byte in the heading row refused as not UTF-8 — UTF-16 without a BOM —, elsewhere a
    control character),
    separator from the heading row, RFC 4180 quoting, lone CR, field ≤ 1,000 characters and ≤ 500 rows
    enforced while reading; hostile inputs (1 MB of quotes or separators, one 1 MB field, 100,000 empty
    lines) answered under 200 ms. Control, bidirectional-formatting and BOM characters inside a field are
    refused at their row and column. **Formulas (OWASP CSV injection):** the shared `CsvFormula` removes the
    export's one guarding apostrophe; a name or e-mail still starting with `= + - @` (or full-width forms) is
    refused. **Consent and retention are never invented:** each row carries its own; no default; the person's
    confirmation is required (`import.not-confirmed` otherwise). **Duplicates:** a row matching another row
    or a candidate of the organization by e-mail (A–Z folded, nothing else: `EmailKey.Of` in .NET and
    `lower(email COLLATE "C")` in the query and its index — one rule on both sides) or phone digits is refused; the match is a raw
    query with the tenant explicit and the indexes' exact expressions, taken after the organization's
    number counter so a parallel import's rows are seen (the position's 500-application count is taken after it
    too); another organization is never matched and a refusal
    names no business id. **All or nothing:** one transaction (position share lock → counter → rows); any
    refusal or failure leaves no candidate, application, record or entry and takes no number. **Masking in
    the answer and logs (S2):** refusals carry row numbers, column keys and reason names only (400 `import.form-unreadable` for a
    malformed form; 409 `import.rows-refused` with `refused[]` and `more` past 100 lines; 409 `import.too-many-applications`
    with `placesLeft`; 400 `import.<reason>` with `row`); log lines name the position and counts; the command,
    rows and results override `ToString`; every answer is `no-store`. **Audit (S6):** one
    `CandidatesImported` entry (actor, time, position) with `audit_import_details` (count 1–500,
    database-checked, append-only by trigger); each candidate and application record of change names it
    (`import_entry_id`, only on a creation, database-checked). **Residuals:** whether the people truly
    applied and consented rests on the person's confirmation; a near-duplicate with different contact data
    is not detected (B-56); the import is not rate-limited beyond the API's limits.
- **Integration keys and API (spec 0023; integrator reference: `docs/integration-api.md`):** another system reads
  the organization's Open and Closed positions and one position's applications, masked, read only.
  - **Keys (S5, S7):** Administrators only (`IntegrationKeyRolesTests`). Creating one needs a fresh
    authenticator code (`FreshCodeCheck`, shared with switching the second factor off: the person's sign-in
    throttle, 5 failures lock 15 minutes, a code step is accepted once) and runs under the organization row lock
    (at most 10 active keys; a name unique among active keys, case ignored). The key text is
    `anhr_<12 Crockford base32>_<43 base64url>` — a marker and public identifier a secret scanner can recognise, then
    256 random bits; it is answered **once** (`no-store`) and never again. Only the public identifier and the
    SHA-256 of the secret are stored (unsalted on purpose: 256 bits leave nothing to enumerate). Expiry 30, 90,
    180 or 365 days; revoking needs no code and takes effect on the next call. Every create and revoke appends a
    key change record (actor, time, key, kind; no text), append-only by trigger.
  - **The check (S4, S5):** `IntegrationRequestAuthorizationBehavior` reads the clock once, parses
    `Authorization: Bearer <key>` (exactly one header, exact shape), looks the public identifier up through
    `Persistence/Tenancy/IntegrationKeyDirectory` (A7) and **always** hashes the presented secret and compares it
    in fixed time (`CryptographicOperations.FixedTimeEquals`, in the hasher only) — against a random dummy hash
    for an unknown identifier, so both take the same hashing work. No header, a malformed key, an unknown
    identifier, a wrong secret, a revoked or expired key, and a key sent only in the address are one answer:
    **401 `integration.key-invalid`**, byte-identical (status, headers, body; no `traceId`; `WWW-Authenticate:
    Bearer`). Then the per-key limit (60 calls per minute on the injected clock → 429 `integration.rate-limited`
    with `Retry-After`; per process, B-177), then the permission (403). Only then is the scoped caller set; the
    organization is the key's and nothing else — a route, query or header naming another changes nothing, and
    another organization's position is 404 like an unknown one.
  - **Kept apart from staff sign-in (S5):** JwtBearer reads no token on `/api/integration/`, so a person's
    session (any role, the Administrator's included) is refused there as "no key"; a key sent to a staff
    endpoint is not a valid access token, so it is "not signed in" (401). A request is exactly one kind
    (`IntegrationRequestTests`).
  - **Masking (S2, S3):** positions carry business id, title, status, opened and closed dates; applications the
    candidate's business id, stage, Active / Archived, archive reason and dates — as spec 0021's export. The
    read port projects straight into these views (`MaskedViewTests`); applications whose candidate's retention
    ended are left out in the query. Keyset pages (1–100, default 50) with markers bound to their list.
  - **Secrecy (AC-9):** `KeyAddressScrub` (an `IHttpContextFactory` decorator) rewrites the request before the
    host logs "Request starting", before routing and MVC log route values and action arguments, and before
    anything reads it (fix round 1, review L-2): on `/api/integration/` only the `pageSize` and `after` query
    parameters are kept and every other one is dropped; on every path, a query parameter (name or value) or a
    path segment holding the marker `anhr_` or a key's shape without it (12 + `_` + 43, standing alone) is
    dropped (a parameter) or replaced by `redacted` (a segment). Each text is judged as sent and after each of
    up to three percent-decodings; one that still decodes further is treated as a key (fail closed). The key
    text, its secret part and the commands and answers that carry them override `ToString`; a Trace-level log
    capture over create, call, every 401 case, revoke, a double-encoded marker, a key without its marker and a
    key in a 404 integration route's path finds no key (`IntegrationKeySecrecyTests`, `KeyAddressScrubTests`).
    Each answered call appends one call record (key, time, list, position, item count; no item or key text),
    saved before the page is sent; a refused call appends none.
  - **Kept apart, twice (fix round 1, review L-3):** should a staff principal ever be authenticated on an
    integration request, the behaviour refuses it with the same 401 after the same hashing work, and the tenant
    filter prefers the verified key's organization over the person's (`IntegrationTenantSourceTests`).
  - **Keys stay revoked (fix round 1, review I-4):** the trigger `integration_keys_revocation_final` refuses, for
    every identity, any change to a revoked key's row (clearing or moving `revoked_at` included) and the deletion
    of any key row; revoking an active key is the one change allowed. (Its name is deliberately not
    `<table>_append_only`, which would take the application identity's right to revoke.)
  - **Residuals:** a leaked key reads masked data until it expires or is revoked, from any address (B-175); the
    rate limit is per process (B-177); refused calls of a verified key count on its limit, but calls refused as
    unauthenticated (401) are not limited — B-180, a gate before public exposure together with B-9; a screen for
    the call records is B-174. **A request line the server refuses before a request exists** (Kestrel's "bad
    request": an invalid request target, a line over the size limit) is never seen by `KeyAddressScrub`; Kestrel
    logs such a refusal at Debug, with the line's text only when its error details are on. Keep
    `Microsoft.AspNetCore.Server.Kestrel` above Debug in production (the shipped configuration filters
    `Microsoft.AspNetCore` to Warning). **A key put in the address and damaged or split** (triage round 2: review
    round 2 L-1 = VERIFY round 2 F-6) is not recognised by `KeyAddressScrub`: (1) a key whose marker is damaged or
    mis-encoded so that neither the marker nor the key's whole shape is found after the scrub's decodings, and (2) a
    key split so that the secret stands alone in a query parameter of its own (the kept `after` on the integration
    API included) or a path segment of its own, with the public identifier or the marker beside it — a secret alone
    has no shape distinct from ordinary values. Such text can reach hosting's "Request starting" / "Request
    finished" lines (Information) and its "reached the end of the middleware pipeline" line, routing's "No
    candidates found" (Debug) and MVC's "Executing action method … with arguments" (Trace). It needs a client that
    both puts its key in the address and damages or splits it; a key in the address is never accepted as a key —
    without a valid `Authorization` header the request is the uniform 401, and on the integration API the parts
    land in `pageSize`, `after` or a path segment and are refused (400) or not found (404); on a staff request the
    stray parameters are ignored and authenticate nothing. Production filters `Microsoft.AspNetCore` to Warning,
    so none of these lines is written there. Deferred, not patched with another free-text pattern: a structured
    scrub that drops values not matching their own format is B-181.
- **Outbound webhooks (spec 0024; integrator reference: `docs/integration-api.md`, Webhooks):** the product calls
  an address an Administrator gives it, with masked application events.
  - **Managing endpoints (S5, S7):** Administrators only (`WebhookRulesTests`, AC-8). Adding and enabling need a fresh
    authenticator code (`FreshCodeCheck`, as integration keys); adding runs under the organization row lock (at most
    5 endpoints not deleted, a name unique among them, case ignored); disabling and deleting need none and cancel the
    endpoint's waiting deliveries; deleting destroys the sealed secret. Each change appends an endpoint change
    record (actor, time, endpoint, kind; no address or secret), append-only by trigger.
  - **Destinations (SSRF, AC-2):** `https://` only, no user information or fragment, at most 2048 characters.
    `DestinationPolicy` refuses every non-public IPv4 and IPv6 range (0/8, 10/8, 100.64/10, 127/8, 169.254/16,
    172.16/12, 192.0.0/24, 192.0.2/24, 192.168/16, 198.18/15, 198.51.100/24, 203.0.113/24, 224/4, 240/4; `::`,
    `::1`, `100::/64`, `64:ff9b:1::/48` (local-use NAT64, refused whatever it embeds), `2001:db8::/32`,
    `fc00::/7`, `fe80::/10`, `fec0::/10`, `ff00::/8`), judges an IPv6 address that embeds an IPv4 one (mapped,
    compatible, the well-known NAT64 prefix `64:ff9b::/96`) by that IPv4 address, refuses the 6to4 and Teredo
    prefixes, and refuses `localhost` and `*.localhost` without resolving. A name is resolved (at most 5 s) and refused when
    **any** of its addresses is. The check runs at adding and enabling (400 `webhooks.address-not-allowed` /
    `webhooks.host-not-found`) and again **inside the sender's `ConnectCallback` before every connection**, which
    connects the socket to the very `IPAddress` that passed (no second resolution to race: DNS rebinding,
    `WebhookAddressRebindingTests`). `UseProxy = false`, `AllowAutoRedirect = false` (a 3xx is a failed attempt);
    the certificate is validated against the host name by the system's roots — no validation callback exists in the
    product (architecture test, planted).
  - **The secret (AC-1, AC-9):** `anhr_whsec_` + 256 random bits in base64url, answered **once** (`no-store`),
    stored sealed (AES-256-GCM, the `webhook-signing-secrets` subkey, tenant ‖ endpoint as associated data, `w1.` +
    base64). A secret that does not unseal fails its delivery at once, unsent.
  - **The message (S2, AC-4):** the body is composed field by field from the event's columns — event id, type,
    version, time, the position's and candidate's business ids and stage codes; nothing else can enter it (16 KB at
    most). `Anew-Webhook-Signature: v1=<hex HMAC-SHA256 of timestamp.body>`. The receiver's answer body is never read
    (`MaxResponseDrainSize = 0`, headers capped at 16 KB).
  - **Delivery bounds (AC-5, AC-6):** 5 s to connect, 10 s per attempt; retries after 1 min, 5 min, 30 min, 2 h and
    6 h, then *Failed*; 60 attempts per endpoint per minute across processes; 8 endpoints in parallel per process.
    Claims carry a 2-minute lease and a token; a stale worker's finish never overwrites a newer claim, and an
    attempt is sent only while its lease outlasts one more attempt. **Lanes and fairness (plan A-20):** an
    endpoint is worked by one lane at a time across every process (an endpoint with any unexpired held delivery is
    claimed by no one else); an organization holds at most 2 lanes at any time, counted across every process (its
    endpoints busy in the claiming process or held anywhere), with **no exception** — a lone organization also uses
    at most 2 lanes, so its backlog drains through 2 lanes even when every other lane is idle. Ready endpoints take
    turns, the least recently served first and every organization's first turn before any second; an endpoint whose
    last attempt timed out gets 1 delivery per pass. One organization's slow receivers therefore hold at most 2
    lanes, and an organization arriving later is served in the next pass while lanes are free. A claim left by a
    stopped process still counts as a lane until its 2-minute lease runs out. An attempt in flight when its
    endpoint is disabled or deleted is counted on the cancelled delivery. The database refuses to delete an
    endpoint or a delivery for every identity (trigger); the product marks them instead.
  - **Secrecy (AC-9):** the sender logs nothing and uses no client factory or logging handler (architecture test);
    the dispatcher logs ids, outcomes and status codes only; the address's query string is never logged, shown again
    or answered (the list shows `?…`); every request, answer and view that holds an address, code or secret
    overrides `ToString`. A Trace-level capture over adding, a refused address, delivered, failed, redirected and
    refused attempts, disabling, enabling and deleting finds no secret, sealed value, query string or business id
    in any log line, answer or record (`WebhookSecrecyTests`).
  - **Development receiver:** `Webhooks:Development:LoopbackReceiverPort` admits exactly `https://localhost:<port>`
    (the name `localhost` or `localhost.`, any case; never a name under it),
    honoured only in Development; the product refuses to start with it set in any other environment.
  - **Residuals:** a send in flight when an endpoint is disabled may still complete (it started before the disable
    committed); delivery is at least once and unordered (the receiver dedupes by `Anew-Webhook-Id`); the receiver
    keeps what it receives under its own rules; the timestamp's freshness is the receiver's to check. **Lane bound
    while a send is cancelled (review round 3 Low-1, B-199):** a delivery cancelled (its endpoint disabled or deleted)
    while its attempt is on the wire is no longer *Pending*, so it drops out of the held lanes other processes count;
    the process sending it still counts it as busy. With several processes only, and for at most one attempt (about
    10 s) per disable or delete, an organization may therefore have one extra send in flight per endpoint disabled or deleted during its attempt (at most 4 instead of 2), or an endpoint
    re-enabled meanwhile a second lane. One process alone keeps both rules exactly.
  - **Deployment assumption (review round 3 Info-1, B-205):** lease expiry and the minute budget are judged on each
    process's own clock (`TimeProvider`), not the database's; several processes need their clocks synchronized (NTP)
    to well under the 10 s attempt margin, or a process whose clock runs ahead may take over a lease another still
    holds (at-least-once still holds: same id and body).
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
