# API Update: Implementation Plan

Implements [api-update.md](api-update.md). Each step ends at a green checkpoint: the solution builds, and all offline tests pass. Stop at each checkpoint so you can review the diff and commit.

## Conventions for every step

- **Write tests first** for new behavior. Confirm they fail for the right reason, then implement.
- **Always pass absolute `/Volumes/Storage/...` paths to `dotnet`.** The shell's `$PWD` is the `/Users/jakewatkins/source` symlink, and relative paths resolved through it leave projects identified under two different paths. NuGet then silently drops the project references (missing DLLs at test time), and parallel builds fight over file locks. With absolute paths, `-m:1` isn't needed.
- **Build:** `dotnet build /Volumes/Storage/jakewatkins/source/projects/emailAgent/src/emailAgent.sln`.
- **Offline tests:** `dotnet test <abs>/src/emailAgent.sln --filter "Category!=Live"`.
- **Live tests:** `dotnet test <abs>/tests/emailServices.Tests/emailServices.Tests.csproj` (and `--filter "Category=Live"` for the API's live tests once the API is running). The test accounts' mail is expendable, so Claude runs these at each checkpoint that touches a provider.
- **Baseline (2026-11-28, before any upgrade):**
  - The solution builds.
  - **Offline:** `EmailServices.Api.Tests` passes 22/22. The 6-case valid-service-names theory was retagged `Live`: it reached Key Vault and MSAL, and its fake account triggered an interactive sign-in.
  - **Live:** `emailServices.Tests` passes 6/9. The 3 `OutlookServiceTests` failures already existed: the tests pass the display name `"Recruiters"` where Graph needs a folder ID, so Graph returns "Id is malformed".
  - Live classes now run serially (`AssemblyInfo.cs`), because the delete and move tests both used the first inbox email.

## Step 0: Dependency upgrades and .NET 10 (R8): DONE 2026-11-28

- **Upgrades:** packages upgraded and projects retargeted to net10.0, as recorded in R8. The live Outlook `Recruiters` tests were fixed: each test now creates its own folder and moves one inbox email into it, because Graph addresses custom folders by ID, not name.
- **Results:**
  - **Build:** solution builds with 0 errors. Warnings are only the existing NU1701 ones.
  - **Offline:** 22/22.
  - **Live:** 9/9, up from the 6/9 baseline.
  - **API publish:** Release publish (the Dockerfile's publish step) succeeds on net10.0.
- **Deferred to Step 8:** building the Docker image, because the Docker daemon wasn't running.

## Step 1: Make the offline test run safe: DONE

- Add `[Trait("Category", "Live")]` to every test class in `tests/emailServices.Tests`. All five files are live today.
- Point the Outlook test that uses `test@outlook.com` at `RunsInCirclesScreaming@msn.com`.
- **Verify:**
  - `dotnet test src/emailAgent.sln -m:1 --filter "Category!=Live" --list-tests` shows no `emailServices.Tests` tests.
  - The offline run still passes 28/28.

## Step 2: Result entity, error codes and mapper (library) (R1, R2): DONE

- The mapper lives in `Core/EmailOperationErrorMapper.cs`, not `Entities/`, because it's logic rather than data. `FromException(ex, context)` returns the failed result directly, and walks the inner-exception chain, since Gmail wraps auth failures.

1. **Write tests first**, in `tests/emailServices.Tests/Unit/EmailOperationErrorMapperTests.cs`:
   - One case per R2 row, using constructed exceptions:
     - `GoogleApiException` with 400/401/403/404/429/500/503.
     - Gmail 403 with reason `rateLimitExceeded`.
     - `ODataError` with each status.
     - `TokenResponseException`, `MsalUiRequiredException`, `HttpRequestException`, `TaskCanceledException` and a plain `Exception`.
   - `Ok()` / `Fail()` factory behavior.
2. **Implement:** add `EmailOperationResult`, `EmailOperationErrorCodes` and `EmailOperationErrorMapper` in `src/emailServices/Entities/`.
   - The mapper returns `(int code, string message)` from an exception.
   - Callers add the operation context to the message.
- **Verify:** the new mapper tests pass, and the offline run is green.

## Step 3: `GmailService` delete/move return results (R3, R4): DONE

- Offline: 39 tests in `emailServices.Tests`. Live Gmail: 5/5; the second delete returns the real Gmail 404 "Requested entity was not found."
- `Core/EmailOperationLog.Failure` is the shared once-per-failure logger (Warning for 4xx, Error for 5xx).
- `EmailOperationsService` bridges with `.Success` until Step 5, instead of changing its private helper types.

1. **Write tests first**, in `tests/emailServices.Tests/Unit/GmailServiceValidationTests.cs`, using in-memory config with a dummy `keyvaultName`:
   - Delete with wrong service type → `InvalidRequest`.
   - Delete with empty ID → `InvalidRequest`.
   - Delete with null email → throws `ArgumentNullException`.
   - Move with empty ID or empty folder → `InvalidRequest`.
2. **Implement:**
   - Change both signatures to return `Task<EmailOperationResult>`.
   - Replace the catches with one catch that calls the mapper.
   - Return `NotFound` when the label isn't found.
   - Log once per failure using R4's structured properties and levels.
3. **Update the live tests** in `GmailDeleteIntegrationTests` and `GmailCreateFolderIntegrationTests` to assert `result.Success`, then add:
   - Delete the same email twice → the second call returns `NotFound`.
   - Move to a non-existent label → `NotFound`.
- **Compile note:** the API calls these methods, so `EmailOperationsService`'s private helpers must also change from `bool` to `EmailOperationResult` in this step. The public interface changes in Step 5.
- **Verify:** builds; offline green; live Gmail tests pass (`--filter "FullyQualifiedName~Gmail"`).

## Step 4: `OutlookService` delete/move return results (R3, R4): DONE

- Offline: 61. Live: 13/13, on two consecutive clean runs.
- Second delete returns Graph's real 404 ("The specified object was not found in the store.").
- **Missing folder:** the first live run showed Graph returns 400 "Id is malformed" when a missing folder name is passed through as an ID. Move now confirms the folder ID with `GET mailFolders/{id}` when the name lookup misses, and returns `NotFound` when Graph rejects it (400/404), matching Gmail.
- **Seen once:** `CreateFolder` (out of scope) failed in the `Recruiters` test setup with an ODataError whose body couldn't be deserialized, most likely a transient Graph or throttling response. `CreateFolderResponse` doesn't carry a status code, so it can't be confirmed. Not reproduced in the two reruns.

1. **Implement:** the same changes as Step 3.
   - Remove the dead `catch (ServiceException)`; `ODataError` goes through the mapper.
   - There are no offline validation tests: `AgentConfiguration` loads Key Vault secrets in its constructor. The mapper tests (Step 2) cover the error translation.
2. **Update the live tests** in `OutlookDeleteIntegrationTests` and `OutlookCreateFolderIntegrationTests`, then add:
   - Delete twice → `NotFound`.
   - Move to a non-existent folder → `NotFound`.
- **Watch for:** Graph may return a different status for a re-deleted message, because ids can change when a message moves to Deleted Items. If the live run shows that, we adjust the mapping or the test together. We don't guess.
- **Verify:** builds; offline green; live Outlook tests pass.

## Step 4b: `CreateFolder` reports why it failed (R9): DONE

- Offline: 66. Live: 15/15.
- Real duplicate responses:
  - Gmail: 409 "Label name exists or conflicts".
  - Graph: 409 "A folder with the specified name already exists."
- The API endpoint status mapping is still in Step 6.

1. **Tests first:**
   - Mapper: 409 → `Conflict` (Google and Graph).
   - Offline: Gmail empty or whitespace name → `InvalidRequest`, logged once with `FolderName`.
   - Live: create the same folder twice → `Conflict` (both providers).
2. **Implement:**
   - Add `EmailOperationErrorCodes.Conflict` and `CreateFolderResponse.ErrorCode`.
   - Map 409 → `Conflict`.
   - Add `EmailOperationLog.FolderFailure`.
   - Gmail/Outlook `CreateFolder` return failure responses instead of throwing.
- **Verify:** offline green; live green.

## Step 5: `EmailOperationsService`, interface and endpoint status mapping (R5, R9): DONE

- **Merged in from Step 6:** the endpoints now return `status = ErrorCode` (with a fallback to 500) and `detail = reason`. Changing the interface's return type forced the endpoint changes anyway.
- **Provider-setup failures** (Key Vault or configuration exceptions while creating Gmail/Outlook services) are now mapped to results with a reason, instead of escaping as a generic 500.
- **`CreateFolderAsync`** returns 400 for an invalid service instead of throwing.
- **Removed:** the endpoints' dead `catch (NotImplementedException)` (move) and `catch (ArgumentException)` (folders).
- **Tests:**
  - Offline: 96 total. `ErrorResponseIntegrationTests` checks every code on all three endpoints.
  - Live: 22 (15 library + 7 API in-process). The fake-account move test became a real-account `Live` test (Gmail 404 via `STARRED`).
  - The service-name theory now uses the real accounts.

1. **Rewrite the tests first** in `Unit/EmailOperationsServiceTests.cs`:
   - Invalid service on delete or move returns `InvalidRequest` (no throw).
   - `OWA` returns `InvalidRequest`.
   - The existing valid-service-names theory is kept, asserting the result isn't `InvalidRequest`. It stays slow; see open question 3.
2. **Implement:**
   - Change both interface methods to return `Task<EmailOperationResult>`.
   - Remove the rethrowing try/catch from delete/move.
   - Log one outcome line.
3. **Update the mocks** in `RetrieveAndDeleteIntegrationTests` and `CreateFolderAndMoveIntegrationTests`: `.ReturnsAsync(EmailOperationResult.Ok())`.
- **Verify:** builds; offline green.

## Step 6: API logging (R4): DONE

- **Logger factory:** removed the `AddSingleton<ILoggerFactory, LoggerFactory>()` override. A test proved the factory wasn't Serilog's before the fix.
- **Configuration:** `UseSerilog(... ReadFrom.Configuration ..., preserveStaticLogger: true)`.
  - `preserveStaticLogger` stops in-process test hosts from sharing the static `Log.Logger` and writing into each other's sinks.
- **Sinks moved to `appsettings.json`:** JSON console, plus a JSON file at `/logs/emailapi.log`. The file used to be plain text.
  - `appsettings.Development.json` is gitignored (local only). It sets `logs/emailapi.log`.
  - `deploy/docker-compose.yml` (Development) pins the path back to `/logs/emailapi.log` with an environment variable.
- **Levels:** the configured levels now apply (Development: Debug; Production: Information with Microsoft/System at Warning). Before, the code forced Information.
- **Tests:** offline 98, green on 3 consecutive runs. `LoggingConfigurationTests` checks the factory type, the file sink from configuration, JSON lines, and exactly one app-level warning per failure.
- **Manual check:** Development run, `DELETE service=Bogus` returns 400 with a detail; the local file has a single JSON warning.

1. **Write tests first**, in `Integration/ErrorResponseIntegrationTests.cs` (mocked service):
   - A theory over each error code, for delete, move and create folder: response status equals the code, and `detail` equals the message.
   - Success bodies are unchanged.
   - In `ApiIntegrationTests`: invalid service on delete returns 400 (replaces the 500 expectation).
   - A logging test: resolve `ILoggerFactory` from the `WebApplicationFactory` services and assert it's Serilog's factory.
2. **Implement:**
   - Map failed results to `Results.Problem(statusCode: result.ErrorCode, detail: result.ErrorMessage, title: ...)`.
   - Remove the `AddSingleton<ILoggerFactory, LoggerFactory>()` line.
   - Switch Serilog to `ReadFrom.Configuration`. Move the current sinks into `appsettings.json`, and add `appsettings.Development.json` with a local file sink.
- **Verify:**
  - Offline green.
  - Manual: run the API locally and send `DELETE` with `service=Bogus`. The response is 400 with a `detail`, and the console shows a single JSON log entry.

## Step 7: mailboxCleaner (R6): DONE

- **Client:** `EmailDeleteClient.DeleteAsync` returns `DeleteResult(Deleted, ErrorCode, ErrorMessage)`. It reads the ProblemDetails `detail`, falling back to the raw body, then to the status text. It retries only network errors, timeouts, 429 and 5xx. 404 still counts as success. The retry delay is a constructor parameter (default 1s).
- **Audit:** `AuditRecord` gains `errorCode`/`errorMessage`, omitted when null, so success records and old files are unchanged.
- **New test project:** `tests/mailboxCleaner.Tests` (in the solution), 18 offline tests. Offline total is now 116.
- **End-to-end (local API in Development + real accounts):** a malformed Outlook ID and an unknown service each land in the audit file with 400 and the provider's or API's reason, with no retries.

1. Create `tests/mailboxCleaner.Tests` (xunit, matching the other test projects) and add it to `src/emailAgent.sln`.
2. **Write tests first**, using a fake `HttpMessageHandler` that counts calls. Use a zero-delay retry option in tests to keep them fast:
   - 200 → success.
   - 404 → success.
   - 400/401/403 → fail after 1 call.
   - 429/500/502 → retried 4 times total, then fail with the detail.
   - `HttpRequestException` → retried.
   - ProblemDetails `detail` is captured.
   - `AuditFile`: records round-trip with `errorCode`/`errorMessage`, and an old-format file loads.
3. **Implement:**
   - The client returns a local result record.
   - The retry predicate adds 429.
   - Parse the ProblemDetails body.
   - Add the `AuditRecord` fields.
   - `Program.cs` records the error details.
   - If the retry delay can't be injected, make it a constructor parameter that defaults to the current 1s.
- **Verify:** builds; offline green, including the new project.

## Step 8: Live verification (with you): DONE

- **Target changed:** fairladyz was unavailable, so the deployment target is the local Docker container (`cd deploy && docker compose up -d --build`, port 5005). It authenticates to Key Vault with the service-principal credentials in `deploy/.env`, which is gitignored.
- **Fixes found while deploying:**
  - The .NET 10 images are Ubuntu-based, so the Dockerfile now creates its user with `groupadd`/`useradd` instead of `addgroup`/`adduser`.
  - The dev compose file had the wrong build context, a misplaced `image:` and port 5000, and mounted an unused `settings.json`. All fixed.
  - `LiveApiEndToEndTests` defaulted to the personal Gmail account. It now defaults to the test account `jakew@guerillaprogrammer.com`.
- **Results:**
  - Live library suite: 59/59.
  - `LiveApiEndToEndTests` against the container: 2/2, including the new 404 case.
  - mailboxCleaner: the audit file holds `errorCode`/`errorMessage` for the bad Outlook ID and the invalid service, and the missing Gmail ID counts as already deleted. The container's file log shows one JSON Warning for the 404, with `Operation`, `Service`, `EmailId`, `UserEmail` and `ErrorCode`.


1. **Live library tests:** the full `emailServices.Tests` suite.
2. **Deploy** the API to the dev container, then run `LiveApiEndToEndTests` with the new case: deleting a non-existent ID returns 404 with a `detail`.
3. **mailboxCleaner:** run it against a small file containing one valid ID and one bogus ID. Confirm the audit file shows `errorCode`/`errorMessage` for the bogus one, and the API log shows one JSON entry for it.
4. Confirm the API and mailboxCleaner pick their log sinks up from configuration only, so New Relic can be added later without code changes.
- **Done when:** all acceptance criteria in `api-update.md` are met.

## Risks

- **Constructing SDK exceptions in tests:** `ODataError` and `GoogleApiException` have settable status properties, so this should work. If one can't be constructed, the mapper takes the status code as a separate overload, and we test that instead.
- **Live-test data:** the delete tests consume real inbox emails, as they do today. Make sure the test accounts have expendable mail.
