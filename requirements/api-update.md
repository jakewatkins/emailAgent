# API Update: Report Why Delete/Move Failed

## Background

`IEmailOperationsService` returns `bool` for deleting and moving emails. When an operation fails, the caller gets no information about why. Tracing the call chain shows the reason is lost at three layers:

1. **Provider services** (`GmailService`, `OutlookService`)
   - Gmail delete re-throws `GoogleApiException`; every other failure becomes `false`.
   - Outlook delete catches `ServiceException`, but Graph SDK v5 throws `ODataError`, so every real Graph failure (not found, access denied, ...) falls into the generic catch and becomes `false`.
   - Move (both providers) turns every exception into `false`. A missing Gmail label also becomes `false`.
2. **API** (`EmailServices.Api/Program.cs`)
   - `false` → HTTP 500 "Failed to delete email {id}".
   - Any exception → HTTP 500 "An error occurred while processing...". The provider's message is dropped.
   - An invalid `service` returns 500 on delete/move but 400 on GET.
3. **Client** (`mailboxCleaner/EmailDeleteClient`)
   - Logs only the status code; never reads the response body.
   - Records only `deleted: bool` in the audit file.
   - Retries every 500 three times. Because every failure is a 500 today, permanent failures get retried pointlessly.

There is also a logging defect: `Program.cs` registers `AddSingleton<ILoggerFactory, LoggerFactory>()`, which replaces the Serilog factory set up by `UseSerilog`. Running the API confirms its output uses the default plain-text console format: no JSON, and nothing written to `/logs/emailapi.log`. Each failure is also logged three times, once at each layer.

## Scope

- **In scope:** Gmail and Outlook delete/move; `EmailOperationsService`; the delete/move endpoints; `mailboxCleaner`; logging in those paths; tests for all of it.
- **Also in scope:** upgrading NuGet dependencies in the affected projects (R8), and bumping the library's own package version.
- **Out of scope:**
  - **OWA:** the mailbox was migrated to Gmail. `OwaService` is left unchanged and the API keeps rejecting `service=OWA`.
  - **`GetEmails`:** unchanged. (`CreateFolder` was added to scope as R9.)
  - **mailRouter and emailAgent:** they don't call delete/move.

## Requirements

### R1. `EmailOperationResult` entity

Lives in `src/emailServices/Entities/` (namespace `EmailAgent.Entities`), next to the other shared entities, so both the library and the API can use it.

```csharp
public class EmailOperationResult
{
    public bool Success { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
    public int ErrorCode { get; set; }   // one of EmailOperationErrorCodes

    public static EmailOperationResult Ok();
    public static EmailOperationResult Fail(int errorCode, string errorMessage);
}
```

- On success: `Success = true`, `ErrorCode = 0`, `ErrorMessage = ""`.
- `ErrorMessage` is a short, human-readable description of what failed, including the provider's own message when there is one (e.g. `Gmail could not delete email 18c...: Requested entity was not found.`). It must never contain tokens or secrets.
- No provider-specific error code field. Provider details go to the log only (R4).

### R2. Fixed internal error codes

Defined as constants in `EmailOperationErrorCodes` (same folder). The values deliberately match HTTP status codes, so the API can pass them straight through (R5) and clients can apply standard retry rules (R6).

| Code | Name | Used when |
|------|------|-----------|
| 0 | `None` | Success |
| 400 | `InvalidRequest` | Unknown or unsupported service (including OWA); empty email ID or folder; `Email.Service` doesn't match the provider; provider returned 400 or any other unlisted 4xx |
| 401 | `AuthenticationFailed` | Token missing, expired or refresh failed (e.g. Google `TokenResponseException`, MSAL `MsalUiRequiredException`); provider returned 401 |
| 403 | `PermissionDenied` | Provider returned 403 (except rate limiting, below) |
| 404 | `NotFound` | Email or destination folder doesn't exist; provider returned 404 |
| 409 | `Conflict` | The folder being created already exists; provider returned 409 (added 2026-11-28 with R9) |
| 429 | `RateLimited` | Provider returned 429, or Gmail returned 403 with reason `rateLimitExceeded` / `userRateLimitExceeded` |
| 500 | `InternalError` | Unexpected exception in our code or infrastructure (e.g. Key Vault failure) |
| 502 | `ProviderError` | Provider returned 5xx; network failure (`HttpRequestException`); timeout |

Exception-to-code mapping lives in one place (a small static mapper in the library) so it can be unit tested without network access.

### R3. Provider services return results

- `GmailService` and `OutlookService`:
  - `DeleteEmail(Email)` returns `Task<EmailOperationResult>`.
  - `MoveEmailToFolder(string, string)` returns `Task<EmailOperationResult>`.
