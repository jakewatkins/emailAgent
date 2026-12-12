using EmailAgent.Entities;
using MimeKit;

namespace EmailAgent.Core;

/// <summary>
/// Checks a <see cref="SendEmailRequest"/> before it reaches a provider, so nothing is sent when it is invalid.
/// </summary>
public static class SendEmailValidator
{
    /// <summary>Gmail's limit for sending; the message goes through the upload endpoint, which takes up to 35 MB encoded.</summary>
    public const long GmailMaxAttachmentBytes = 25L * 1024 * 1024;

    /// <summary>Graph's sendMail request is limited to 4 MB, and base64 adds about a third.</summary>
    public const long OutlookMaxAttachmentBytes = 3L * 1024 * 1024;

    /// <summary>
    /// Returns null when the request is valid, otherwise a message saying what is wrong.
    /// </summary>
    /// <param name="maxAttachmentBytes">Limit on the total decoded size of all attachments.</param>
    public static string? Validate(SendEmailRequest request, long maxAttachmentBytes)
    {
        ArgumentNullException.ThrowIfNull(request);

        var recipients = (request.To ?? new()).Concat(request.CC ?? new()).Concat(request.BCC ?? new()).ToList();
        if (recipients.Count == 0)
            return "at least one recipient (to, cc or bcc) is required";

        foreach (var address in recipients)
        {
            if (!IsValidAddress(address))
                return $"'{address}' is not a valid email address";
        }

        if (string.IsNullOrWhiteSpace(request.Subject) && string.IsNullOrWhiteSpace(request.Body))
            return "a subject or body is required";

        long totalBytes = 0;
        foreach (var attachment in request.Attachments ?? new())
        {
            if (string.IsNullOrWhiteSpace(attachment.Name))
                return "every attachment needs a name";
            if (string.IsNullOrEmpty(attachment.Content))
                return $"attachment '{attachment.Name}' has no content";
            if (!string.IsNullOrWhiteSpace(attachment.Type) && !ContentType.TryParse(attachment.Type, out _))
                return $"attachment '{attachment.Name}' has an invalid content type '{attachment.Type}'";

            var buffer = new byte[attachment.Content.Length];
            if (!Convert.TryFromBase64String(attachment.Content, buffer, out var bytes))
                return $"attachment '{attachment.Name}' content is not valid base64";

            totalBytes += bytes;
        }

        if (totalBytes > maxAttachmentBytes)
            return $"attachments total {totalBytes} bytes, over the {maxAttachmentBytes} byte limit";

        return null;
    }

    public static int RecipientCount(SendEmailRequest request) =>
        (request.To?.Count ?? 0) + (request.CC?.Count ?? 0) + (request.BCC?.Count ?? 0);

    /// <summary>Total decoded size of the attachments of a valid request, without decoding them.</summary>
    public static long AttachmentBytes(SendEmailRequest request) =>
        (request.Attachments ?? new()).Sum(a => a.Content!.Length / 4 * 3L - a.Content.Reverse().TakeWhile(c => c == '=').Count());

    /// <summary>
    /// Parses "a@b.com" or "Name &lt;a@b.com&gt;". MimeKit accepts a bare local part, so a domain is also required.
    /// </summary>
    private static bool IsValidAddress(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !MailboxAddress.TryParse(value, out var parsed))
            return false;

        var at = parsed.Address.LastIndexOf('@');
        return at > 0 && at < parsed.Address.Length - 1;
    }
}
