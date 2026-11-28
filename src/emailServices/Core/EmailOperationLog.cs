using EmailAgent.Entities;
using Microsoft.Extensions.Logging;

namespace EmailAgent.Core;

/// <summary>
/// Logs a failed email operation once, at the provider layer, with consistent structured properties.
/// Expected failures (4xx codes) log at Warning; internal and provider errors (5xx) log at Error.
/// </summary>
public static class EmailOperationLog
{
    public static void Failure(ILogger logger, string operation, EmailService service, string? emailId,
        string userEmail, EmailOperationResult result, Exception? exception = null)
    {
        var level = result.ErrorCode >= 500 ? LogLevel.Error : LogLevel.Warning;

        logger.Log(level, exception,
            "{Operation} failed for {Service} email {EmailId} ({UserEmail}): {ErrorCode} {ErrorMessage}",
            operation, service, emailId, userEmail, result.ErrorCode, result.ErrorMessage);
    }

    /// <summary>Same as <see cref="Failure"/>, for operations that target a folder rather than an email.</summary>
    public static void FolderFailure(ILogger logger, string operation, EmailService service, string? folderName,
        string userEmail, EmailOperationResult result, Exception? exception = null)
    {
        var level = result.ErrorCode >= 500 ? LogLevel.Error : LogLevel.Warning;

        logger.Log(level, exception,
            "{Operation} failed for {Service} folder {FolderName} ({UserEmail}): {ErrorCode} {ErrorMessage}",
            operation, service, folderName, userEmail, result.ErrorCode, result.ErrorMessage);
    }
}
