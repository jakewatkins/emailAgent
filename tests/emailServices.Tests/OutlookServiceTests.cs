using EmailAgent.Core;
using EmailAgent.Entities;
using EmailAgent.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Xunit;

namespace emailServices.Tests
{
    [Trait("Category", "Live")]
    public class OutlookServiceTests : IAsyncLifetime, IDisposable
    {
        private readonly IConfiguration _configuration;
        private readonly ILoggerFactory _loggerFactory;
        private readonly OutlookService _outlookService;
        private EmailFolder _recruitersFolder = null!;

        public OutlookServiceTests()
        {
            // Build configuration from settings.json
            _configuration = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("settings.json", optional: false, reloadOnChange: true)
                .Build();

            // Create logger factory
            _loggerFactory = LoggerFactory.Create(builder =>
            {
                builder.AddConsole();
                builder.SetMinimumLevel(LogLevel.Debug);
            });

            // Initialize KeyVaultService for testing
            var keyVaultLogger = _loggerFactory.CreateLogger<KeyVaultService>();
            var keyVaultService = new KeyVaultService(_configuration, keyVaultLogger);

            // Initialize OutlookService with test email address
            var agentConfig = new AgentConfiguration(_configuration);
            var logger = _loggerFactory.CreateLogger<OutlookService>();
            var testEmailAddress = "RunsInCirclesScreaming@msn.com";
            _outlookService = new OutlookService(agentConfig, keyVaultService, logger, testEmailAddress);
        }

        /// <summary>
        /// Custom Outlook folders are addressed by Graph folder ID, not display name, so each test
        /// creates its own uniquely named folder and moves one inbox email into it.
        /// </summary>
        public async Task InitializeAsync()
        {
            var folderName = $"Recruiters-{Guid.NewGuid():N}";
            var created = await _outlookService.CreateFolder(folderName);
            Assert.True(created.Success, $"Test setup: CreateFolder failed: {created.Message}");

            var inbox = await _outlookService.GetEmail(new GetEmailRequest
            {
                NumberOfEmails = 1,
                Folder = EmailFolder.CreateInboxFolder(EmailService.Outlook)
            });
            Assert.True(inbox.Success && inbox.Emails?.Count > 0, $"Test setup: no inbox email to move: {inbox.Message}");

            var moved = await _outlookService.MoveEmailToFolder(inbox.Emails![0].Id, created.ServiceSpecificId!);
            Assert.True(moved.Success, $"Test setup: MoveEmailToFolder failed: {moved.ErrorCode} {moved.ErrorMessage}");

            _recruitersFolder = new EmailFolder(folderName, FolderType.Custom, EmailService.Outlook, created.ServiceSpecificId);
        }

        public Task DisposeAsync() => Task.CompletedTask;

        [Fact]
        public async Task GetEmail_FromRecruitersFolder_ShouldReturnEmails()
        {
            // Arrange
            var request = new GetEmailRequest
            {
                NumberOfEmails = 10,
                Folder = _recruitersFolder
            };

            // Act
            var response = await _outlookService.GetEmail(request);

            // Assert
            Assert.True(response.Success, $"GetEmail should succeed. Message: {response.Message}");
            Assert.NotNull(response.Emails);
            Assert.True(response.Emails.Count > 0, "Should return at least one email from Recruiters folder");

            // Verify all emails are from the Outlook service
            Assert.All(response.Emails, email =>
                Assert.Equal(EmailService.Outlook, email.Service));

            // Log results for inspection
            foreach (var email in response.Emails)
            {
                Console.WriteLine($"{email.SentDateTime:yyyy-MM-dd HH:mm:ss} - From: {email.From} - Subject: {email.Subject}");
            }
        }

        [Fact]
        public async Task GetEmail_FromRecruitersFolder_WithLimit_ShouldRespectLimit()
        {
            // Arrange
            const int requestedCount = 5;
            var request = new GetEmailRequest
            {
                NumberOfEmails = requestedCount,
                Folder = _recruitersFolder
            };

            // Act
            var response = await _outlookService.GetEmail(request);

            // Assert
            Assert.True(response.Success, $"GetEmail should succeed. Message: {response.Message}");
            Assert.NotNull(response.Emails);
            Assert.True(response.Emails.Count <= requestedCount,
                $"Should return at most {requestedCount} emails, but got {response.Emails.Count}");
        }

        [Fact]
        public async Task GetEmail_FromRecruitersFolder_ShouldHaveRequiredProperties()
        {
            // Arrange
            var request = new GetEmailRequest
            {
                NumberOfEmails = 1,
                Folder = _recruitersFolder
            };

            // Act
            var response = await _outlookService.GetEmail(request);

            // Assert
            Assert.True(response.Success);
            Assert.NotNull(response.Emails);

            if (response.Emails.Count > 0)
            {
                var email = response.Emails[0];

                // Verify essential properties are populated
                Assert.NotNull(email.Subject);
                Assert.NotNull(email.From);
                Assert.NotEqual(default(DateTime), email.SentDateTime);
                Assert.Equal(EmailService.Outlook, email.Service);

                // Body might be null or empty, but should be a string
                Assert.NotNull(email.Body);
            }
        }

        public void Dispose()
        {
            _loggerFactory?.Dispose();
        }
    }
}
