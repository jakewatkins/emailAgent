namespace EmailAgent.Entities;

/// <summary>
/// Outcome of sending an email. Success means the provider accepted the message; bounces are not detected.
/// </summary>
public class SendEmailResult : EmailOperationResult
{
    public EmailService Service { get; set; }

    /// <summary>The provider's id for the sent message. Always null for Outlook: Graph's sendMail returns no id.</summary>
    public string? MessageId { get; set; }

    /// <summary>UTC time the provider accepted the message; null on failure.</summary>
    public DateTime? SentAt { get; set; }

    public static SendEmailResult Ok(EmailService service, string? messageId) =>
        new() { Success = true, Service = service, MessageId = messageId, SentAt = DateTime.UtcNow };

    public static SendEmailResult Fail(EmailService service, int errorCode, string errorMessage) =>
        new() { Success = false, Service = service, ErrorCode = errorCode, ErrorMessage = errorMessage };
}
