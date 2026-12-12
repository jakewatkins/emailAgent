using EmailAgent.Core;
using EmailAgent.Entities;
using EmailAgent.Services;

namespace GeneralHandler.Services;

/// <summary>
/// Performs mailbox actions by calling emailServices directly.
/// </summary>
public class MailboxOperations : IMailboxOperations
{
    private readonly IConfiguration _configuration;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<MailboxOperations> _logger;

    public MailboxOperations(IConfiguration configuration, ILoggerFactory loggerFactory, ILogger<MailboxOperations> logger)
    {
        _configuration = configuration;
        _loggerFactory = loggerFactory;
        _logger = logger;
    }

    public async Task<EmailOperationResult> TrashAsync(EmailService service, string mailbox, string emailId)
    {
        try
        {
            var keyVaultService = new KeyVaultService(_configuration, _loggerFactory.CreateLogger<KeyVaultService>());

            switch (service)
            {
                case EmailService.Gmail:
                {
                    using var gmail = new GmailService(_configuration, keyVaultService,
                        _loggerFactory.CreateLogger<GmailService>(), mailbox);
                    return await gmail.TrashEmail(emailId);
                }
                case EmailService.Outlook:
                {
                    // Graph's delete moves the message to Deleted Items rather than purging it
                    using var outlook = new OutlookService(new AgentConfiguration(_configuration), keyVaultService,
                        _loggerFactory.CreateLogger<OutlookService>(), mailbox);
                    return await outlook.DeleteEmail(new Email { Id = emailId, Service = EmailService.Outlook });
                }
                default:
                    return EmailOperationResult.Fail(EmailOperationErrorCodes.InvalidRequest,
                        $"Email service {service} is not supported");
            }
        }
        catch (Exception ex)
        {
            // Provider methods return results rather than throwing, so this is a setup failure (Key Vault, config, ...)
            var failure = EmailOperationErrorMapper.FromException(ex, $"Could not set up {service} for {mailbox}");
            _logger.LogError(ex, "Could not set up {Service} for {Mailbox}: {ErrorCode} {ErrorMessage}",
                service, mailbox, failure.ErrorCode, failure.ErrorMessage);
            return failure;
        }
    }
}
