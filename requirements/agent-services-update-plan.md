# Agent Services: Implementation Plan

Implements [agent-services-update.md](agent-services-update.md). Each step ends at a green checkpoint: the project builds and all agentServices tests pass. Stop at each checkpoint so you can review the diff and commit.

## Conventions for every step

- **Write tests first** for new behavior. Confirm they fail for the right reason, then implement.
- **Always pass absolute `/Volumes/Storage/...` paths to `dotnet`.**
- **Tests:** `dotnet test /Volumes/Storage/jakewatkins/source/projects/emailAgent/src/agentServices/src/AgentServices.Tests/AgentServices.Tests.csproj`. agentServices has no live tests; every test runs against a temporary data directory.
- **Code lives in** `src/agentServices/src/AgentServices/` (`Services/ListService.cs`, `Controllers/ListController.cs`, `Models/`). Tests live in `src/agentServices/src/AgentServices.Tests/`.
- **The Mac's file system ignores case** (this Mac and fairladyz, an M1 Mac mini running Docker). Tests that check a lowercase file name compare the name `Directory.GetFiles` returns, not `File.Exists`.
- **Baseline (2026-12-13, before Step 1):** the test project builds with 0 errors; 27/27 tests pass.

## Step 1: Name rule (A1, A7 seed): DONE

- 38/38. The test for `isInList` with `...` was renamed to `IsInList_Returns400_WhenListNameInvalid`.

1. **Write tests first:**
   - Replace `ListServiceSanitizeTests` with `ListServiceNameTests`, covering `ListService.TryNormalizeName`:
     - `bills` is accepted unchanged.
     - `Bills` becomes `bills`.
     - `  bills  ` becomes `bills`.
     - `spam-email_2` is accepted.
     - These are rejected: `../x`, `a/b`, `a.b`, `a\b`, `a b`, empty, whitespace only, null.
   - In `ListControllerTests`, for the existing endpoints:
     - `isInList` with `my.list` returns 400 (today it's cleaned up to `mylist`).
     - `isInList` with `Test` finds `test.txt`.
     - `addToClassification` with `../x` returns 400, and no file is written outside the data directory.
     - `addToClassification` with `Bills` appends to `bills.txt`.
2. **Implement:**
   - `ListService.TryNormalizeName(string? raw, out string name)`: trim, lowercase (invariant culture), then match `^[a-z0-9_-]+$`.
   - Delete `SanitizeListName`, which nothing will call any more.
   - `IsInList` and `AddToClassification` use the rule. A rejected name returns 400 with the same plain-text body as today's missing-parameter case. Log it at Warning with the rejected name (A8).
   - Rename `Data/Bills.txt` to `Data/bills.txt`. Use `git mv` in two moves, via a temporary name, because the Mac ignores case.
- **Verify:** all tests pass. `classify` and `addToClassification` still work for lowercase names (acceptance 4).

## Step 2: ListService operations (A3–A6): DONE

- 48/48.

1. **Write tests first**, in a new `ListServiceClassificationTests`:
   - `AddClassification`: creates an empty file and returns true; returns false for an existing file and leaves its content untouched.
   - `GetClassifications`: sorted names without extensions; ignores files that aren't `.txt`; an empty directory returns an empty list.
   - `GetClassificationList`: returns non-blank lines exactly as written, in order; an empty file returns an empty list; a missing classification returns null.
   - `DeleteClassification`: removes the file and returns true; returns false for a missing one.
   - Each method throws `DirectoryNotFoundException` when the data directory is missing, as the existing methods do.
2. **Implement**, on names already checked by the controller:
   - `bool AddClassification(string name)`
   - `IReadOnlyList<string> GetClassifications()`
   - `IReadOnlyList<string>? GetClassificationList(string name)`
   - `bool DeleteClassification(string name)`
- **Verify:** all tests pass.

## Step 3: Endpoints, responses and logging (A2–A6, A8): DONE

- 64/64. 400s return `{ message }` naming the allowed characters; 500s return `{ "message": "internal error" }`.
- Checked with `dotnet run` and curl against a scratch data directory: every response and log line matched the spec.

1. **Write tests first**, in `ListControllerTests`:
   - `POST addClassification`: 200 "created", then 200 "already exists"; a mixed-case name creates a lowercase file.
   - `GET getClassifications`: 200 with sorted names and `message: null`; an empty directory returns an empty list.
   - `GET getClassificationList`: 200 with the lines; an empty file returns an empty list; a missing classification returns 404 with "doesn't exist" and an empty `emails` list.
   - `DELETE deleteClassification`: 200 "deleted", then 200 "doesn't exist".
   - Invalid and missing names return 400 with a JSON `message`, on every endpoint that takes a name.
   - A missing data directory returns 500 from every new endpoint.
   - The full flow from acceptance 2: add, list, `addToClassification`, read back, delete.
2. **Implement:**
   - Models: `MessageResult(message)`, `ClassificationsResult(message, classifications)` and `EmailsResult(message, emails)`, which serialize to camelCase like the existing models.
   - The four controller actions. Catch `DirectoryNotFoundException` and other file errors, log them at Error with the exception, and return 500 with a general message.
   - Log each add and delete at Information with the name.
- **Verify:** all tests pass. Run the service locally (`dotnet run`) and exercise the endpoints with `curl` against a scratch data directory.

## Step 4: Documentation (A10): DONE

- `AgentServices.http` held only the template's `weatherforecast` request, which doesn't exist; replaced with the new endpoints.
- Both solutions build with 0 errors; emailAgent offline 180/180; agentServices 64/64.

- `src/agentServices/requirements.md`:
  - Add the four endpoints and the name rule.
  - Replace the "trim the listName… no errors" line.
- Add the new endpoints to `AgentServices.http`, next to the existing examples.
- **Verify:** both `agentServices.sln` and `emailAgent.sln` build, and the emailAgent offline tests pass (`--filter "Category!=Live"`; mailRouter isn't changed, so this confirms nothing broke).

## Step 5: Deploy to fairladyz (you)

1. **Before deploying (A7):** in the data directory on fairladyz, rename any file whose name has capital letters to lowercase. Because the file system ignores case, rename through a temporary name (`mv Bills.txt tmp.txt && mv tmp.txt bills.txt`).
2. Deploy as usual with `deploy.sh`.
3. Claude smoke-tests against `http://fairladyz.local:8050` with a throwaway classification (such as `plan-smoke-test`): add it, list it, add an address, read it back, delete it. The check also confirms `classify` still answers as before.
