# Send Email: Implementation Plan

Implements [send-email.md](send-email.md). Each step ends at a green checkpoint: the solution builds and all offline tests pass. Stop at each checkpoint so you can review the diff and commit.

## Conventions for every step

- **Write tests first** for new behavior. Confirm they fail for the right reason, then implement.
- **Always pass absolute `/Volumes/Storage/...` paths to `dotnet`** (see [api-update-plan.md](api-update-plan.md) for why).
- **Build:** `dotnet build /Volumes/Storage/jakewatkins/source/projects/emailAgent/src/emailAgent.sln`.
- **Offline tests:** `dotnet test <abs>/src/emailAgent.sln --filter "Category!=Live"`.
- **Live tests:** `dotnet test <abs>/tests/emailServices.Tests/emailServices.Tests.csproj --filter "Category=Live"`. The test mailboxes are expendable, so Claude runs these at each checkpoint that touches a provider.
- **Baseline (2026-12-12, before Step 1):** the solution builds with 0 errors; the offline tests pass 124/124 (mailboxCleaner 18, emailServices 44, generalHandler 8, API 54).

## Step 0: Manual setup (you)

Do these before Step 3 (Outlook live tests) and Step 5 (live tests):

1. **Gmail filter:** mail to `jake.watkins+test@gmail.com` → skip the inbox and apply the label `SendTests`.
2. **Azure app registration:** add the delegated Microsoft Graph permission `Mail.Send`.
3. **Outlook re-consent:** done in Step 3, once the new scope is in the code.

## Step 1: Entities, validation and MIME building (library, offline only) (S1–S4): DONE

- `SendEmailResult` derives from `EmailOperationResult`, so `EmailOperationLog` and the API's `StatusFor` work unchanged.
- Also rejects an attachment with an invalid content type, and an address without a domain (MimeKit accepts a bare local part).
- MimeKit 5.1.0. Offline: emailServices 68/68.


1. **Write tests first**, in `tests/emailServices.Tests/Unit/`:
   - `SendEmailValidatorTests`:
     - No recipients.
     - An invalid address in each of To, CC and BCC.
     - Subject and body both empty.
     - An attachment with no name, empty content or invalid base64.
     - At the size limit (passes) and 1 byte over (fails), for each provider.
     - A valid request passes.
   - `GmailMimeBuilderTests`:
     - From, To, CC and BCC headers.
     - Subject.
     - `text/html` when `IsHtml` is true, `text/plain` otherwise.
     - Each attachment's name, type and decoded bytes.
     - A missing attachment `Type` becomes `application/octet-stream`.
2. **Implement:**
   - `Entities/SendEmailRequest.cs` and `Entities/SendEmailResult.cs`, with `Ok(service, messageId)` and `Fail(service, code, message)` factory methods.
   - `Core/SendEmailValidator.cs`: `Validate(request, maxAttachmentBytes)` returns null when the request is valid, or a failed `SendEmailResult`. Addresses are checked with MimeKit's `MailboxAddress.TryParse`.
   - `Core/GmailMimeBuilder.cs`: `Build(request, fromAddress)` returns a `MimeMessage`.
   - Add the `MimeKit` package to `emailServices.csproj`, and bump `<Version>` to 2.1.0.
- **Verify:** the new tests pass, and the offline run is green.

## Step 2: `GmailService.SendEmail` (S5, S6): DONE

- Live: passes. The test attachment is binary, because the Gmail reader treats a `text/plain` attachment as body text (existing bug, not fixed here).
- Found: neither reader downloads attachment content, so `Email.Attachments[].Content` is always null. Spec S9 updated.


1. **Implement** `SendEmail(SendEmailRequest)`:
   - Throw `ArgumentNullException` for a null request.
   - Validate with the 25 MB limit.
   - `EnsureConnection` and `RateLimitDelay`.
   - Build the MIME, write it to a stream, and send it with `Users.Messages.Send(new Message(), "me", stream, "message/rfc822")` (media upload).
   - Return `Ok` with the returned message id.
   - On an exception, return `Failed("Send", ...)` through `EmailOperationErrorMapper`.
   - Log success per S6, with no body or attachment content.
2. **Live test**, in `tests/emailServices.Tests/GmailSendIntegrationTests.cs` (tagged Live):
   - Send to `jake.watkins+test@gmail.com` with a small text attachment.
   - Assert that it succeeded and that `MessageId` is set.
   - Fetch that message and check its subject.
- **Verify:** offline is green, and the Gmail live test passes. Check by eye that the email is under `SendTests` and not in the inbox.

## Step 3: `OutlookService.SendEmail` and the `Mail.Send` scope (S5, S6, S8): DONE

