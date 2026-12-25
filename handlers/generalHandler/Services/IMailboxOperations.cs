using EmailAgent.Entities;

namespace GeneralHandler.Services;

public interface IMailboxOperations
{
    /// <summary>
    /// Moves an email to the mailbox's trash: Gmail Trash, or Outlook Deleted Items.
    /// </summary>
    Task<EmailOperationResult> TrashAsync(EmailService service, string mailbox, string emailId);

    /// <summary>
    /// Sends an email from the mailbox. Success means the provider accepted it.
    /// </summary>
    Task<EmailOperationResult> SendAsync(EmailService service, string mailbox, SendEmailRequest request);
}
