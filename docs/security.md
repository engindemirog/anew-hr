# Security

> Baseline rules agents must honor in every plan and review. Sensitive areas S1–S7 are listed in
> `docs/domain.md`.

## Secrets
- Secrets never enter the repo, specs, prompts, or chat. `.env` is gitignored; provide `.env.example`.
- Agents never print secret values, even when debugging.
- Development secrets: `dotnet user-secrets` and `.env` (both outside git). The local database
  connection string, for example:
  `dotnet user-secrets set ConnectionStrings:AnewHr "Host=localhost;Port=5432;Database=anewhr;Username=…;Password=…" --project src/AnewHr.WebAPI`.
  No credential, not even a local placeholder, is committed.
- **BYO-key LLM keys** are stored **encrypted** in the database (ASP.NET Data Protection; key ring
  on a volume for self-host, in a KMS for SaaS). A key never appears in a response, log or
  telemetry — only its last 4 characters are shown (S7).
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
- **Prompt boundary:** prompt input is built only from a masked DTO; name, age, gender, contact
  data and photo never reach the LLM (S2, S7).
- **Error responses** (ProblemDetails) never contain stack traces, SQL, personal data, or the
  existence of another tenant's data — cross-tenant access returns **404**, not 403.
- **Logs** contain no personal data; candidates appear by business id (`A-NNNN`) only. The audit
  log (S6) is separate from application logs.

## AuthN / AuthZ
- **Staff:** nArchitecture JWT + refresh tokens, short-lived access tokens. OTP (2FA) is
  **mandatory for `Admin` and `HrManager`**, optional for other roles.
- **Candidates:** a separate flow from staff authentication; its shape is decided in the ATS spec
  (backlog B-1, recommended: form + one-time magic link, no password).
- **Default deny:** every command/query declares its roles/operation claims (`ISecuredRequest`);
  an architecture test fails on a handler that declares none. Explicitly marked anonymous
  endpoints (application form, login) are the only exception.
- Authorization is enforced in the **Application pipeline**; controller attributes are a second
  line only.
- **Row-level rules:** a Hiring Manager sees only own positions; an Employee only own record —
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
