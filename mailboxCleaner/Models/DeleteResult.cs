namespace MailboxCleaner.Models;

/// <summary>
/// Outcome of one delete request. ErrorCode is the API's HTTP status (null when no response was received,
/// e.g. a network failure); ErrorMessage is the API's ProblemDetails detail or the exception message.
/// </summary>
public record DeleteResult(bool Deleted, int? ErrorCode, string? ErrorMessage)
{
    public static DeleteResult Success { get; } = new(true, null, null);

    public static DeleteResult Failure(int? errorCode, string errorMessage) => new(false, errorCode, errorMessage);
}