- **Throw only for programmer errors:** a null `email` argument still throws `ArgumentNullException`.
- **Return a failed result for everything else:**
  - Validation failures (empty email ID or folder, wrong service type) → `InvalidRequest`. Move currently throws `ArgumentException`; it changes to match delete.
  - Provider and infrastructure exceptions → mapped per R2. No exception escapes these methods.
  - Gmail destination label not found → `NotFound`, with a message naming the folder.
- Success behavior is unchanged.

### R4. Logging

- All services keep using `ILogger`. No `Console.Write` in the library or the API. mailboxCleaner's console progress output is user-facing and stays as it is.
- **Logging sinks come from configuration, not code,** so sending logs to New Relic later is a configuration change for the API and mailboxCleaner. mailboxCleaner already reads its sinks from `settings.json`. The API changes from hardcoded sinks to `ReadFrom.Configuration`, with:
  - `appsettings.json`: the current production sinks (JSON console and `/logs/emailapi.log`).
  - `appsettings.Development.json`: a local log file, for development.
- **Fix the API's logger factory:** remove the `AddSingleton<ILoggerFactory, LoggerFactory>()` registration so the Serilog factory from `UseSerilog` is used. After the fix, the API's console output must be Serilog JSON and logs must be written to the configured file sink.
- **The provider layer logs each failure once**, with the exception attached:
  - Structured properties: `Operation` (Delete/Move), `Service`, `EmailId`, `UserEmail`, `ErrorCode`.
  - Expected failures (400/401/403/404/429) log at `Warning`; 500/502 log at `Error`.
- **Higher layers don't re-log the stack trace.** `EmailOperationsService` and the endpoints log a single line with the outcome and `ErrorCode`.

### R5. API service and endpoints

- `IEmailOperationsService`:
  - `DeleteEmailAsync` returns `Task<EmailOperationResult>`.
  - `MoveEmailAsync` returns `Task<EmailOperationResult>`.
