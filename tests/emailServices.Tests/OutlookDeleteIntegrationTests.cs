using EmailAgent.Core;
using EmailAgent.Entities;
using EmailAgent.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace emailServices.Tests
{
    [Trait("Category", "Live")]
    public class OutlookDeleteIntegrationTests : IDisposable
    {
        private readonly ILoggerFactory _loggerFactory;
        private readonly OutlookService _outlookService;

        public OutlookDeleteIntegrationTests()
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

            var keyVaultLogger = _loggerFactory.CreateLogger<KeyVaultService>();
            var keyVaultService = new KeyVaultService(configuration, keyVaultLogger);

            var agentConfig = new AgentConfiguration(configuration);
            var logger = _loggerFactory.CreateLogger<OutlookService>();
            _outlookService = new OutlookService(agentConfig, keyVaultService, logger, "RunsInCirclesScreaming@msn.com");
        }

        [Fact]
        public async Task FetchAndDelete_InboxEmail_ShouldSucceed()
        {
            // Fetch one email from inbox
            var request = new GetEmailRequest
            {
                NumberOfEmails = 1,
                Folder = EmailFolder.CreateInboxFolder(EmailService.Outlook)
            };

            var response = await _outlookService.GetEmail(request);

            Assert.True(response.Success, $"GetEmail failed: {response.Message}");
            Assert.NotNull(response.Emails);
            Assert.True(response.Emails.Count > 0, "No emails found to delete");

            var email = response.Emails[0];
            Console.WriteLine($"Deleting - Date: {email.SentDateTime:yyyy-MM-dd HH:mm:ss} | From: {email.From} | Subject: {email.Subject}");

            // Delete the email
            var deleted = await _outlookService.DeleteEmail(email);

            Assert.True(deleted.Success, $"DeleteEmail failed: {deleted.ErrorCode} {deleted.ErrorMessage}");
        }

        [Fact]
        public async Task DeleteSameEmailTwice_SecondDelete_ReturnsNotFound()
        {
            var response = await _outlookService.GetEmail(new GetEmailRequest
            {
                NumberOfEmails = 1,
                Folder = EmailFolder.CreateInboxFolder(EmailService.Outlook)
            });
            Assert.True(response.Success && response.Emails.Count > 0, $"No inbox email to delete: {response.Message}");
            var email = response.Emails[0];

            var first = await _outlookService.DeleteEmail(email);
            Assert.True(first.Success, $"First delete failed: {first.ErrorCode} {first.ErrorMessage}");

            var second = await _outlookService.DeleteEmail(email);

            Console.WriteLine($"Second delete: {second.ErrorCode} {second.ErrorMessage}");
            Assert.False(second.Success);
            Assert.Equal(EmailOperationErrorCodes.NotFound, second.ErrorCode);
            Assert.Contains(email.Id, second.ErrorMessage);
        }

        public void Dispose()
        {
            _loggerFactory?.Dispose();
        }
    }
}
