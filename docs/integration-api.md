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
