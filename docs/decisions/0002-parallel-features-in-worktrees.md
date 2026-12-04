# ADR 0002 — Parallel features in worktrees

- Status: Accepted
- Date: 2026-12-04
- Decided by: agent (delegated, ADR-0001), on the owner's proposal "let's always run 2–3 features in separate worktrees"

## Context

One spec at a time leaves the pipeline idle while a feature waits for review, CI or VERIFY. The owner
wants features to run in parallel, and wants the challenge to show that ANEW's gates hold per
feature even then. Parallel work on one repository collides in a few shared files:
- EF migrations and the model snapshot;
- `web/src/App.tsx` routes;
- `web/src/i18n/locales/{en,tr}.json`;
- `Directory.Packages.props` and `pnpm-lock.yaml`.

It also multiplies the load on one machine: every full check builds .NET, starts a PostgreSQL
container and runs Vite.

## Decision

Features run in parallel, each in its own git worktree, branch, pull request, review and VERIFY.
- **Two in flight by default.** A third is allowed only when its files do not overlap with the
  others (for example, specs and docs only).
- **Pick pairs with little overlap,** such as one mostly backend and one mostly web. A spec that
  builds on another's unshipped screens or code waits for it to ship before BUILD (ANALYZE and
  PLAN may run earlier).
- **One migration in flight.** Only one open feature adds an EF migration at a time. The other
  merges `main` in after that merge and regenerates its migration.
- **First merged wins.** The other merges `main` into its branch (no rebase of a pushed branch: force push is forbidden), resolves the shared files, and runs the
  full check again before its triage or ship gate. A green run from before that merge is not
  evidence.
- **Separate dev ports per worktree,** so two dev servers never meet. Tests use random ports
  already.
- **Show the worktree on the dashboard.** Its spec row names the branch and worktree, so watchers
  see what runs in parallel.
- **The secrets step runs on CI or a fresh clone, not in a worktree.** In a worktree `.git` is a
  file that points outside the Docker mount, so gitleaks scans nothing and reports no leaks. A
  local secrets run is meaningful only in a fresh clone (learned in spec 0003, A-5).
- **An allowlist entry reaches every open branch.** CI checks out with full history and scans
  every fetched branch, so a `.gitleaksignore` entry made on one branch must also be on every
  other open branch, or their checks fail (learned in spec 0003, A-5).

## Consequences

- **Gains:** throughput, and a visible demonstration that the gates hold per feature.
- **Costs:** merges from `main`, and a second full run after them. More local load, which is why two is the
  default.
- **Revisit:** when the community opens, contributors work in their own clones, and this ADR's
  rules become the coordination rules for open pull requests.
