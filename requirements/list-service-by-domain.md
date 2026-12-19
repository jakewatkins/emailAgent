# List Service by Domain

## Overview
I recieve emails from Amazon and other organizations that have different email addresses and subdomains, but they're all amazon (for example).  I want to be able to call an API and have it match the email address by its domain instead of the complete email address.  This way I won't have to create 20 email address enteries for Amazon or other organizations.
Another example is recruiting agencies, multiple recruiters from the same agency may be contacting me.  Instead of having to create an entry for each recruiter I just need the domain.
In AgentServices (src/agentServices/src/AgentServices) we need to add a new API to match addresses by domain.  This api will be added to List Controller.  The client will pass in a domain, and the API will return all entries that match that domain.
The classifications idea remains the same.  So Amazon would still be classified as shopping.  But we'll want to put the domains in a separate file from the addresses, so we can easily manage and update them independently.


## Scope

- **In scope:**
  - One new endpoint in `ListController`, `matchDomain`, which returns every domain entry that matches a domain.
  - Domain files, kept separately from the address files.
  - Tests and documentation.
- **Out of scope:**
  - Endpoints to add, list or remove domains. Domain files are edited by hand for now (see [todo.md](todo.md), "Domain maintenance in agentServices").
  - Calling `matchDomain` from mailRouter. Until that's done, domain entries don't affect how emails are routed (see Next steps).
  - Changes to the existing endpoints. `classify` still checks complete addresses only.
  - Removing addresses that a domain entry makes redundant.

## Requirements

### D1. Domain files

- Domains are kept in a `domains` folder inside the data directory, one file per classification, one domain per line:

  ```
  Data/
    shopping.txt            addresses (as today)
    recruiting.txt
    domains/
      shopping.txt          amazon.com
      recruiting.txt        vdartinc.com
  ```

- The classification is the file name without `.txt`. File names follow the existing name rule: lowercase, `^[a-z0-9_-]+$`.
- They are in a subfolder because `classify`, `getClassifications` and the health check only look at files directly in the data directory. A file such as `shopping-domains.txt` next to `shopping.txt` would show up as a classification of its own.
- The files are read on every request, like the address files, so edits take effect without a restart.
- Lines are trimmed and compared without regard to case. Blank lines are ignored.
- A line that isn't a valid domain (D2) is skipped and logged at Warning with its file name. This matters for a line like `com`, which would otherwise match every `.com` sender.

### D2. `GET /api/list/matchDomain?domain={domain}`

`domain` is the part of the email address after the `@`. It is trimmed and lowercased, and must then match `^([a-z0-9-]+\.)+[a-z0-9-]+$` (at least two parts separated by dots). A complete email address is rejected.

Response, for `domain=marketing.amazon.com`:

```json
{
  "message": null,
  "matches": [
    { "domain": "amazon.com", "classification": "shopping" }
  ]
}
```

`domain` in each match is the entry from the file, not the value passed in.

| Status | When |
|---|---|
| 200 | The request succeeded. `matches` is empty when nothing matches. |
| 400 | `domain` is missing or invalid. The body is `{ "message": "..." }`. |
| 500 | The data directory is missing, or a file can't be read. The details are logged and the body is `{ "message": "internal error" }`. |

A missing or empty `domains` folder isn't an error: it returns 200 with no matches. Existing installations won't have the folder at first.

### D3. Matching rule

An entry matches when the domain passed in is the same as the entry, or is a subdomain of it (ends with `.` followed by the entry).

| Entry | Domain passed in | Match? |
|---|---|---|
| `amazon.com` | `amazon.com` | Yes |
| `amazon.com` | `marketing.amazon.com` | Yes |
| `amazon.com` | `notamazon.com` | No |
| `amazon.com` | `amazon.com.example.net` | No |
| `amazon.com` | `amazon.co.uk` | No, it needs its own entry |
| `mail.zapier.com` | `zapier.com` | No, an entry never matches its parent domain |

### D4. More than one match

A domain can match several entries, in the same or different classifications. For example, with `zapier.com` in `news` and `mail.zapier.com` in `other`, `mail.zapier.com` matches both.

- All matches are returned, **most specific (longest) entry first**. Entries for the same domain in different classifications are sorted by classification name.
- The same domain listed twice in one file is returned once.
- A client that needs a single classification uses the first match.

### D5. Choosing which domains to add

A domain entry covers every sender at that domain, so some domains shouldn't be added:

- **Mail providers and shared sending services**, such as `gmail.com` or `ccsend.com` (Constant Contact). Unrelated senders share them.
- **Organizations whose mail belongs in different classifications**, such as `google.com` and `linkedin.com`. Keep those as individual addresses, or add only the subdomains that have a single purpose.

In the repo's `data` folder, 20 of the 249 domains (counting subdomains together) have addresses in more than one classification. Recruiting gains the most: its 176 addresses come from 82 domains.

The service doesn't enforce this.

### D6. Interaction with existing endpoints

Address files and domain files are independent:

- `getClassifications` and `getClassificationList` report address files only.
- `deleteClassification` deletes the address file only. The classification's domain file stays, and `matchDomain` keeps returning it.
- A classification can have a domain file without an address file.

### D7. Logging

- Log every 400 at Warning, with the rejected value.
- Log every 500 at Error, with the exception.

### D8. Testing

Add tests to `AgentServices.Tests`, against a temporary data directory as the existing tests do.

- **Matching:** every row of the D3 table, and mixed case in both the entry and the domain passed in.
- **Several matches:** most specific first; the same domain in two classifications is sorted by name; a duplicate line is returned once.
- **File contents:** blank lines and surrounding whitespace are ignored; `com` and `a@b.com` are skipped and don't stop the rest of the file from matching.
- **Requests:** missing, empty, `com`, `user@amazon.com` and `../x` return 400; no match returns 200 with an empty list.
- **Folders:** a missing `domains` folder returns 200 with an empty list; a missing data directory returns 500.
- **Separation:** with files in `domains`, `classify` and `getClassifications` return the same results as without them, and `deleteClassification` leaves the domain file in place.

### D9. Documentation and deployment

- Add the endpoint and the domain files to `src/agentServices/requirements.md`, and an example request to `AgentServices.http`.
- On fairladyz, create `Data/domains` and add the first domain files by hand. The folder is inside the volume that is already mounted, so the Docker setup doesn't change.

## Acceptance criteria

1. `agentServices.sln` builds and all its tests pass.
2. With `amazon.com` in `domains/shopping.txt`, `matchDomain` returns `shopping` for `amazon.com` and for any of its subdomains.
3. Editing a domain file changes the next response without a restart.
4. The existing endpoints behave exactly as before.

## Decisions (2026-12-19)

1. **"Entries" means domain entries.** `matchDomain` returns matching lines from the domain files with their classifications. It doesn't search the address files for addresses at that domain.
2. **One domain file per classification**, in a `domains` folder (D1), rather than one file holding every domain.
3. **Subdomains match automatically** (D3), so `amazon.com` is the only entry needed for every `*.amazon.com` sender.
4. **No match returns 200 with an empty list**, the same way `classify` returns 200 for an unknown sender.
5. **Deleting a classification keeps its domain file** (D6).

## Next steps

1. **mailRouter uses `matchDomain`.** This is the next round of work, once this endpoint is deployed. The likely order is `classify` (complete address), then `matchDomain` (first match), then the LLM. That lets an address entry override its domain. A domain match would also skip the LLM, so mailRouter would stop saving a new address for each sender at that domain.
2. **Endpoints for maintaining domains** are on the to-do list.
