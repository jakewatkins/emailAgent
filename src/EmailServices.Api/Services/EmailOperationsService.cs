using EmailAgent.Core;
using EmailAgent.Entities;
using EmailAgent.Services;
using EmailServices.Api.Services;
using Microsoft.Extensions.Logging;

namespace EmailServices.Api.Services;

public class EmailOperationsService : IEmailOperationsService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<EmailOperationsService> _logger;
    private readonly ILoggerFactory _loggerFactory;

    public EmailOperationsService(
        IConfiguration configuration,
        ILogger<EmailOperationsService> logger,
        ILoggerFactory loggerFactory)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _loggerFactory = loggerFactory ?? throw new ArgumentNullException(nameof(loggerFactory));
    }

    public async Task<GetEmailResponse> GetEmailsAsync(string service, string userEmail, int count = 10)
    {
        try
        {
            _logger.LogInformation("Retrieving {Count} emails from {Service} for user {UserEmail}", count, service, userEmail);

            if (!Enum.TryParse<EmailService>(service, true, out var emailService))
            {
                _logger.LogError("Invalid email service specified: {Service}", service);
                throw new ArgumentException($"Invalid email service: {service}", nameof(service));
            }

            var request = new GetEmailRequest(0, count);

            return emailService switch
            {
                EmailService.Gmail => await GetGmailEmailsAsync(request, userEmail),
                EmailService.Outlook => await GetOutlookEmailsAsync(request, userEmail),
                _ => throw new NotSupportedException($"Email service {emailService} is not supported for retrieval")
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving emails from {Service} for user {UserEmail}", service, userEmail);
            throw;
        }
    }

    public async Task<EmailOperationResult> DeleteEmailAsync(string emailId, string service, string userEmail)
    {
        _logger.LogInformation("Attempting to delete email {EmailId} from {Service} for user {UserEmail}",
            emailId, service, userEmail);

        if (!TryParseService(service, "Delete", userEmail, out var emailService, out var invalid))
            return invalid;

        var email = new Email { Id = emailId, Service = emailService };

        var result = await RunWithProviderAsync(emailService, userEmail, $"{emailService} could not delete email {emailId}",
            gmail => gmail.DeleteEmail(email),
            outlook => outlook.DeleteEmail(email),
            setupFailure => setupFailure);

        LogOutcome("Delete", emailService, emailId, userEmail, result);
        return result;
    }

    public async Task<EmailOperationResult> MoveEmailAsync(string emailId, string service, string userEmail, string destinationFolder)
    {
        _logger.LogInformation("Attempting to move email {EmailId} from {Service} to folder {Folder} for user {UserEmail}",
            emailId, service, destinationFolder, userEmail);

        if (!TryParseService(service, "Move", userEmail, out var emailService, out var invalid))
            return invalid;

        var result = await RunWithProviderAsync(emailService, userEmail,
            $"{emailService} could not move email {emailId} to folder '{destinationFolder}'",
            gmail => gmail.MoveEmailToFolder(emailId, destinationFolder),
            outlook => outlook.MoveEmailToFolder(emailId, destinationFolder),
            setupFailure => setupFailure);

        LogOutcome("Move", emailService, emailId, userEmail, result);
        return result;
    }

    public async Task<CreateFolderResponse> CreateFolderAsync(string service, string userEmail, string folderName)
    {
        _logger.LogInformation("Creating folder {FolderName} in {Service} for user {UserEmail}", folderName, service, userEmail);

        if (!TryParseService(service, "CreateFolder", userEmail, out var emailService, out var invalid))
            return FolderFailure(invalid, folderName, default);

        var response = await RunWithProviderAsync(emailService, userEmail, $"{emailService} could not create folder '{folderName}'",
            gmail => gmail.CreateFolder(folderName),
            outlook => outlook.CreateFolder(folderName),
            setupFailure => FolderFailure(setupFailure, folderName, emailService));

        _logger.LogInformation("CreateFolder {FolderName} in {Service} for {UserEmail}: {Outcome} {ErrorCode}",
            folderName, emailService, userEmail, response.Success ? "succeeded" : "failed", response.ErrorCode);
        return response;
    }

    public async Task<SendEmailResult> SendEmailAsync(string service, string userEmail, SendEmailRequest request)
    {
        _logger.LogInformation("Attempting to send email from {Service} for user {UserEmail}", service, userEmail);

        if (!TryParseService(service, "Send", userEmail, out var emailService, out var invalid))
            return SendEmailResult.Fail(emailService, invalid.ErrorCode, invalid.ErrorMessage);

        var result = await RunWithProviderAsync(emailService, userEmail, $"{emailService} could not send email",
            gmail => gmail.SendEmail(request),
            outlook => outlook.SendEmail(request),
            setupFailure => SendEmailResult.Fail(emailService, setupFailure.ErrorCode, setupFailure.ErrorMessage));

        _logger.LogInformation("Send from {Service} for {UserEmail}: {Outcome} {ErrorCode} {MessageId}",
            emailService, userEmail, result.Success ? "succeeded" : "failed", result.ErrorCode, result.MessageId);
        return result;
    }

    /// <summary>
    /// Only Gmail and Outlook are routed. An unknown or unsupported service is an InvalidRequest; it is logged
    /// here because no provider is involved.
    /// </summary>
    private bool TryParseService(string service, string operation, string userEmail,
        out EmailService emailService, out EmailOperationResult failure)
    {
        if (!Enum.TryParse(service, true, out emailService))
            failure = EmailOperationResult.Fail(EmailOperationErrorCodes.InvalidRequest, $"Invalid email service: {service}");
        else if (emailService is not (EmailService.Gmail or EmailService.Outlook))
            failure = EmailOperationResult.Fail(EmailOperationErrorCodes.InvalidRequest,
                $"Email service {emailService} is not supported for {operation}");
        else
        {
            failure = EmailOperationResult.Ok();
            return true;
        }

        _logger.LogWarning("{Operation} rejected for service {Service} ({UserEmail}): {ErrorCode} {ErrorMessage}",
            operation, service, userEmail, failure.ErrorCode, failure.ErrorMessage);
        return false;
    }

    /// <summary>
    /// Creates the provider and runs the operation. Provider methods return results rather than throwing, so an
    /// exception here means the provider could not be created (e.g. Key Vault or configuration failure). That is
    /// mapped to a result and logged once, here.
    /// </summary>
    private async Task<T> RunWithProviderAsync<T>(EmailService emailService, string userEmail, string context,
        Func<GmailService, Task<T>> gmailOperation,
        Func<OutlookService, Task<T>> outlookOperation,
        Func<EmailOperationResult, T> onSetupFailure)
    {
        try
        {
            if (emailService == EmailService.Gmail)
            {
                using var gmailService = CreateGmailService(userEmail);
                return await gmailOperation(gmailService);
            }

            using var outlookService = CreateOutlookService(userEmail);
            return await outlookOperation(outlookService);
        }
        catch (Exception ex)
        {
            var failure = EmailOperationErrorMapper.FromException(ex, context);
            _logger.LogError(ex, "Could not set up {Service} for {UserEmail}: {ErrorCode} {ErrorMessage}",
                emailService, userEmail, failure.ErrorCode, failure.ErrorMessage);
            return onSetupFailure(failure);
        }
    }

    private void LogOutcome(string operation, EmailService emailService, string emailId, string userEmail, EmailOperationResult result)
    {
        _logger.LogInformation("{Operation} of email {EmailId} in {Service} for {UserEmail}: {Outcome} {ErrorCode}",
            operation, emailId, emailService, userEmail, result.Success ? "succeeded" : "failed", result.ErrorCode);
    }

    private static CreateFolderResponse FolderFailure(EmailOperationResult failure, string folderName, EmailService service) => new()
    {
        Success = false,
        ErrorCode = failure.ErrorCode,
        Message = failure.ErrorMessage,
        FolderName = folderName ?? string.Empty,
        Service = service
    };

    private GmailService CreateGmailService(string userEmail)
    {
        var keyVaultService = new KeyVaultService(_configuration, _loggerFactory.CreateLogger<KeyVaultService>());
        return new GmailService(_configuration, keyVaultService, _loggerFactory.CreateLogger<GmailService>(), userEmail);
    }

    private OutlookService CreateOutlookService(string userEmail)
    {
        var agentConfig = new AgentConfiguration(_configuration);
        var keyVaultService = new KeyVaultService(_configuration, _loggerFactory.CreateLogger<KeyVaultService>());
        return new OutlookService(agentConfig, keyVaultService, _loggerFactory.CreateLogger<OutlookService>(), userEmail);
    }

    private async Task<GetEmailResponse> GetGmailEmailsAsync(GetEmailRequest request, string userEmail)
    {
        var keyVaultLogger = _loggerFactory.CreateLogger<KeyVaultService>();
        var keyVaultService = new KeyVaultService(_configuration, keyVaultLogger);

        var gmailLogger = _loggerFactory.CreateLogger<GmailService>();
        using var gmailService = new GmailService(_configuration, keyVaultService, gmailLogger, userEmail);

        return await gmailService.GetEmail(request);
    }

    private async Task<GetEmailResponse> GetOutlookEmailsAsync(GetEmailRequest request, string userEmail)
    {
        var agentConfig = new AgentConfiguration(_configuration);
        var keyVaultLogger = _loggerFactory.CreateLogger<KeyVaultService>();
        var keyVaultService = new KeyVaultService(_configuration, keyVaultLogger);

        var outlookLogger = _loggerFactory.CreateLogger<OutlookService>();
        using var outlookService = new OutlookService(agentConfig, keyVaultService, outlookLogger, userEmail);

        return await outlookService.GetEmail(request);
    }
}
