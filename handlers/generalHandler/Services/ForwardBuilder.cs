using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using EmailAgent.Entities;

namespace GeneralHandler.Services;

/// <summary>
/// Builds an inline forward of an email: a forwarded-message header above the original body.
/// Attachments can't be forwarded (handlers only get their metadata), so their names are listed instead.
/// </summary>
public static partial class ForwardBuilder
{
    // Email.Body doesn't say whether it's HTML, so look for common tags
    [GeneratedRegex(@"<(html|head|body|div|p|br|table|span|a|img)[\s/>]", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"<body[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BodyTagRegex();

    public static SendEmailRequest Build(Email email, string forwardTo)
    {
        ArgumentNullException.ThrowIfNull(email);

        var isHtml = HtmlTagRegex().IsMatch(email.Body);
        var header = HeaderLines(email);

        string body;
        if (isHtml)
        {
            var htmlHeader = "<div>" + string.Join("<br>", header.Select(WebUtility.HtmlEncode)) + "</div><br>";
            // Keep the header inside <body> when the original is a full document
            var bodyTag = BodyTagRegex().Match(email.Body);
            body = bodyTag.Success
                ? email.Body.Insert(bodyTag.Index + bodyTag.Length, htmlHeader)
                : htmlHeader + email.Body;
        }
        else
        {
            body = string.Join("\n", header) + "\n\n" + email.Body;
        }

        return new SendEmailRequest
        {
            To = [forwardTo],
            Subject = email.Subject.StartsWith("Fwd:", StringComparison.OrdinalIgnoreCase)
                ? email.Subject
                : $"Fwd: {email.Subject}",
            Body = body,
            IsHtml = isHtml
        };
    }

    private static List<string> HeaderLines(Email email)
    {
        var lines = new List<string>
        {
            "---------- Forwarded message ---------",
            $"From: {email.From}",
            $"Date: {email.SentDateTime.ToString("ddd, d MMM yyyy HH:mm", CultureInfo.InvariantCulture)}",
            $"Subject: {email.Subject}",
            $"To: {string.Join(", ", email.To)}"
        };

        if (email.Attachments.Count > 0)
            lines.Add($"Attachments not included: {string.Join(", ", email.Attachments.Select(a => a.Name))}");

        return lines;
    }
}
