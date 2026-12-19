# TODO

## batch mode
email service needs to be updated so that it saves the token and renews it so I don't have to login each time the agent runs.

## emailProcessor
After emails are classified we need to process them.  There are several issues I need to handle:
- is this a known sender?
    - for instance the bank, amazon, utilities, etc. are all known senders who should be handled
    - many of these will just need a process to handle
- category
    - there will be a configuration file that contains information for how to process each category
        - category
        - URL
    - Workflows will be created in N8N that will process the emails
        - the processor will post the entire email to the workflow
        - the same workflow can be used by multiple categories
        - need a way to delete or move emails
            - need both
            - spam stuff gets deleted
            - things that might be useful should be moved to an archive

## mailRouter
### Archiving files that contain failed emails (future enhancement)
Today a file is archived after all its emails are processed, even if some emails failed (no route, downstream non-2xx, HTTP error). Failed emails are effectively lost. Change to:
- Log a warning that the file is being archived with failures (include the count and the failed email ids).
- Write the failed emails to a new email file so the next run retries them.

## Local mailbox for Mac Mail (future)
Some emails need to stay visible after the agent processes them, for instance mail from friends and family. Put those in a local mailbox that the Mac's Mail app can show.

Approach: local IMAP server
- Run Dovecot in Docker alongside the other services, with its storage on a mounted volume. Add it to Mail once as an account.
- Write a separate library that uploads messages to the IMAP server with MailKit (IMAP APPEND), so Mail shows them as they arrive.
- Don't write into `~/Library/Mail` directly. Mail keeps its own index of those files, so it wouldn't see new ones without a rebuild and could be corrupted, and it needs Full Disk Access. AppleScript can't create incoming messages either.

Open questions:
- Who calls the library: mailRouter (as a route target, e.g. a "personal" classification), mailboxCleaner (save before deleting), or both?
- Folders: one per classification, or a single folder?
- How to decide which mail to keep (a list of known friends and family senders, the LLM classification, or both)?
- `EmailMessage` has no original headers and attachments are metadata only. Messages would be rebuilt with MimeKit and attachments lost, unless the email service is changed to pass along the raw message.

## Shared LLM library (future)
Some email handlers need an LLM to decide how to handle an email. For example, for recruiter email: is the job remote, and does it match my skills? Use the LLM for these decisions instead of switch statements. Put the code in a separate library that other projects can use too. Handlers built in n8n don't need it, since n8n can call LLMs itself.

Approach:
- Build on Microsoft.Extensions.AI (`IChatClient`) pointed at the OpenAI-compatible oMLX server (`http://lanevo.local:9080/v1`), instead of a hand-written HTTP client. The library holds settings (URL, model), a DI registration helper, and helpers for asking questions.
- Return answers in a fixed JSON shape: the handler defines a type (e.g. `record RecruiterAssessment(bool IsRemote, int SkillMatch, string Reason)`) and gets an object back with `GetResponseAsync<T>`. Check whether oMLX honors the JSON format option. If not, put the format in the prompt, parse the reply, and retry once.
- Keep it general: nothing email-specific in the library. HTML stripping and body trimming stay on the email side.
- Support passing extra context with a request, e.g. a skills/resume file kept in config for recruiter matching.
- Publish to `local-nuget-source` like `EmailAgent.emailServices`.

Failure handling:
- Handlers take the safe choice when the LLM fails or is unsure (e.g. keep the email so I can see it; see "Local mailbox for Mac Mail").
- Log each decision with the model's reason so prompts can be tuned.

First step: move mailRouter's `LlmClassifier` onto the library to prove it works before any handler depends on it.

## Attachment content for forwarding (future)
`GetEmail` in `GmailService` and `OutlookService` retrieves attachment metadata only (name, type, size), so `Content` is always null in the `Email` that handlers receive. A forwarding handler can't include the original attachments, and since the original is deleted after forwarding, they are lost. This was found while building send email (see `send-email.md`, S9).

