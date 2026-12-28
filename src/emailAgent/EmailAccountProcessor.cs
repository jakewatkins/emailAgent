

using EmailAgent.Core;
using EmailAgent.Entities;
using EmailAgent.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;

namespace EmailAgent;

class EmailAccountProcessor
{
    enum EmailService
    {
        Outlook,
        Gmail,
        Owa
    }

    private readonly IConfiguration _configuration;
    private readonly KeyVaultService _keyVaultService;
    private readonly ILogger<EmailAccountProcessor> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly int _retrievalCount; // Most emails to retrieve per account in one run

    public EmailAccountProcessor(IConfiguration configuration, KeyVaultService keyVaultService, ILoggerFactory loggerFactory)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _keyVaultService = keyVaultService ?? throw new ArgumentNullException(nameof(keyVaultService));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
        _logger = _loggerFactory.CreateLogger<EmailAccountProcessor>();
        _retrievalCount = _configuration.GetValue("RetrievalCount", 1000);
    }

    private async Task<List<Email>> GetOutlookEmails(EmailAccount account)
    {
        _logger.LogInformation("Retrieving emails for Outlook account: {Mailbox}", account.Mailbox);

        try
        {
            // Create AgentConfiguration and OutlookService with Key Vault support
            var agentConfiguration = new AgentConfiguration(_configuration);
            var outlookService = new OutlookService(agentConfiguration, _keyVaultService, _logger, account.Mailbox);

            var emailRequest = new GetEmailRequest
            {
                StartIndex = 0,
                Folder = new EmailFolder("Inbox", FolderType.Inbox, EmailAgent.Entities.EmailService.Outlook)
            };

            var resultEmails = new List<Email>();
            var moreEmails = true;

            while (moreEmails && resultEmails.Count < _retrievalCount)
            {
                emailRequest.NumberOfEmails = Math.Min(_retrievalCount - resultEmails.Count, 500);
                var fetchedEmails = await outlookService.GetEmail(emailRequest);
                if (fetchedEmails.Count == 0)
                {
                    moreEmails = false;
                }
                else
                {
                    resultEmails.AddRange(fetchedEmails.Emails);
                    emailRequest.StartIndex += fetchedEmails.Count;
                }
            }

            return resultEmails;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve Outlook emails for account: {Mailbox}", account.Mailbox);
            throw;
        }
    }

    private async Task<List<Email>> GetGMailEmails(EmailAccount account)
    {
        _logger.LogInformation("Retrieving emails for Gmail account: {Mailbox}", account.Mailbox);

        try
        {
            var gmailLogger = _loggerFactory.CreateLogger<GmailService>();
            var gmailService = new GmailService(_configuration, _keyVaultService, gmailLogger, account.Mailbox);

            var request = new GetEmailRequest
            {
                StartIndex = 0,
                NumberOfEmails = _retrievalCount
            };

            // GetEmail follows Gmail's pages itself
            var response = await gmailService.GetEmail(request);
            return response.Emails;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve Gmail emails for account: {Mailbox}", account.Mailbox);
            throw;
        }
    }
    private EmailService GetEmailService(string accountType)
    {
        switch (accountType.ToUpper())
        {
            case "OUTLOOK":
                return EmailService.Outlook;
            case "GMAIL":
                return EmailService.Gmail;
            case "OWA":
                return EmailService.Owa;
            default:
                throw new ArgumentOutOfRangeException(nameof(accountType));
        }
    }

    public async Task<List<Email>> GetEmails(EmailAccount account)
    {
        if (true == account.Enabled)
        {
            switch (GetEmailService(account.Type))
            {
                case EmailService.Outlook:
                    _logger.LogInformation($"processing outlook account {account.Mailbox}");
                    var email = await GetOutlookEmails(account);
                    return email;
                case EmailService.Gmail:
                    _logger.LogInformation($"processing gmail account {account.Mailbox}");
                    return await GetGMailEmails(account);
                case EmailService.Owa:
                    _logger.LogInformation($"processing Owa account {account.Mailbox}");
                    return new List<Email>();
            }
        }
        return null;
    }
}