- `EmailOperationsService` returns `InvalidRequest` for an unknown or unsupported `service` instead of throwing, and otherwise returns the provider's result unchanged.
- `DELETE /api/v1/emails/{emailId}` and `PUT /api/v1/emails/{emailId}/move`:
  - **Success:** response body unchanged (backward compatible).
  - **Failure:** ProblemDetails with `status = ErrorCode` and `detail = ErrorMessage`. `title` stays "Email deletion failed" / "Email move failed".
  - An unexpected exception reaching the endpoint (shouldn't happen) still returns a generic 500.

### R6. mailboxCleaner

- `EmailDeleteClient` reads the ProblemDetails body on failure and returns the status and detail to the caller. It defines its own small result type and does not reference the emailServices library.
- **Retry only transient failures:** network exceptions, timeouts, 429 and 5xx. Never retry 400/401/403.
- 404 keeps meaning "already deleted" and counts as success.
- `AuditRecord`:
  - Gains `errorCode` (`int?`) and `errorMessage` (`string?`), both null on success.
  - Existing audit files (with only `id` and `deleted`) must still load.
- Each failure is logged with its email ID, status and detail.

### R7. Automated testing

- **Offline by default:** `dotnet test src/emailAgent.sln --filter "Category!=Live"` must run every offline test and no test that touches a real mailbox or Key Vault. Every live test gets `[Trait("Category", "Live")]`, including all of `emailServices.Tests`, which currently has no traits.
- **New offline tests:**
  - **Error mapper:** every row of the R2 table, using constructed `GoogleApiException`, `ODataError`, `TokenResponseException`, `MsalUiRequiredException`, `HttpRequestException`, `TaskCanceledException` and a generic exception.
  - **`GmailService` validation:** wrong service type, empty ID and empty folder return `InvalidRequest` (possible offline because `KeyVaultService` doesn't touch the network until it's used).
  - **`EmailOperationsService`:** invalid and OWA service return `InvalidRequest`.
  - **API endpoints (mocked service):** each error code maps to the matching HTTP status with `detail` set, for both delete and move. Success bodies are unchanged. Invalid service on delete returns 400 (replaces the test that expects 500).
  - **API logging:** the resolved `ILoggerFactory` is Serilog's.
  - **mailboxCleaner** (new test project `tests/mailboxCleaner.Tests`, using a fake `HttpMessageHandler`):
    - Success.
    - 404 counts as success.
    - 400/401/403 fail without retry.
    - 429/500/502 are retried, then fail with the detail.
    - A network exception is retried.
    - The ProblemDetails `detail` is captured.
    - Audit records round-trip with the new fields, and old-format files still load.
- **Live tests** (`Category=Live`). They use real accounts: `jakew@guerillaprogrammer.com` (Gmail) and `RunsInCirclesScreaming@msn.com` (Outlook). The mail in them is expendable, and Claude may run these tests at each checkpoint without asking first. The Outlook test that targets the placeholder `test@outlook.com` is pointed at `RunsInCirclesScreaming@msn.com`.
  - Existing Gmail/Outlook delete and move tests assert `result.Success`.
  - Deleting the same email twice returns `NotFound` the second time, for both providers.
  - Moving to a non-existent folder returns `NotFound`, for both providers.
  - Live API end-to-end: deleting a non-existent email returns 404 with a non-empty `detail`.

### R9. `CreateFolder` reports why it failed

Added to scope 2026-11-28.

- **`CreateFolderResponse` gains `int ErrorCode`.** It's 0 on success; on failure it's one of the R2 codes. `Message` keeps carrying the error text, so the JSON contract only gains a field.
- **Gmail and Outlook `CreateFolder`:**
  - An empty folder name returns `InvalidRequest` instead of throwing `ArgumentException`.
  - Provider exceptions are mapped by the R2 mapper.
  - A folder that already exists returns `Conflict`.
- **Logging:** each failure is logged once, with `Operation`, `Service`, `FolderName`, `UserEmail` and `ErrorCode` (R4 levels).
- **API:** `POST /api/v1/folders` failures return `status = ErrorCode` instead of always 500 (done with the other endpoints in plan Step 6).
- **Tests:**
  - Offline: Gmail empty-name validation; mapper 409 → `Conflict`.
  - Live: creating the same folder twice returns `Conflict`, for both providers.

### R8. Dependency upgrades and .NET 10

- **Projects moved to net10.0:** `emailServices`, `EmailServices.Api`, `EmailServices.Api.Tests`, `mailboxCleaner` and `EmailAgent`. `EmailProcessor` and `testEmailServices` also move, because a net10 library can't be referenced from net8 or net9. `mailRouter` and `emailServices.Tests` were already on net10.
  - **Why:** the latest Microsoft.Extensions, System.Text.Json and Serilog packages (11.x) only support .NET 10 and later, and .NET 8 and 9 have reached end of support. Decided 2026-11-28.
  - **Unchanged:** `outlookAgent`, `owaAgent`, `gmailAgent` and `models` don't use the library.
  - **Also updated:** the API Dockerfile uses the `sdk:10.0` / `aspnet:10.0` images, and the `.vscode/launch.json` paths point at `net10.0`.
- **Packages:** latest stable in every project above, with these exceptions:
  - **FluentAssertions:** 7.2.2, the last free version (8 and later uses a paid commercial license).
  - **Microsoft.AspNetCore.Mvc.Testing:** 10.0.x, to match the ASP.NET Core 10 runtime. 11.x supports only net11.
  - **xunit:** stays on v2 (2.9.3). Runner 4.x still supports v2.
  - **Microsoft.Graph 6.11.1:** compiled without code changes.
- **Removed `Microsoft.AspNetCore.HealthChecks` 1.0.0** from the API. This 2016 package pulled in ASP.NET Core 1.0 packages with high-severity vulnerabilities (NU1903) and Libuv (NETSDK1206). Health checks come from the ASP.NET Core framework itself.
- **The library's own package version goes from 1.2.0 to 2.0.0**, because the return types change.
- **Done separately, first,** before any functional change (plan Step 0).
- **Known warnings left:** NU1701 (the old Exchange Web Services package used by OWA), SYSLIB0014 (`ServicePointManager` in `OwaService`) and CS8603 (`EmailAgent`). All are out of scope.

## Acceptance criteria

1. `dotnet build src/emailAgent.sln -m:1` succeeds.
2. All offline tests pass, and the offline run touches no network resources.
3. A failed delete or move through the API returns the matching status code and a `detail` explaining the failure.
4. The API's log output is Serilog JSON, and each failure appears once with the provider exception attached.
5. mailboxCleaner's audit file shows `errorCode` and `errorMessage` for each failed delete.
6. Live tests pass when run against real accounts.

## Decisions (2026-11-28)

1. **New Relic:** reached through configuration only, because everything logs through `Microsoft.Extensions.Logging`. Development logs go to a local file. See R4.
2. **Packages:** dependencies are upgraded as part of this work (R8), and the library becomes 2.0.0.
3. **Testability:** no provider factory. `EmailOperationsService` routing is covered by live tests; how long they take doesn't matter.

## Noted, not addressed here

- Outlook move looks up folders with `displayName eq '{name}'`. A name containing `'` breaks the filter, and only top-level folders are searched.
- `DeleteEmailAsync_WithValidServiceNames_ShouldParseCorrectly` takes most of the offline test run's ~51s, because creating `AgentConfiguration` loads Key Vault secrets. Accepted per decision 3.