Options to weigh:
- Download attachment content when reading, up to the existing `MaxAttachmentSize` setting. Simple, but every email gets bigger, including the ones in mailRouter's files and the archive.
- Add an operation that fetches one email's attachments by message id, and call it only from handlers that need them, before sending. Smaller emails, but needs the original to still be in the mailbox.

Related bug: the Gmail reader checks the MIME type before the filename, so an attachment of type `text/plain` is read as the plain-text body and not listed as an attachment.

Send limits still apply to whatever gets forwarded: 25 MB from Gmail, 3 MB from Outlook.

## Dynamic routes in mailRouter (future)
mailRouter's routes (classification → handler URL) are fixed in its appsettings, along with the list of classifications the LLM picks from. Handlers will soon create classifications at runtime through agentServices (see `agent-services-update.md`). That's the start of message convoys: a handler sets up a classification so that later, related emails are routed to it. mailRouter can't act on those new classifications yet, because nothing tells it which handler they go to.

Needed:
- A place to keep routes that can change at runtime, e.g. stored with the classification in agentServices, or a separate route store that handlers write to when they create a classification.
- mailRouter reads the routes and the classification list from there instead of appsettings, and picks up changes without a restart.
- What happens when a classification has no route: the `default` route, as today, or hold the email?
- Whether classifications that handlers create should also go into the LLM's list, or stay sender-list only.

## Domain maintenance in agentServices (future)
`matchDomain` reads domain files (`Data/domains/{classification}.txt`) that are edited by hand on fairladyz (see `list-service-by-domain.md`). Add endpoints to maintain them, so handlers and tools can do it too:
- Add a domain to a classification.
- List the domains in a classification.
- Remove a domain from a classification.

To decide: whether `deleteClassification` should also delete the classification's domain file. Today it leaves it in place.

## Remove OWA
The OWA mailbox was migrated to Gmail, so the OWA code is unused. Delete it rather than commenting it out, and clean up everything that depends on it. Static analysis also flags `OwaService` for accepting any server certificate (CA5359) and for using the obsolete `ServicePointManager` (SYSLIB0014). Its Exchange Web Services package causes NU1701 warnings, which fail the build when `CI=true`.

Remove or update:
- **`src/emailServices`:**
  - Delete `Services/OwaService.cs` and `Examples/OwaServiceExample.cs`.
  - Remove `OWA` from the `EmailService` enum, and the OWA cases in `Entities/EmailFolder.cs`.
  - Remove the three `Owa*` settings and their Key Vault reads in `Core/AgentConfiguration.cs`.
  - In `emailServices.csproj`, remove the Exchange Web Services package and the OWA mentions in the description and tags.
- **`src/emailAgent/EmailAccountProcessor.cs`:** remove the OWA enum value and cases.
- **`tools/emailProcessor/Models/ProcessedEmail.cs`:** remove the `owa` mapping.
- **`tools/owaAgent`:** delete the project and remove it from `src/emailAgent.sln`.
- **`src/EmailServices.Api`:** it has no OWA code, only a general "not supported" fallback. Once the enum value is gone, `service=OWA` is rejected as an unknown service. Check whether anything can still reach the fallback.
- **Tests:** update the OWA cases in `EmailOperationsServiceTests.cs` and remove the OWA tests in `tests/testEmailServices`.
- **Docs:** the root `README.md`, and the READMEs and `requirements.md` files in `src/emailServices` and `tests/testEmailServices`. Leave the finished specs in `requirements/` as history.

Watch for:
- **Saved data:** check that no saved email files or account settings still say `OWA` before removing the enum value, because they would stop loading.
- **Library version:** removing public types is a breaking change to `EmailAgent.emailServices`. Raise the version, publish to `local-nuget-source`, and update any project that uses the package instead of a project reference.
- **Key Vault:** delete the `owaServiceURI`, `owaPassword` and `owaEmailAddress` secrets last, after every deployed program has the new version. Older versions read them at startup and fail if one is missing.

Done when a search for `owa` finds nothing in the code, both solutions build, the offline tests pass, and the NU1701, SYSLIB0014 and CA5359 warnings from OWA are gone.
