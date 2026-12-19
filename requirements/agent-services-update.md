# Agent Services: Manage Classifications

## Background

agentServices keeps a list of email addresses for each classification: one text file per classification in the data directory (the `DataDirectory` setting), one address per line. mailRouter asks `classify` which list a sender is on, and adds senders the LLM classified with `addToClassification`.

Handlers need to create, list, read and delete classifications. That lets a handler set up a classification for later emails, so they can be routed. This is the first step toward message convoys. mailRouter can't use it yet, because its routes (classification → handler URL) are fixed in its appsettings (see [todo.md](todo.md), "Dynamic routes in mailRouter").

## Scope

- **In scope:**
  - Four new endpoints: add, list, read and delete classifications.
  - One rule for classification names, applied by every endpoint.
  - Seed data renamed to lowercase.
  - Tests and documentation.
- **Out of scope:**
  - Removing a single address from a list.
  - Changing the request or response shapes of the existing endpoints (`isInList`, `classify`, `addToClassification`). Clients depend on them.
  - mailRouter changes.
  - Authentication. The service runs only on the local network, as before.

## Requirements

### A1. Classification names

Every endpoint that takes a classification or list name (`isInList`'s `listName`, and `classification` everywhere else) applies the same rule:

- Leading and trailing whitespace is trimmed, and the name is lowercased. `Bills` and `bills` are the same classification.
- After that, the name must match `^[a-z0-9_-]+$`.
- A missing name, an empty name or a name that breaks the rule returns **400**, and nothing is read or written.
- The file for a classification is `{name}.txt` in the data directory.

This replaces today's behavior in two places:
- `isInList` currently removes `.`, `/` and `\` and carries on, so `my.list` quietly matched `mylist`. It now returns 400.
- `addToClassification` currently accepts any name, which let a name like `../x` write outside the data directory. It now returns 400 for such names.

Both endpoints' response bodies are unchanged.

### A2. Responses

The new endpoints use HTTP status codes for success and failure. There is no `success` field. Every response body is JSON with a `message`, plus the data for that endpoint.

| Status | When |
|---|---|
| 200 | The request succeeded |
| 400 | Missing or invalid classification name (A1) |
| 404 | The classification doesn't exist (`getClassificationList` only) |
| 500 | The data directory is missing or can't be read, or a file operation failed. The details are logged and the message stays general. |

### A3. `POST /api/list/addClassification?classification={name}`

Creates an empty `{name}.txt`.

- If the file already exists, it is left untouched and the response is still 200, with a message saying it already exists.
- Response: `{ "message": "created" }` or `{ "message": "already exists" }`.

### A4. `GET /api/list/getClassifications`

Returns the names of all classifications: the `.txt` files in the data directory, without the extension, sorted alphabetically.

- An empty data directory returns an empty list.
- Response: `{ "message": null, "classifications": ["bills", "news", "spam"] }`.

### A5. `GET /api/list/getClassificationList?classification={name}`

Returns the addresses in the classification's file.

- Every non-blank line is returned exactly as it appears in the file, in file order. The service doesn't trim, deduplicate or check them.
- An existing but empty file returns 200 with an empty list.
- **A classification that doesn't exist returns 404** with `{ "message": "doesn't exist", "emails": [] }`.
- Response: `{ "message": null, "emails": ["a@example.com", "b@example.com"] }`.

### A6. `DELETE /api/list/deleteClassification?classification={name}`

Deletes `{name}.txt` and every address in it. This can't be undone.

- **A classification that doesn't exist returns 200** with `{ "message": "doesn't exist" }`. Deleting is idempotent, the same way adding is.
- Response: `{ "message": "deleted" }` or `{ "message": "doesn't exist" }`.

### A7. Seed data and existing data

- Rename the seed file `src/agentServices/Data/Bills.txt` to `bills.txt`.
- **Before deploying (manual):** rename any data file on fairladyz whose name has capital letters to its lowercase name. fairladyz is a Mac, so its file system ignores case: the endpoints can still open `Bills.txt` as `bills`, but `classify` and `getClassifications` report the name as stored (`Bills`), which no longer matches the lowercase names everything else uses.

### A8. Logging

- Log each add and delete with the classification name, at Information.
- Log every 400 at Warning, with the name that was rejected.
- Log every 500 at Error, with the exception.

### A9. Testing

Add tests to `AgentServices.Tests`, against a temporary data directory as the existing tests do.

- **Name rule:** valid, uppercase (lowercased), whitespace (trimmed), and rejected names: `../x`, `a/b`, `a.b`, `a\b`, empty, missing. Cover it on every endpoint, including that `isInList` and `addToClassification` now return 400.
- **add:** creates the file; adding again leaves the existing content untouched; a mixed-case name creates a lowercase file.
- **getClassifications:** sorted names without extensions; an empty directory returns an empty list.
- **getClassificationList:** non-blank lines only, as written; an empty file returns an empty list; a missing classification returns 404 with "doesn't exist".
- **delete:** removes the file; a missing classification returns 200 with "doesn't exist".
- **Data directory missing:** every new endpoint returns 500.
- **Update `ListServiceSanitizeTests`,** which currently checks the old strip-and-carry-on behavior.

### A10. Documentation

Update `src/agentServices/requirements.md`:
- Add the four endpoints and the name rule.
- Replace its "trim the listName… no errors" line, which A1 replaces.

## Acceptance criteria

1. Both `agentServices.sln` and `emailAgent.sln` build, and all offline tests pass.
2. A handler can add a classification, see it in `getClassifications`, add an address with `addToClassification`, read it back with `getClassificationList`, and delete the classification.
3. No endpoint reads or writes outside the data directory, whatever name it is given.
4. mailRouter's `classify` and `addToClassification` calls behave as before for valid lowercase names.

## Decisions (2026-12-13)

1. **One strict name rule for every endpoint** (A1): reject rather than clean up, lowercase everything.
2. **Adding an existing classification succeeds** without changing it.
3. **Lists are returned as written:** non-blank lines, with no other processing.
4. **Status codes replace the `success` flag** in the new endpoints. The existing endpoints' responses are unchanged.
5. **The data directory is set by `DataDirectory`.** The files in the repo are seed data deployed with the service.
6. **Handlers are the callers.** Making mailRouter's routes dynamic is a separate to-do.
7. **Deleting a whole classification is in scope.** Removing a single address is not.
8. **A missing classification returns 404** from `getClassificationList` (A5). Status codes replace the `success` flag, and `isInList` already returns 404 for an unknown list.
9. **Deleting a classification that doesn't exist returns 200** (A6), the same way adding an existing one does.
10. **`isInList` returns 400 for names it used to clean up** (A1). Only names containing `.`, `/` or `\` are affected.
11. **Existing data files on fairladyz are renamed to lowercase by hand** before deploying (A7).
