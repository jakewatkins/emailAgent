# Send Email

## Background

Handlers that mailRouter sends emails to need to be able to send mail. The first use is a forwarding handler. Someone registered my address with a government service by mistake, and mail meant for him keeps arriving. The handler will forward that mail to him and then delete the original.

Today the emailServices library and EmailServices.Api can read, delete and move mail and create folders, but they can't send.

## Approach

There is **one operation: send an email.** Replies and forwards are plain sends that the handler builds itself. For example, it puts the original body below its own text, sets the subject to `Fwd: ...` and copies the attachments it has. The service doesn't look up the original message, keep the thread or set reply headers. The agent archives everything and the mailbox is eventually emptied, so keeping threads in the hosted mailbox doesn't matter.

## Scope

- **In scope:**
  - A send operation in `GmailService` and `OutlookService`.
  - Adding the send permission to Outlook sign-in.
  - A send endpoint in EmailServices.Api.
  - Tests and documentation for all of it.
- **Out of scope:**
  - Reply and forward as separate operations, threading, and reply headers (`In-Reply-To`, `References`).
  - Drafts, scheduled sends and send-as aliases.
  - Detecting bounces or other failed deliveries.
  - Inline images (attachments referenced by `cid:`).
  - Protecting the endpoint with authentication. The API runs only in Docker on the local network.
  - OWA. It has been retired.
  - The forwarding handler itself. It will be specified separately and will use this operation.

## Requirements

### S1. Send request entity

`SendEmailRequest` lives in `src/emailServices/Entities/`, next to the other shared entities.

| Field | Type | Notes |
|---|---|---|
| `To` | `List<string>` | Recipient addresses |
| `CC` | `List<string>` | |
| `BCC` | `List<string>` | |
| `Subject` | `string` | |
| `Body` | `string` | Sent exactly as given |
| `IsHtml` | `bool` | `true` sends the body as `text/html`; `false` (the default) sends it as `text/plain`. |
| `Attachments` | `List<EmailAttachment>` | Reuses the existing entity. `Name` and `Content` (base64) are required, and `Type` defaults to `application/octet-stream`. The size comes from the decoded `Content`; the `Size` field is ignored. |

- The sender is always the mailbox the service was created for. There is no `From` field.
- There is one body. The service doesn't generate a plain-text alternative for HTML mail.

### S2. Send result entity

`SendEmailResult` (same folder) follows the `EmailOperationResult` pattern:

| Field | Notes |
|---|---|
| `Success` | |
| `ErrorCode` | One of `EmailOperationErrorCodes`; `0` on success |
| `ErrorMessage` | Empty on success |
| `Service` | Gmail or Outlook |
| `MessageId` | The provider's id for the sent message: Gmail's message id. **Always null for Outlook**, because Graph's `sendMail` returns no id. |
| `SentAt` | UTC time the provider accepted the message; null on failure |

**"Sent" means the provider accepted the message.** A bounce arrives later as a new email and isn't detected.

### S3. Validation

Before calling the provider, the service checks the request. Any failure returns `InvalidRequest` (400) with a message saying what is wrong, and nothing is sent:

- There is at least one recipient across `To`, `CC` and `BCC`.
- Every address is a valid email address.
- The subject and body are not both empty.
- Every attachment has a `Name`, and its `Content` is valid base64 and not empty.
- The attachments are within the size limit (S4).

As with delete and move, the provider methods don't throw for invalid input. Only a null request throws `ArgumentNullException`.

### S4. Size limits

The total size of all attachments, measured after base64 decoding, must not exceed:

| Provider | Limit | Why |
|---|---|---|
| Gmail | 25 MB | Gmail's limit for sending. The message is sent through the Gmail API's upload endpoint, which accepts messages up to 35 MB, enough room for the encoded message. |
| Outlook | 3 MB | Graph's `sendMail` request is limited to 4 MB, and base64 adds about a third. Larger attachments would need a draft and an upload session, which is out of scope. |

A request over the limit fails with `InvalidRequest` before anything is sent. Callers who need to send large files to an Outlook mailbox should send from a Gmail mailbox instead.

### S5. Provider implementations

- **Gmail:** `GmailService.SendEmail(SendEmailRequest)` returns `Task<SendEmailResult>`.
  - Build the message with MimeKit (a new library dependency) and send it through `Users.Messages.Send` with media upload.
  - The existing `mail.google.com` scope already allows sending, so no new consent is needed.
- **Outlook:** `OutlookService.SendEmail(SendEmailRequest)` returns `Task<SendEmailResult>`.
  - Build a Graph `Message` with `FileAttachment`s and send it through `Me.SendMail` with `SaveToSentItems = true`.
  - Add `Mail.Send` to `_scopes`.
- **Both:** follow the existing error pattern. Provider and infrastructure exceptions go through `EmailOperationErrorMapper`, and no exception escapes the method.
- Where the sent copy is stored (Sent / Sent Items) is left to each provider's defaults. Nothing depends on it.

### S6. Logging

