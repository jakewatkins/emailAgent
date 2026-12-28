using EmailAgent.Core;
using EmailAgent.Entities;
using Microsoft.Graph.Models;

namespace emailServices.Tests.Unit
{
    public class GraphMessageBuilderTests
    {
        private static SendEmailRequest Request() => new()
        {
            To = new() { "to1@example.com", "Two <to2@example.com>" },
            CC = new() { "cc@example.com" },
            BCC = new() { "bcc@example.com" },
            Subject = "Fwd: Your move",
            Body = "Hello there"
        };

        [Fact]
        public void MapsRecipientsAndSubject()
        {
            var message = GraphMessageBuilder.Build(Request());

            Assert.Equal(new[] { "to1@example.com", "to2@example.com" },
                message.ToRecipients!.Select(r => r.EmailAddress!.Address));
            Assert.Equal("Two", message.ToRecipients![1].EmailAddress!.Name);
            Assert.Equal("cc@example.com", message.CcRecipients!.Single().EmailAddress!.Address);
            Assert.Equal("bcc@example.com", message.BccRecipients!.Single().EmailAddress!.Address);
            Assert.Equal("Fwd: Your move", message.Subject);
        }

        [Fact]
        public void PlainBody_IsText()
        {
            var message = GraphMessageBuilder.Build(Request());

            Assert.Equal(BodyType.Text, message.Body!.ContentType);
            Assert.Equal("Hello there", message.Body.Content);
        }

        [Fact]
        public void HtmlBody_IsHtml()
        {
            var request = Request();
            request.Body = "<p>Hello</p>";
            request.IsHtml = true;

            var message = GraphMessageBuilder.Build(request);

            Assert.Equal(BodyType.Html, message.Body!.ContentType);
            Assert.Equal("<p>Hello</p>", message.Body.Content);
        }

        [Fact]
        public void Attachments_AreFileAttachmentsWithNameTypeAndBytes()
        {
            var bytes = new byte[] { 1, 2, 3, 4, 5 };
            var request = Request();
            request.Attachments.Add(new EmailAttachment { Name = "report.pdf", Type = "application/pdf", Content = Convert.ToBase64String(bytes) });
            request.Attachments.Add(new EmailAttachment { Name = "blob", Content = Convert.ToBase64String(bytes) });

            var message = GraphMessageBuilder.Build(request);

            var attachments = message.Attachments!.Cast<FileAttachment>().ToList();
            Assert.Equal(2, attachments.Count);
            Assert.Equal("#microsoft.graph.fileAttachment", attachments[0].OdataType);
            Assert.Equal("report.pdf", attachments[0].Name);
            Assert.Equal("application/pdf", attachments[0].ContentType);
            Assert.Equal(bytes, attachments[0].ContentBytes);
            Assert.Equal("application/octet-stream", attachments[1].ContentType);
        }

        [Fact]
        public void NoAttachments_LeavesAttachmentsEmpty()
        {
            var message = GraphMessageBuilder.Build(Request());

            Assert.Empty(message.Attachments!);
        }

        [Fact]
        public void NullListsAndText_BecomeEmpty()
        {
            var request = new SendEmailRequest { To = new() { "to@example.com" }, CC = null!, BCC = null!, Subject = null!, Body = null!, Attachments = null! };

            var message = GraphMessageBuilder.Build(request);

            Assert.Empty(message.CcRecipients!);
            Assert.Empty(message.BccRecipients!);
            Assert.Equal(string.Empty, message.Subject);
            Assert.Equal(string.Empty, message.Body!.Content);
        }
    }
}