- Consent given 2026-12-12. Outlook send live 2/2 (includes the 3 MB limit check); all library live tests 18/18 with the new scope.


1. **Write tests first**, in `tests/emailServices.Tests/Unit/GraphMessageBuilderTests.cs`:
   - Recipients map to `ToRecipients`, `CcRecipients` and `BccRecipients`.
   - `IsHtml` maps to `BodyType.Html`, and false to `BodyType.Text`.
   - Attachments become `FileAttachment`s with name, content type and decoded bytes.
2. **Implement:**
   - `Core/GraphMessageBuilder.cs`: `Build(request)` returns a Graph `Message`.
   - Add `"Mail.Send"` to `OutlookService._scopes`.
   - `SendEmail`: validate with the 3 MB limit, then `Me.SendMail.PostAsync(new SendMailPostRequestBody { Message = ..., SaveToSentItems = true })`. Return `Ok` with a null `MessageId`. Errors are handled as in Gmail.
3. **Re-consent (you):** run the Outlook live test once on the Mac. MSAL will open a browser for `RunsInCirclesScreaming@msn.com`. Approve it, and the new token is stored in Key Vault.
4. **Live test**, in `tests/emailServices.Tests/OutlookSendIntegrationTests.cs` (tagged Live): send to the `+test` address and assert that it succeeded.
- **Verify:**
  - Offline is green.
  - The Outlook live test passes after re-consent.
  - The existing Outlook live tests (delete, move, create folder) still pass with the new scope.

## Step 4: API service and endpoint (S7): DONE

- Offline: API 65/65; all offline 172/172. Whether the 40 MB request limit is enforced is checked against the real server in Step 5 (TestServer doesn't enforce Kestrel limits).


1. **Write tests first:**
   - `tests/EmailServices.Api.Tests/Unit/EmailOperationsServiceTests.cs`: an invalid service or OWA returns `InvalidRequest`.
   - `tests/EmailServices.Api.Tests/Integration/SendEmailEndpointTests.cs`, with `IEmailOperationsService` mocked as in `CreateFolderAndMoveIntegrationTests`:
     - Success → 200 with `ApiResponse<SendEmailResult>`.
     - A failed result (e.g. 400, 401, 502) → ProblemDetails with that status, title `Email send failed`, and the detail.
     - A missing body → 400.
2. **Implement:**
   - `IEmailOperationsService.SendEmailAsync`, routed through `TryParseService` and `RunWithProviderAsync`. A setup failure becomes a failed `SendEmailResult`.
   - `MapPost("/api/v1/emails/send", ...)` in `Program.cs`, following the existing endpoints' pattern and `StatusFor`.
   - Raise the endpoint's maximum request body size to 40 MB, with `.WithMetadata(new RequestSizeLimitAttribute(40_000_000))`.
- **Verify:** offline is green.

## Step 5: Live API end to end and Docker: DONE

- Local Docker: `deploy/live-test.sh http://localhost:5005` passes 18 + 12. The container sent from Gmail and Outlook without signing in again, and a ~35 MB request reached validation (400, not 413), so the 40 MB limit is enforced. Container logs show counts only, no bodies or attachment content.
- Not yet deployed to fairladyz.


1. **Live test**, added to `tests/EmailServices.Api.Tests/Integration/LiveApiEndToEndTests.cs`: send through the API (Gmail mailbox → `+test` address) and assert a 200 with `Success`.
2. Build the API Docker image. Run it, send one email from each mailbox through the container, and confirm it uses the Outlook token from Key Vault without asking to sign in.
- **Verify:** all live tests pass, including the earlier steps', and both container sends succeed.

## Step 6: Documentation (S9): DONE

- `README-Docker.md`, "API Endpoints": the send endpoint, an example request body, the response, the error statuses and the S9 limitations.
- `src/emailServices/README.md`: `SendEmail` under each service, the `SendEmailRequest` and `SendEmailResult` entities, and the same limitations.
- `README.md`, "Microsoft Azure App Registration": add `Mail.Send` to the permissions list.
- Fix the `PUT .../move` line in `README-Docker.md` that still says "(NotImplemented)". Move has been implemented.
- **Verify:** both documents say what each S9 point says.

## Step 7: Publish the package: DEFERRED

- Deferred until after this project (decided 2026-12-12). `local-nuget-source` stops at 1.1.0, and 2.0.0 was never packed. When publishing starts again, pack the current version there.

## After this work

- **Forwarding handler:** its own short spec, covering the rule config (which sender or recipient → which address), building the forward, preventing duplicate sends, and send-then-trash. It will most likely add `SendAsync` to `generalHandler`'s `IMailboxOperations`, which calls the library directly.
