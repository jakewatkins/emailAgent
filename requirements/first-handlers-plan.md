# First Handlers: Plan

Spec: [first-handlers.md](first-handlers.md).

1. **Mailbox operations can send.** Add `SendAsync(service, mailbox, SendEmailRequest)` to `IMailboxOperations` and `MailboxOperations`, creating the Gmail/Outlook service the same way `TrashAsync` does.
   → verify: builds.
2. **Forward builder.** A static `ForwardBuilder.Build(Email, forwardTo)` in generalHandler that returns the `SendEmailRequest` (H3). Pure, so it's tested without a mailbox.
   → verify: unit tests for subject, header, HTML/plain detection, encoding, attachment names.
3. **Handlers.** In `Program.cs`, share the spam endpoint's validation and trash code; add `/email/recruiting` (trash) and `/email/jacob` (send, then trash). Add `Handlers:Jacob:ForwardTo` to `appsettings.json`.
   → verify: endpoint tests (H3–H5), existing spam tests unchanged and passing.
4. **Classification.** `addClassification?classification=jacob`, then `addToClassification` with the address, on the live agentServices.
   → verify: `classify?value=donotreply@notification.gb.webexpenses.com` returns `jacob`.
5. **mailRouter routes** for `jacob` and `recruiting` (H6).
   → verify: mailRouter tests pass.
6. **Docs.** README for generalHandler's endpoints and settings; update the to-do list if anything changes.
7. **Live test.** Run EmailServices.Api and generalHandler locally. Send two test emails to the Gmail inbox, find their ids, post them to `/email/jacob` (forward to `+test`) and `/email/recruiting`.
   → verify: forward received, both originals in Trash.
8. **Stop for review.** Committing and `deploy/release.sh` are left to Jake (H7).
