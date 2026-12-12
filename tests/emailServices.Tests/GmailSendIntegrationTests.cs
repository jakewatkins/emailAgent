using System.Text;
using EmailAgent.Entities;
using EmailAgent.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace emailServices.Tests
{
    /// <summary>
    /// Sends real mail to the +test address, which a Gmail filter keeps out of the inbox (label SendTests).
    /// </summary>
    [Trait("Category", "Live")]
    public class GmailSendIntegrationTests : IDisposable
    {
        private const string TestRecipient = "jake.watkins+test@gmail.com";

        private readonly ILoggerFactory _loggerFactory;
        private readonly GmailService _gmailService;

        public GmailSendIntegrationTests()
        {
            var configuration = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("settings.json", optional: false, reloadOnChange: true)
                .Build();

            _loggerFactory = LoggerFactory.Create(builder =>
            {
                builder.AddConsole();
                builder.SetMinimumLevel(LogLevel.Debug);
            });

            var keyVaultService = new KeyVaultService(configuration, _loggerFactory.CreateLogger<KeyVaultService>());
            _gmailService = new GmailService(configuration, keyVaultService,
                _loggerFactory.CreateLogger<GmailService>(), "jakew@guerillaprogrammer.com");
        }

        [Fact]
        public async Task SendEmail_WithAttachment_IsAcceptedAndInSentMail()
        {
            var subject = $"[emailAgent send test] Gmail {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}";
            var request = new SendEmailRequest
            {
                To = new() { TestRecipient },
                Subject = subject,
                Body = "<p>Live test of <b>GmailService.SendEmail</b>.</p>",
                IsHtml = true,
                Attachments = new()
                {
                    new EmailAttachment
                    {
                        Name = "send-test.bin",
                        Type = "application/octet-stream",
                        Content = Convert.ToBase64String(Encoding.UTF8.GetBytes("attachment from the Gmail send live test"))
                    }
                }
            };

            var result = await _gmailService.SendEmail(request);

            Assert.True(result.Success, $"SendEmail failed: {result.ErrorCode} {result.ErrorMessage}");
            Assert.Equal(EmailService.Gmail, result.Service);
            Assert.False(string.IsNullOrEmpty(result.MessageId));
            Assert.NotNull(result.SentAt);

            // The sent copy is in this mailbox under the id Gmail returned
            var sent = await _gmailService.GetEmail(new GetEmailRequest
            {
                NumberOfEmails = 5,
                Folder = EmailFolder.CreateSentFolder(EmailService.Gmail)
            });
            Assert.True(sent.Success, $"GetEmail(Sent) failed: {sent.Message}");
            var copy = Assert.Single(sent.Emails, e => e.Id == result.MessageId);
            Assert.Equal(subject, copy.Subject);
            Assert.Contains(copy.Attachments, a => a.Name == "send-test.bin");
        }

        public void Dispose()
        {
            _gmailService.Dispose();
            _loggerFactory.Dispose();
        }
    }
}
