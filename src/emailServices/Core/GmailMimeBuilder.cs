using EmailAgent.Entities;
using MimeKit;

namespace EmailAgent.Core;

/// <summary>
/// Builds the RFC 2822 message that Gmail's send API takes. Expects a request that passed <see cref="SendEmailValidator"/>.
/// </summary>
public static class GmailMimeBuilder
{
    public static MimeMessage Build(SendEmailRequest request, string fromAddress)
    {
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(fromAddress));
        AddAddresses(message.To, request.To);
        AddAddresses(message.Cc, request.CC);
        AddAddresses(message.Bcc, request.BCC);
        message.Subject = request.Subject ?? string.Empty;

        var body = new BodyBuilder();
        if (request.IsHtml)
            body.HtmlBody = request.Body ?? string.Empty;
        else
            body.TextBody = request.Body ?? string.Empty;

        foreach (var attachment in request.Attachments ?? new())
        {
            var type = string.IsNullOrWhiteSpace(attachment.Type) ? "application/octet-stream" : attachment.Type;
            body.Attachments.Add(attachment.Name, Convert.FromBase64String(attachment.Content!), ContentType.Parse(type));
        }

        message.Body = body.ToMessageBody();
        return message;
    }

    private static void AddAddresses(InternetAddressList list, List<string>? addresses)
    {
        foreach (var address in addresses ?? new())
            list.Add(MailboxAddress.Parse(address));
    }
}
