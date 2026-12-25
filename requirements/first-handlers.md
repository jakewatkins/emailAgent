# First Handlers: Jacob, Spam, Recruiting

## Background

emailAgent downloads mail, mailRouter classifies each email and posts it to the handler for its classification. The pieces handlers need are in place: the emailServices library can trash, delete and send mail, and agentServices stores classifications and the addresses in them. What's missing is handlers that do something.

generalHandler (`handlers/generalHandler`) is the web API that holds the handlers for now. It already has `POST /email/spam`, which moves the email to the trash, but it has never been deployed: nothing answers on `fairladyz.local:3003`, so mailRouter's `spam` route currently fails.

This unit of work adds the first three handlers to generalHandler and wires them up.

## Scope

- **In scope:**
  - A `jacob` classification in agentServices holding `donotreply@notification.gb.webexpenses.com`.
  - Three handlers in generalHandler: `jacob` (forward, then trash), `spam` (trash; exists) and `recruiting` (trash).
  - mailRouter routes for `jacob` and `recruiting`.
  - Tests and documentation.
- **Out of scope:**
  - Smarter recruiting handling (LLM assessment of the job). That's the "Shared LLM library" to-do.
  - Forwarding attachments. Handlers receive attachment metadata only (see `send-email.md`, S9, and the to-do "Attachment content for forwarding").
  - Retrying failed emails in mailRouter (existing to-do).

## Requirements

### H1. "Delete" means move to trash

Every handler that deletes mail moves it to the provider's trash (Gmail Trash, Outlook Deleted Items), as the spam handler already does. A mistake can be undone for 30 days, after which the provider empties the trash.

### H2. Common rules for all handlers

- Each handler is `POST /email/{classification}` and takes the email JSON that mailRouter posts.
- The email's `id` and `mailbox` are required. Without them the handler returns 400 and does nothing.
- The handler acts on the mailbox the email came from (`service` and `mailbox` in the email).
- Success is 200 with `{ "emailId": ..., "action": ... }`. A failure is ProblemDetails whose status is the provider's error code (500 when it has none) and whose `detail` explains it. mailRouter logs both.

### H3. `jacob`: forward, then trash

Someone named Jacob signed up for a service with my address. His mail should go to him.

- **Classification:** `jacob` in agentServices, containing `donotreply@notification.gb.webexpenses.com`. More addresses (or a domain file) can be added later without code changes.
  - Not added to mailRouter's LLM classification list. Only listed senders are routed here; the LLM should never guess "this is Jacob's".
- **Forward address:** the `Handlers:Jacob:ForwardTo` setting, `jakewatki@gmail.com`.
- **The forward**, sent from the mailbox the email arrived in:
  - To: the forward address.
  - Subject: `Fwd: {original subject}`. If the subject already starts with `Fwd:` (any case) it isn't prefixed again.
  - Body: a forwarded-message header (From, Date, Subject, To of the original) above the original body.
  - Format: HTML if the original body looks like HTML (contains an HTML tag), otherwise plain text. The header is written in the same format, with the original's values HTML-encoded when the body is HTML.
  - If the original had attachments, the header lists their names as not included. They can't be forwarded (out of scope).
- **Order:** send first. Trash the original **only if the send succeeded.**
  - Send fails: nothing is trashed, the error is returned. The email stays in the inbox.
  - Send succeeds but trash fails: the error is returned with a detail saying the forward was sent. The email stays in the inbox. mailRouter doesn't retry, so it won't be sent twice.
- **Response:** `{ "emailId": ..., "action": "forwarded and trashed", "forwardedTo": ... }`.
- If `ForwardTo` isn't set, the handler returns 500 and does nothing.

### H4. `spam`: trash

Already built. No change other than sharing code with `recruiting`.

### H5. `recruiting`: trash

Moves the email to the trash, exactly like spam. Response action: `"trashed"`. This handler will grow later (see Out of scope).

**Risk, accepted:** `recruiting` is one of the LLM's classifications, and mailRouter saves the LLM's answer for that sender. A recruiter I'm actually talking to could be classified as recruiting and be trashed from then on. The trash makes this recoverable, and the sender can be moved to another classification.

### H6. mailRouter routes

Add to `mailRouter/appsettings.json`:
- `jacob` → `http://fairladyz.local:3003/email/jacob`
- `recruiting` → `http://fairladyz.local:3003/email/recruiting`

`spam` already routes to generalHandler. Today `recruiting` falls through to `default`.

### H7. Deployment

generalHandler is deployed to fairladyz by `deploy/release.sh`, together with EmailServices.Api. The script requires a committed tree. Until it runs, none of these routes answer; mailRouter logs the failure and the email stays in the mailbox.

## Testing

- **Offline** (`tests/generalHandler.Tests`, mailbox operations mocked):
  - jacob: sends the expected forward (recipient, subject, header, format) from the right mailbox, then trashes; no trash when the send fails; error with "forward was sent" when the trash fails; no `Fwd: Fwd:`; HTML and plain-text bodies; attachment names listed; 400 without id or mailbox; 500 without a forward address.
  - recruiting: trashes; 400 without id or mailbox; provider errors mapped.
- **Live**, run by hand against `jake.watkins@gmail.com`, with generalHandler running locally:
  - Send a test email into the inbox, post it to `/email/jacob` with `ForwardTo` set to `jake.watkins+test@gmail.com`. The forward arrives and the original is in the trash.
  - Send another, post it to `/email/recruiting`. The original is in the trash.

## Acceptance criteria

1. The solution builds and offline tests pass.
2. agentServices returns `jacob` for `donotreply@notification.gb.webexpenses.com`.
3. The live tests above pass.
4. mailRouter routes `jacob` and `recruiting` to generalHandler.
5. After deployment (H7), `fairladyz.local:3003/health` answers.

## Status (2026-12-21)

- Criteria 1–4 met. Offline suite: 213 passed. agentServices returns `jacob` for the address.
- Live test: a test HTML email forwarded (subject, header inside `<body>` and body correct) and trashed; a plain email trashed by `recruiting`. The test forward was trashed afterwards.
- Criterion 5 waits for deployment.
- Found: `GET /api/v1/emails` in EmailServices.Api returns an empty `mailbox`. emailAgent sets it on the files mailRouter reads, so routing is unaffected, but anything feeding handlers from the API must fill it in.

## Decisions (2026-12-21)

Made by Claude while driving this unit of work; review them.

1. **Delete = trash** (H1), matching the existing spam handler.
2. **Lowercase `jacob`**: agentServices lowercases names anyway.
3. **`jacob` is sender-list only**, not an LLM classification.
4. **Forward address is configuration**, not code.
5. **Forward from the mailbox the email arrived in.**
6. **Deployment waits for review**: it needs a commit and also redeploys EmailServices.Api.
