using EmailAgent.Entities;
using FluentAssertions;
using GeneralHandler.Services;
using Xunit;

namespace GeneralHandler.Tests;

public class ForwardBuilderTests
{
    private static Email Email(string body = "Your expense claim was approved.", string subject = "Claim approved",
        params string[] attachmentNames) => new()
    {
        Id = "1",
        Service = EmailService.Gmail,
        Mailbox = "jake.watkins@gmail.com",
        From = "Webexpenses <donotreply@notification.gb.webexpenses.com>",
        To = ["jake.watkins@gmail.com"],
        SentDateTime = new DateTime(2026, 12, 18, 9, 30, 0),
        Subject = subject,
        Body = body,
        Attachments = attachmentNames.Select(n => new EmailAttachment { Name = n }).ToList()
    };

    [Fact]
    public void SendsToForwardAddressWithFwdSubject()
    {
        var request = ForwardBuilder.Build(Email(), "jakewatki@gmail.com");

        request.To.Should().Equal("jakewatki@gmail.com");
        request.CC.Should().BeEmpty();
        request.BCC.Should().BeEmpty();
        request.Subject.Should().Be("Fwd: Claim approved");
        request.Attachments.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Fwd: Claim approved")]
    [InlineData("FWD: Claim approved")]
    public void SubjectAlreadyForwarded_IsNotPrefixedAgain(string subject)
    {
        ForwardBuilder.Build(Email(subject: subject), "x@y.com").Subject.Should().Be(subject);
    }

    [Fact]
    public void PlainTextBody_GetsPlainHeaderAboveOriginal()
    {
        var request = ForwardBuilder.Build(Email(), "x@y.com");

        request.IsHtml.Should().BeFalse();
        request.Body.Should().Be("""
            ---------- Forwarded message ---------
            From: Webexpenses <donotreply@notification.gb.webexpenses.com>
            Date: Fri, 18 Dec 2026 09:30
            Subject: Claim approved
            To: jake.watkins@gmail.com

            Your expense claim was approved.
            """.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void PlainTextWithAngleBracketAddress_IsNotTreatedAsHtml()
    {
        ForwardBuilder.Build(Email(body: "Contact <support@webexpenses.com>"), "x@y.com").IsHtml.Should().BeFalse();
    }

    [Fact]
    public void HtmlDocument_GetsEncodedHeaderInsideBody()
    {
        var request = ForwardBuilder.Build(Email(body: "<html><body class=\"x\"><p>Approved</p></body></html>"), "x@y.com");

        request.IsHtml.Should().BeTrue();
        request.Body.Should().StartWith("<html><body class=\"x\"><div>---------- Forwarded message ---------<br>")
            .And.Contain("From: Webexpenses &lt;donotreply@notification.gb.webexpenses.com&gt;<br>")
            .And.EndWith("</div><br><p>Approved</p></body></html>");
    }

    [Fact]
    public void HtmlFragment_GetsHeaderPrepended()
    {
        var request = ForwardBuilder.Build(Email(body: "<p>Approved</p>"), "x@y.com");

        request.IsHtml.Should().BeTrue();
        request.Body.Should().StartWith("<div>---------- Forwarded message").And.EndWith("</div><br><p>Approved</p>");
    }

    [Fact]
    public void Attachments_AreListedAsNotIncluded()
    {
        var request = ForwardBuilder.Build(Email("Body", "Subject", "receipt.pdf", "photo.jpg"), "x@y.com");

        request.Body.Should().Contain("Attachments not included: receipt.pdf, photo.jpg");
        request.Attachments.Should().BeEmpty();
    }
}
