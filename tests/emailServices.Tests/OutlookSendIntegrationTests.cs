using System.Text;
using EmailAgent.Core;
using EmailAgent.Entities;
using EmailAgent.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace emailServices.Tests
{
    /// <summary>
    /// Sends real mail to the +test address, which a Gmail filter keeps out of the inbox (label SendTests).
    /// The first run after Mail.Send was added opens a browser to consent to the new scope.
    /// </summary>
    [Trait("Category", "Live")]
    public class OutlookSendIntegrationTests : IDisposable
    {
        private const string TestRecipient = "jake.watkins+test@gmail.com";

        private readonly ILoggerFactory _loggerFactory;
        private readonly OutlookService _outlookService;

        public OutlookSendIntegrationTests()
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
            _outlookService = new OutlookService(new AgentConfiguration(configuration), keyVaultService,
                _loggerFactory.CreateLogger<OutlookService>(), "RunsInCirclesScreaming@msn.com");
        }

        [Fact]
        public async Task SendEmail_WithAttachment_IsAccepted()
        {
            var result = await _outlookService.SendEmail(new SendEmailRequest
            {
                To = new() { TestRecipient },
                Subject = $"[emailAgent send test] Outlook {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}",
                Body = "Live test of OutlookService.SendEmail.",
                Attachments = new()
                {
                    new EmailAttachment
                    {
                        Name = "send-test.bin",
                        Type = "application/octet-stream",
                        Content = Convert.ToBase64String(Encoding.UTF8.GetBytes("attachment from the Outlook send live test"))
                    }
                }
            });

            Assert.True(result.Success, $"SendEmail failed: {result.ErrorCode} {result.ErrorMessage}");
            Assert.Equal(EmailService.Outlook, result.Service);
            Assert.Null(result.MessageId);
            Assert.NotNull(result.SentAt);
        }

        [Fact]
        public async Task SendEmail_OverOutlookLimit_IsRejectedBeforeSending()
        {
            var result = await _outlookService.SendEmail(new SendEmailRequest
            {
                To = new() { TestRecipient },
                Subject = "[emailAgent send test] should never be sent",
                Attachments = new()
                {
                    new EmailAttachment
                    {
                        Name = "too-big.bin",
                        Content = Convert.ToBase64String(new byte[SendEmailValidator.OutlookMaxAttachmentBytes + 1])
                    }
                }
            });

            Assert.False(result.Success);
            Assert.Equal(EmailOperationErrorCodes.InvalidRequest, result.ErrorCode);
            Assert.Contains("limit", result.ErrorMessage);
        }

        public void Dispose()
        {
            _outlookService.Dispose();
            _loggerFactory.Dispose();
        }
    }
}
