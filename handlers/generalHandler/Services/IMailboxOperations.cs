using EmailAgent.Entities;

namespace GeneralHandler.Services;

public interface IMailboxOperations
{
    /// <summary>
    /// Moves an email to the mailbox's trash: Gmail Trash, or Outlook Deleted Items.
    /// </summary>
    Task<EmailOperationResult> TrashAsync(EmailService service, string mailbox, string emailId);
}
