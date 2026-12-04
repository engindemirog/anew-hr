# ADR 0001 — Delegated gates until community opening

- Status: Accepted
- Date: 2026-12-04

## Context

ANEW HR is built by one owner (Engin Demiroğ) and an agent before it opens to the community.
The owner wants a fast pipeline: features run end to end without stopping at each human gate,
and the owner watches and vetoes from a tracking dashboard. `docs/roles/README.md` ("The human's
gates") forbids delegating spec approval, plan approval, finding triage and ship to an agent, and
AGENTS.md invariant rules 2 and 6 require a human approval. They also warn that nothing in the files
separates a human's decision from an agent's. If the agent wrote decisions under the owner's
name, the gate record the challenge plans to publish would be false.

This refines, for this project and this phase only, the gate ownership of ANEW-0002
(`docs/decisions/anew/ANEW-0002-segments-always-stop.md`). It does not change the ANEW core files.

## Decision

Until the repository opens to the community, the owner delegates the **spec approval, plan
approval, finding triage and ship** gates to the agent, as a standing approval. At every gate the
agent takes its own recommendation and records it **as a delegated decision**. Every plan's
approval line reads `Approved by / on: agent (delegated by Engin Demiroğ, ADR-0001), <YYYY-MM-DD>`.
Every gate decision and its rationale go to the tracking dashboard linked from the spec.

What stays as it was:
- Independent review and verify run in separate read-only agents, from files (invariant 3).
- `scripts/check` must be green, with every criterion mapped to evidence (invariant 4).
- Tests are never weakened, deleted or skipped (invariant 5). Shipped specs are never edited (invariant 7).
- Sensitive-area extras (clarify gate asked, every fix round re-reviewed, deliberate break)
  still apply. The agent answers the clarify questions itself and writes them into the spec.
- The operating mode, the trivial-change policy and the changes to invariant rules stay the owner's.
  The agent stops and asks for those, and for anything outward-facing beyond this private repository.

The agent merges a pull request itself once CI's full check is green and the ship gate is recorded.

## Consequences

- Gains: features flow without waiting. Every decision stays visible, attributed and vetoable.
- Costs: no human reads a spec or plan before code is written. A wrong recommendation is found
  after the fact, and fixing it costs a change request instead of an edit to a draft. The
  owner's veto is the only human control, so the owner has to watch the dashboard.
- Records stay honest: anyone reading the history can tell delegated decisions apart from human ones.

## Alternatives considered

- **Record the agent's decisions under the owner's name.** Rejected: the records would be false,
  and that would undermine the project's public-proof goal.
- **Delegate everything except sensitive-area specs (S1–S7).** Rejected by the owner: most v1
  features touch S1–S7, so the pipeline would stop almost every time.
- **Keep human gates, batched through the dashboard.** Rejected by the owner as too slow for the
  pre-community phase.

## Revisit triggers

- The repository opens to the community. This ADR is then superseded and human gates return.
- The owner vetoes a delegated decision that caused real rework. Narrow the delegation.
- A second human contributor joins before the community opens.
