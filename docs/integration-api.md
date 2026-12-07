# Integration API (v1)

Spec 0023. Another system — a reporting warehouse, a payroll or workforce-planning tool — reads an
organization's positions and one position's applications, **masked** and **read only**. This page is the
reference for whoever builds that system. Every example uses synthetic data.

## Keys

An Administrator creates a key under **Integration keys** (sidebar, after **Engine provider**): a name, the
permissions, an expiry (30, 90, 180 or 365 days) and their current authenticator code. The key is shown **once**:
copy it then. It looks like this (the fixed marker `anhr_`, a 12-character public identifier, an underscore and 43
characters of secret):

```
anhr_7K2M9QXW4T1B_q0Zb3vX8sJ-4nYp2LwR6tUo9eA1cK5mH7dG3fV0iS8w
```

The list shows only the public identifier (`7K2M9QXW4T1B…`), so a leaked key can be recognised and revoked.
Revoking takes effect on the next call. The product never stores or shows the key again; a lost key is replaced by
creating a new one and revoking the old one.

| Permission | Allows |
|---|---|
| `ReadPositions` | `GET /api/integration/v1/positions` |
| `ReadApplications` | `GET /api/integration/v1/positions/{businessId}/applications` |

An organization has at most 10 active keys. Every answered call is recorded (key, time, list, position, number of
items); the key list shows when a key was **last used**.

## Calling

Send the key in the `Authorization` header — nowhere else:

```
GET /api/integration/v1/positions?pageSize=50 HTTP/1.1
Host: hr.example.test
Authorization: Bearer anhr_7K2M9QXW4T1B_q0Zb3vX8sJ-4nYp2LwR6tUo9eA1cK5mH7dG3fV0iS8w
```

A key in the address (`?key=…`, or a path segment) is ignored and removed before anything is logged; the call is
answered as having no key (in the path: as a position not found). Only the `pageSize` and `after` query parameters
are read; any other is dropped. The organization is always the key's: no header or parameter selects another one. A
person's sign-in token is not accepted here, and a key is not accepted by the product's screens.

Every answer, errors included, is `Cache-Control: no-store` and `X-Content-Type-Options: nosniff`.

## Lists

### Positions

`GET /api/integration/v1/positions` — the organization's **Open** and **Closed** positions (never drafts), in
business-id order (year, then number).

```json
{
  "items": [
    { "businessId": "POZ-2026-001", "title": "Backend Developer", "status": "Open", "openedOn": "2026-03-02", "closedOn": null },
    { "businessId": "POZ-2026-002", "title": "Data Engineer", "status": "Closed", "openedOn": "2026-03-09", "closedOn": "2026-05-30" }
  ],
  "next": "cDEuMjAyNi4y"
}
```

`openedOn` is none for a position closed straight from draft.

### Applications of a position

`GET /api/integration/v1/positions/{businessId}/applications` — one Open or Closed position's applications, oldest
first (applied time, then id). A draft, an unknown position and another organization's position are all `404`.

```json
{
  "items": [
    {
      "candidateBusinessId": "A-0042",
      "stage": "Interview",
      "status": "Active",
      "archiveReason": null,
      "appliedOn": "2026-03-04",
      "inStageSince": "2026-03-11",
      "archivedOn": null
    }
  ],
  "next": null
}
```

The fields are the pipeline export's (spec 0021), masked: no name, contact data, CV, rationale, note, interview
kit, scorecard or engine output is ever sent. An application whose candidate's retention period has ended (the
day after its end date) is left out. Dates are UTC calendar dates (`YYYY-MM-DD`).

| Field | Values |
|---|---|
| `stage` | `Screening`, `Interview`, `Offer`, `Outcome` |
| `status` | `Active`, `Archived` |
| `archiveReason` | none while active; else `DoesNotMeetCriteria`, `CandidateWithdrew`, `NoResponse`, `OfferDeclined`, `PositionClosedOrFilled`, `Other` |

## Pages

Both lists are paged. `pageSize` is 1–100 (default 50). When more items follow, `next` holds a marker; send it back
as `after` to read the next page, until `next` is `null`. Following the markers returns every item once, in order,
even while items are added. A marker belongs to its list (and, for applications, to its position): any other
marker is refused.

```
GET /api/integration/v1/positions?pageSize=100&after=cDEuMjAyNi4y
```

## Limits and refusals

Each key may make **60 calls per minute**. Refusals are `application/problem+json` with a `code`, checked in this
order:

| Status | `code` | When |
|---|---|---|
| 401 | `integration.key-invalid` | no key, a malformed, unknown, wrong, revoked or expired key, or a key only in the address — one identical answer for all, with `WWW-Authenticate: Bearer` |
| 429 | `integration.rate-limited` | more than 60 calls in a minute; `Retry-After` gives the seconds to wait |
| 403 | `auth.forbidden` | the key lacks the list's permission |
| 400 | `validation` | `errors.pageSize`: `integration.page-size-invalid` (outside 1–100 or not plain digits); `errors.after`: `integration.cursor-invalid` (a marker that is malformed or belongs to another list) |
| 404 | `not-found` | the position is a draft, unknown or not the key's organization's |

