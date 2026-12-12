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
