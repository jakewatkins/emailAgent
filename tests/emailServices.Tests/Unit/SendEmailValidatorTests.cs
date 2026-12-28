using EmailAgent.Core;
using EmailAgent.Entities;

namespace emailServices.Tests.Unit
{
    public class SendEmailValidatorTests
    {
        private const long Limit = 1024;

        private static SendEmailRequest Valid() => new()
        {
            To = new() { "someone@example.com" },
            Subject = "Hello",
            Body = "Body text"
        };

        private static EmailAttachment Attachment(int bytes, string name = "file.bin", string type = "application/octet-stream") => new()
        {
            Name = name,
            Type = type,
            Content = Convert.ToBase64String(new byte[bytes])
        };

        [Fact]
        public void ValidRequest_Passes()
        {
            Assert.Null(SendEmailValidator.Validate(Valid(), Limit));
        }

        [Fact]
        public void NoRecipients_Fails()
        {
            var request = Valid();
            request.To.Clear();

            Assert.Contains("recipient", SendEmailValidator.Validate(request, Limit));
        }

        [Fact]
        public void NullRecipientLists_TreatedAsEmpty()
        {
            var request = Valid();
            request.To = null!;
            request.CC = null!;
            request.BCC = new() { "hidden@example.com" };

            Assert.Null(SendEmailValidator.Validate(request, Limit));
        }

        [Theory]
        [InlineData("to")]
        [InlineData("cc")]
        [InlineData("bcc")]
        public void InvalidAddress_InAnyField_Fails(string field)
        {
            var request = Valid();
            var list = field switch { "to" => request.To, "cc" => request.CC, _ => request.BCC };
            list.Add("not-an-address");

            Assert.Contains("not-an-address", SendEmailValidator.Validate(request, Limit));
        }

        [Fact]
        public void BlankAddress_Fails()
        {
            var request = Valid();
            request.CC.Add(" ");

            Assert.NotNull(SendEmailValidator.Validate(request, Limit));
        }

        [Fact]
        public void AddressWithDisplayName_Passes()
        {
            var request = Valid();
            request.To = new() { "Some One <someone@example.com>" };

            Assert.Null(SendEmailValidator.Validate(request, Limit));
        }

        [Fact]
        public void EmptySubjectAndBody_Fails()
        {
            var request = Valid();
            request.Subject = "";
            request.Body = null!;

            Assert.Contains("subject", SendEmailValidator.Validate(request, Limit));
        }

        [Fact]
        public void EmptySubject_WithBody_Passes()
        {
            var request = Valid();
            request.Subject = "";

            Assert.Null(SendEmailValidator.Validate(request, Limit));
        }

        [Fact]
        public void AttachmentWithoutName_Fails()
        {
            var request = Valid();
            request.Attachments.Add(Attachment(10, name: ""));

            Assert.Contains("name", SendEmailValidator.Validate(request, Limit));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void AttachmentWithoutContent_Fails(string? content)
        {
            var request = Valid();
            request.Attachments.Add(new EmailAttachment { Name = "a.txt", Content = content });

            Assert.Contains("a.txt", SendEmailValidator.Validate(request, Limit));
        }

        [Fact]
        public void AttachmentWithInvalidBase64_Fails()
        {
            var request = Valid();
            request.Attachments.Add(new EmailAttachment { Name = "a.txt", Content = "!!not base64!!" });

            Assert.Contains("base64", SendEmailValidator.Validate(request, Limit));
        }

        [Fact]
        public void AttachmentWithInvalidType_Fails()
        {
            var request = Valid();
            request.Attachments.Add(Attachment(10, type: "not a type"));

            Assert.Contains("type", SendEmailValidator.Validate(request, Limit));
        }

        [Fact]
        public void AttachmentWithoutType_Passes()
        {
            var request = Valid();
            request.Attachments.Add(Attachment(10, type: ""));

            Assert.Null(SendEmailValidator.Validate(request, Limit));
        }

        [Fact]
        public void AttachmentsExactlyAtLimit_Pass()
        {
            var request = Valid();
            request.Attachments.Add(Attachment(512));
            request.Attachments.Add(Attachment(512, name: "second.bin"));

            Assert.Null(SendEmailValidator.Validate(request, Limit));
        }

        [Fact]
        public void AttachmentsOneByteOverLimit_Fail()
        {
            var request = Valid();
            request.Attachments.Add(Attachment(512));
            request.Attachments.Add(Attachment(513, name: "second.bin"));

            Assert.Contains("limit", SendEmailValidator.Validate(request, Limit));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(1000)]
        public void AttachmentBytes_IsDecodedSize(int bytes)
        {
            var request = Valid();
            request.Attachments.Add(new EmailAttachment { Name = "a", Content = Convert.ToBase64String(new byte[bytes]) });
            request.Attachments.Add(Attachment(7, name: "b"));

            Assert.Equal(bytes + 7, SendEmailValidator.AttachmentBytes(request));
        }

        [Fact]
        public void ProviderLimits_AreGmail25MbAndOutlook3Mb()
        {
            Assert.Equal(25L * 1024 * 1024, SendEmailValidator.GmailMaxAttachmentBytes);
            Assert.Equal(3L * 1024 * 1024, SendEmailValidator.OutlookMaxAttachmentBytes);
        }
    }
}