A refused call returns no data and is not recorded.

## Webhooks

Spec 0024. Instead of asking the lists above again and again, a system can be **told** when an application is added
or changes stage. An Administrator registers its address on the Webhooks screen (a name, an `https://` address,
the events, and a fresh authenticator code). At most 5 endpoints per organization (deleted ones not counted).

### The address

`https://` only, at most 2048 characters, no user name or password, no `#` part; a query string is allowed and is
treated as a secret (never shown again in full, never logged). The host must be on the **public internet**: a name is
resolved and **every** address it resolves to is judged; private, loopback, link-local, carrier-grade NAT,
documentation, benchmarking, multicast and reserved ranges (IPv4 and IPv6, IPv4 embedded in IPv6, the 6to4 and
Teredo prefixes) are refused, as is `localhost`. The same check runs again **before every connection**, and the
connection goes to the very address that passed — a name that later resolves elsewhere is not followed. The
certificate must be valid for the host name. Redirects are not followed; no proxy is used.

### The signing secret

Registering answers the endpoint's **signing secret once**, for example (synthetic):

```
anhr_whsec_Xq3vR8sT1uW6yZ0bC4dF7gH2jK5mN9pQ2rS6tV8wY1w
```

the marker `anhr_whsec_` and 43 base64url characters (256 random bits). Store it in your receiver; it is not shown
again. To change it, delete the endpoint and add a new one.

### What is sent

One `POST` per event and endpoint, `Content-Type: application/json; charset=utf-8`, `User-Agent: AnewHr-Webhooks/1`,
with three headers:

| Header | Value |
|---|---|
| `Anew-Webhook-Id` | the event's id (a UUID) — the same on every retry; use it to ignore a repeat |
| `Anew-Webhook-Timestamp` | the sending time, Unix seconds |
| `Anew-Webhook-Signature` | `v1=` and the lower-case hex HMAC-SHA256 of `<timestamp>.<body>` under the secret |

The body (at most 16 KB) holds business ids and stage codes only — never a name, contact data, CV, rationale or
note:

```json
{"id":"0193f2a0-5b1c-7d2e-9f3a-4b5c6d7e8f90","type":"application.stage_changed","version":1,"occurred_at":"2026-12-07T09:30:00Z","data":{"position_business_id":"POZ-2026-014","candidate_business_id":"A-0042","from":"Screening","to":"Interview"}}
```

| `type` | `data` |
|---|---|
| `application.created` | `position_business_id`, `candidate_business_id`, `stage` |
| `application.stage_changed` | `position_business_id`, `candidate_business_id`, `from`, `to` |

Stages are `Screening`, `Interview`, `Offer`, `Outcome`; `occurred_at` is UTC to the second; `version` is 1.

### Checking the signature

Compute the HMAC-SHA256 of the timestamp header, a full stop and the **raw body bytes as received** (not re-encoded
JSON), keyed with the secret's text (UTF-8); compare it with the header in fixed time; refuse a timestamp more than
a few minutes from your clock. With the secret above, timestamp `1796635800` and the body above, the header is:

```
Anew-Webhook-Signature: v1=6259ef565e174004bc79dd8d664dcc20e50a5b7544a8d382991d3960a318627c
```

```js
// Node.js
const crypto = require('node:crypto');
function verify(secret, timestamp, rawBody, header) {
  const expected = 'v1=' + crypto.createHmac('sha256', secret).update(`${timestamp}.`).update(rawBody).digest('hex');
  return expected.length === header.length && crypto.timingSafeEqual(Buffer.from(expected), Buffer.from(header));
}
```

### Answers, retries and order

- Any `2xx` within **10 seconds** counts as delivered. The answer's body is never read.
- Anything else — another status (a `3xx` included: redirects are not followed), a timeout (5 s to connect, 10 s in
  all), a refused connection or TLS failure, an address no longer allowed — is retried after **1 min, 5 min,
  30 min, 2 h and 6 h**; after the 6th attempt the delivery is *Failed*. A retry carries the same id and the same
  body, with a new timestamp and signature.
- At most **60 attempts per minute** reach one endpoint; a slow or failing endpoint does not hold up the others.
- Delivery is **at least once**: rarely, the same event can arrive twice (`Anew-Webhook-Id` tells). Events are not
  guaranteed to arrive in order — sort by `occurred_at` if order matters.
- Events are sent only to endpoints that were *Active* when the action happened. Disabling or deleting an endpoint
  cancels its waiting deliveries; enabling it again (with a fresh code) does not send what was missed — read the
  lists above to catch up.

The Webhooks screen shows each endpoint's newest 100 deliveries (event, time, status, attempts, last outcome and the
next attempt); message contents are not kept there.