- A failure is logged once, at the provider layer, through `EmailOperationLog`, with `Operation = Send`.
- A success is logged with the service, mailbox, recipient count, attachment count, total attachment bytes and `MessageId`.
- **Never log the body or attachment content.** Recipient addresses and the subject may be logged.

### S7. API

- `IEmailOperationsService.SendEmailAsync(string service, string userEmail, SendEmailRequest request)` returns `Task<SendEmailResult>`. It rejects unknown or unsupported services with `InvalidRequest`, the same way the other operations do.
- `POST /api/v1/emails/send?service={service}&userEmail={userEmail}`, with a `SendEmailRequest` JSON body. As with the other endpoints, `service` and `userEmail` go in the query string.
  - **Success:** 200 with `ApiResponse<SendEmailResult>`.
  - **Failure:** ProblemDetails with `status = ErrorCode`, `title = "Email send failed"` and `detail = ErrorMessage`.
  - **Missing or unreadable body:** 400.
- The API's request size limit must allow a 25 MB attachment after base64 encoding. Kestrel's default limit is about 28.6 MB, which is too small, so raise it to 40 MB for this endpoint.

### S8. Outlook permission (manual step)

1. Add the delegated `Mail.Send` permission to the Azure app registration.
2. The refresh token stored in Key Vault doesn't include the new scope. Sign in interactively once, on the Mac rather than in Docker, for each Outlook mailbox. That updates the token in Key Vault.
3. Then deploy. The containers will use the updated token.

### S9. Documentation

Document the send endpoint in `README-Docker.md`, and `SendEmail` in `src/emailServices/README.md`, including these limitations, so handler authors know them:

- **Attachments can be lost when forwarding.** Both readers (`GetEmail`) download attachment metadata only, so `Content` is always null in the `Email` a handler receives (found during Step 2, 2026-12-12; the spec first said only oversized attachments were null). A forward built from that `Email` can't include the attachments. The original is deleted after forwarding, so they are lost for good. This is accepted.
- **Body format.** `Email.Body` holds HTML when the message has it and plain text otherwise, and nothing records which one it is. A handler forwarding a body sends it as-is and must choose `IsHtml` itself.
- **Inline images aren't supported.** Images that HTML mail references by `cid:` appear broken in a forward.
- **Size limits:** 25 MB for Gmail and 3 MB for Outlook, total attachments (S4).
- **"Sent" means the provider accepted the message.** Bounces aren't detected. For Outlook, `MessageId` is always null.
- **The caller is responsible for not sending twice.** The service doesn't remove duplicates. A handler that retries must keep track of what it has already sent.
- **Order for forward-then-delete:** send first, and delete the original only if the send succeeded.

### S10. Testing

- **Offline (no network):**
  - Validation: each rule in S3, plus the size limit for each provider in S4.
  - Gmail MIME building: recipients, CC/BCC, subject, the body's content type for HTML and plain text, and attachments (name, type, content). The builder is a separate class so it can be tested without a connection.
  - Graph message building: the same checks against the Graph `Message`.
  - API endpoint: success, failure as ProblemDetails, an invalid service, and a missing body, with `IEmailOperationsService` mocked as in the existing tests.
- **Live**, tagged `[Trait("Category", "Live")]`:
  - Gmail sends an email with a small attachment to `jake.watkins+test@gmail.com`. Confirm it succeeds, and fetch the sent message by `MessageId`.
  - Outlook (`RunsInCirclesScreaming@msn.com`) sends the same email to the same address. Confirm it succeeds.
  - An end-to-end send through the running API.
- **Before running live tests (manual):** add a Gmail filter so mail to `jake.watkins+test@gmail.com` skips the inbox and gets a label such as `SendTests`. emailAgent reads only the inbox, so these test emails won't be picked up and routed.

### S11. Versioning

The change only adds features, so the library version goes from 2.0.0 to 2.1.0.

## Acceptance criteria

1. The solution builds.
2. All offline tests pass without network access.
3. The live tests send real mail from Gmail and Outlook, and it arrives under the test label.
4. Sending through the API returns a `SendEmailResult`. Invalid requests return 400 with a `detail` that explains the problem.
5. No log line contains the body or attachment content.
6. Both READMEs document the endpoint, the method and the S9 limitations.

## Decisions (2026-12-12)

1. **Send only.** Reply and forward are sends that the handler builds. Threading in the hosted mailbox doesn't matter.
2. **Forwards are inline.** The handler builds them. Attaching the original as `.eml` isn't needed.
3. **No authentication on the endpoint.** The API runs only in Docker on the local network.
4. **Delivered means the provider accepted the message.** Bounces aren't handled.
5. **The handler prevents duplicate sends**, not the service.
6. **The original is deleted after forwarding,** and only after a successful send.
7. **Lost attachments, unknown body format and broken inline images are accepted,** and are documented (S9).
8. **Oversized attachments are rejected before sending,** with limits by provider (S4). They are returned as an `InvalidRequest` result rather than thrown, to match how the library reports other failures.
9. **Where the sent copy is stored doesn't matter.**
10. **The manual Outlook re-consent step is accepted** (S8).
11. **Live tests send to the `+test` address**, which a Gmail filter keeps out of the inbox.
