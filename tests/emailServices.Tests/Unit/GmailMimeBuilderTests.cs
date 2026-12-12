using EmailAgent.Core;
using EmailAgent.Entities;
using MimeKit;

namespace emailServices.Tests.Unit
{
    public class GmailMimeBuilderTests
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
        public void SetsSenderRecipientsAndSubject()
        {
            var message = GmailMimeBuilder.Build(Request(), "me@example.com");

            Assert.Equal("me@example.com", message.From.Mailboxes.Single().Address);
            Assert.Equal(new[] { "to1@example.com", "to2@example.com" }, message.To.Mailboxes.Select(m => m.Address));
            Assert.Equal("Two", message.To.Mailboxes.Last().Name);
            Assert.Equal("cc@example.com", message.Cc.Mailboxes.Single().Address);
            Assert.Equal("bcc@example.com", message.Bcc.Mailboxes.Single().Address);
            Assert.Equal("Fwd: Your move", message.Subject);
        }

        [Fact]
        public void PlainBody_IsTextPlain()
        {
            var message = GmailMimeBuilder.Build(Request(), "me@example.com");

            var part = Assert.IsType<TextPart>(message.Body);
            Assert.True(part.IsPlain);
            Assert.Equal("Hello there", part.Text);
        }

        [Fact]
        public void HtmlBody_IsTextHtml()
        {
            var request = Request();
            request.Body = "<p>Hello</p>";
            request.IsHtml = true;

            var message = GmailMimeBuilder.Build(request, "me@example.com");

            var part = Assert.IsType<TextPart>(message.Body);
            Assert.True(part.IsHtml);
            Assert.Equal("<p>Hello</p>", part.Text);
        }

        [Fact]
        public void Attachments_KeepNameTypeAndBytes()
        {
            var bytes = new byte[] { 1, 2, 3, 4, 5 };
            var request = Request();
            request.Attachments.Add(new EmailAttachment { Name = "report.pdf", Type = "application/pdf", Content = Convert.ToBase64String(bytes) });
            request.Attachments.Add(new EmailAttachment { Name = "blob", Content = Convert.ToBase64String(bytes) });

            var message = GmailMimeBuilder.Build(request, "me@example.com");

            Assert.Equal("Hello there", message.TextBody);
            var attachments = message.Attachments.Cast<MimePart>().ToList();
            Assert.Equal(2, attachments.Count);

            Assert.Equal("report.pdf", attachments[0].FileName);
            Assert.Equal("application/pdf", attachments[0].ContentType.MimeType);
            Assert.Equal(bytes, Decode(attachments[0]));

            Assert.Equal("application/octet-stream", attachments[1].ContentType.MimeType);
        }

        [Fact]
        public void NullSubjectAndBody_BecomeEmpty()
        {
            var request = Request();
            request.Subject = null!;
            request.Body = null!;

            var message = GmailMimeBuilder.Build(request, "me@example.com");

            Assert.Equal(string.Empty, message.Subject);
            Assert.Equal(string.Empty, message.TextBody);
        }

        private static byte[] Decode(MimePart part)
        {
            using var stream = new MemoryStream();
            part.Content.DecodeTo(stream);
            return stream.ToArray();
        }
    }
}
