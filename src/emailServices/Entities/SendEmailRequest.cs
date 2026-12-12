using System.Text.Json.Serialization;

namespace EmailAgent.Entities;

/// <summary>
/// An email to send. The sender is always the mailbox the service was created for.
/// Replies and forwards are ordinary sends built by the caller.
/// </summary>
public class SendEmailRequest
{
    [JsonPropertyName("to")]
    public List<string> To { get; set; } = new();

    [JsonPropertyName("cc")]
    public List<string> CC { get; set; } = new();

    [JsonPropertyName("bcc")]
    public List<string> BCC { get; set; } = new();

    [JsonPropertyName("subject")]
    public string Subject { get; set; } = string.Empty;

    /// <summary>Sent as-is: text/html when <see cref="IsHtml"/> is true, otherwise text/plain.</summary>
    [JsonPropertyName("body")]
    public string Body { get; set; } = string.Empty;

    [JsonPropertyName("isHtml")]
    public bool IsHtml { get; set; }

    /// <summary>
    /// Name and base64 Content are required; Type defaults to application/octet-stream.
    /// Size is ignored: the size limit is checked against the decoded Content.
    /// </summary>
    [JsonPropertyName("attachments")]
    public List<EmailAttachment> Attachments { get; set; } = new();
}
