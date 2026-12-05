# ADR 0004 — One engine gateway, a typed prompt boundary, and BYO provider keys under the installation secret key

- Status: Accepted
- Date: 2026-12-05
- Decided by: agent (delegated by Engin Demiroğ, ADR-0001), in spec 0013 (Clarify) and plan 0013

## Context

The Evidence-Based Candidate Engine needs a language model, and ANEW HR brings none: each organization brings its
own provider account and key (BYO-key, S7). Three things had to be decided before the first engine feature:

- **Where the key lives.** `docs/security.md` said "ASP.NET Data Protection; key ring on a volume for self-host, in a
  KMS for SaaS". The installation already has one secret outside the database, `Auth:SecretKey` (spec 0004), with one
  backup rule; Data Protection would add a second secret store (a key ring that must be backed up and, on Linux, is
  unencrypted at rest by default).
- **How personal data is kept out of prompts (S2, S7).** Filtering free text at call time misses things; the
  architecture wants a guarantee the build can check.
- **How every engine call is bounded and recorded (BR-05, BR-08).** Without one door, each feature would re-implement
  retries, shape checks, time limits and audit entries, and one would forget.

## Decision

1. **Provider keys** are encrypted with AES-256-GCM under a subkey derived from `Auth:SecretKey` by HKDF-SHA-256
   (info `llm-provider-keys`), the organization id as authenticated data, stored as `k1.` + base64(nonce ‖ ciphertext
   ‖ tag). Only the last four characters are kept readable, for the screen. Data Protection is not used.
2. **Every engine call goes through one gateway** (`IEngineGateway`, Application): the organization's own set-up and
   key, instructions as system text, the input as one delimited JSON data block, the answer's JSON schema as the
   response format, at most three attempts of at most 120 s, an answer read only if exactly the task's shape, and one
   audit entry per call — no content in it.
3. **The prompt boundary is a type.** A prompt input (`IPromptInput`) may hold only `PromptText` (made by named
   factories for listed sources), numbers, `bool`, enums, lists of these and other prompt inputs. Architecture rule
   **A9** fails the build on anything else (a `string`, a date, an id, an entity, a member named like identity data)
   and on any code other than the gateway and the provider adapters reaching a chat client or a provider SDK.
   The instructions are fixed product text too (review round 1, M-1): `EngineTask`'s constructor is internal, and a
   product task is a `static readonly` field of a static class in `Application/Common/Engine/Tasks`, built from
   literals; A9 fails the build on a task built anywhere else or from text put together at run time. Whatever varies
   per call is the input, behind the boundary. A9 stops ordinary construction, not deliberate reflection (an internal
   constructor called through `System.Reflection` is outside what a build rule sees); review catches that.
4. **The provider SDK** (Anthropic's official .NET SDK) is used only in `AnewHr.Infrastructure.Engine` (A3 narrowed),
   with its OpenTelemetry off, its base URL fixed, a named HttpClient without logging handlers, and its exceptions
   rewrapped by reason only.

## Consequences

- One secret to back up. Losing `Auth:SecretKey` loses the stored provider keys as well as second factors; an
  Administrator enters the provider key again (nothing is locked out). Rotation and a KMS for SaaS stay open
  (backlog B-76, B-19); the `k1.` prefix leaves room for them.
- A database dump alone reveals no provider key; a stored value copied to another organization does not decrypt and
  counts as a rejected key, without reaching the provider.
- Engine features cannot put a name, contact data, consent dates or any free `string` into a prompt without the
  build failing; adding a new text source means adding a named factory to `PromptText`, which review sees. Identity
  inside listed texts themselves ("I was CTO at X") is not caught (backlog B-3).
- The gateway has no product caller yet; the converter (B-47) is the first. Microsoft.Extensions.AI middleware
  (`UseLogging`, `UseOpenTelemetry`, `UseDistributedCache`) is not used in this slice: logging and telemetry
  middleware can carry prompts; caching is its own decision (B-8).
- Adding a provider is an adapter behind the same port (B-75), with its own connection test and error map.

## Alternatives considered

- **ASP.NET Data Protection** (the earlier line in `docs/security.md`): a second secret store with its own backup
  and, on Linux, an unencrypted key ring by default; no gain over one installation key with one backup rule.
- **Filtering personal data from free text at call time:** a filter misses; a type that cannot hold it cannot leak it.
- **An installation-wide key** as fallback: it would bill one account for every organization and send every
  organization's data under it (spec 0013, Clarify; B-78).
- **Raw HTTPS to the Messages API** instead of the SDK: we would re-implement the wire format, errors and retries the
  official SDK maintains.

## Revisit triggers

- SaaS hosting (a KMS per tenant or per installation), or a request to rotate `Auth:SecretKey` (B-76).
- A second provider (B-75) whose SDK cannot run with telemetry off or behind a named HttpClient.
- An engine feature that needs a prompt part the boundary does not allow (a new permitted part is added by name,
  with its own review), or response caching (B-8).
