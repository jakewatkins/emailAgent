using EmailAgent.Entities;
using Microsoft.Graph.Models;
using MimeKit;

namespace EmailAgent.Core;

/// <summary>
/// Builds the Graph message that Outlook's sendMail takes. Expects a request that passed <see cref="SendEmailValidator"/>.
/// </summary>
public static class GraphMessageBuilder
{
    public static Message Build(SendEmailRequest request) => new()
    {
        ToRecipients = Recipients(request.To),
        CcRecipients = Recipients(request.CC),
        BccRecipients = Recipients(request.BCC),
        Subject = request.Subject ?? string.Empty,
        Body = new ItemBody
        {
            ContentType = request.IsHtml ? BodyType.Html : BodyType.Text,
            Content = request.Body ?? string.Empty
        },
        Attachments = (request.Attachments ?? new()).Select(a => (Attachment)new FileAttachment
        {
            OdataType = "#microsoft.graph.fileAttachment",
            Name = a.Name,
            ContentType = string.IsNullOrWhiteSpace(a.Type) ? "application/octet-stream" : a.Type,
            ContentBytes = Convert.FromBase64String(a.Content!)
        }).ToList()
    };

    private static List<Recipient> Recipients(List<string>? addresses) =>
        (addresses ?? new()).Select(value =>
        {
            var parsed = MailboxAddress.Parse(value);
            return new Recipient
            {
                EmailAddress = new EmailAddress
                {
                    Address = parsed.Address,
                    Name = string.IsNullOrEmpty(parsed.Name) ? null : parsed.Name
                }
            };
        }).ToList();
}
