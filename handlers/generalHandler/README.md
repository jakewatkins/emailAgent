# generalHandler

Email handlers for mailRouter. mailRouter posts each email's JSON to the route for its classification (`src/mailRouter/appsettings.json`), and the handler acts on the mailbox the email came from, calling the emailServices library directly.

Runs on `fairladyz.local:3003` (`localhost:3003` with `dotnet run`). Deployed by `deploy/release.sh`.

## Handlers

| Endpoint | Classification | Action |
|---|---|---|
| `POST /email/spam` | `spam` | Move to trash |
| `POST /email/recruiting` | `recruiting` | Move to trash (for now) |
| `POST /email/jacob` | `jacob` | Forward to `Handlers:Jacob:ForwardTo`, then move to trash |
| `POST /email/default` | `bills`, `personal`, `other`, and anything without a route (`news`, `shopping`, ...) | Log the classification, mailbox, sender and subject; the email stays where it is |

- "Delete" always means the provider's trash (Gmail Trash, Outlook Deleted Items), so mistakes can be recovered for 30 days.
- The email's `id` and `mailbox` are required (except by `default`, which only logs); without them the handler returns 400 and does nothing.
- Success is 200 with `{ "emailId", "action" }`. Failures are ProblemDetails whose status is the provider's error code (500 if none), with an explanatory `detail`.

### jacob

Mail for someone who signed up for things with my address. Senders are listed in agentServices' `jacob` classification; it isn't an LLM classification.

- The forward is sent from the mailbox the email arrived in, with subject `Fwd: ...` and a forwarded-message header above the original body. HTML bodies are forwarded as HTML, others as plain text.
- Attachments can't be forwarded (handlers receive metadata only); the header lists their names as not included.
- The original is trashed only after the forward is sent. If trashing fails, the response says the forward was sent.

## Settings

| Setting | Purpose |
|---|---|
| `Handlers:Jacob:ForwardTo` | Where `jacob` mail is forwarded |
| `keyvaultName` | Key Vault holding mailbox tokens (from `.env` in Docker) |

## Spec

[requirements/first-handlers.md](../../requirements/first-handlers.md)
