using EmailAgent.Entities;
using EmailAgent.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace emailServices.Tests.Unit
{
    // Offline: validation failures must return before any Key Vault or Gmail call.
    // If a validation path ever reached the network, the fake vault name would make it fail with
    // a non-400 code and these tests would catch it.
    public class GmailServiceValidationTests : IDisposable
    {
        private readonly CapturingLogger<GmailService> _logger = new();
        private readonly GmailService _gmailService;

        public GmailServiceValidationTests()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["keyvaultName"] = "offline-test-vault" })
                .Build();
            var keyVaultService = new KeyVaultService(configuration, NullLogger<KeyVaultService>.Instance);
            _gmailService = new GmailService(configuration, keyVaultService, _logger, "offline@example.com");
            _logger.Entries.Clear(); // ignore constructor logging
        }

        [Fact]
        public async Task DeleteEmail_WithWrongService_ReturnsInvalidRequest()
        {
            var result = await _gmailService.DeleteEmail(new Email { Id = "abc", Service = EmailService.Outlook });

            Assert.False(result.Success);
            Assert.Equal(EmailOperationErrorCodes.InvalidRequest, result.ErrorCode);
            Assert.Contains("Outlook", result.ErrorMessage);
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        public async Task DeleteEmail_WithMissingId_ReturnsInvalidRequest(string? id)
        {
            var result = await _gmailService.DeleteEmail(new Email { Id = id!, Service = EmailService.Gmail });

            Assert.False(result.Success);
            Assert.Equal(EmailOperationErrorCodes.InvalidRequest, result.ErrorCode);
            Assert.NotEmpty(result.ErrorMessage);
        }

        [Fact]
        public async Task DeleteEmail_WithNullEmail_Throws()
        {
            await Assert.ThrowsAsync<ArgumentNullException>(() => _gmailService.DeleteEmail(null!));
        }

        [Theory]
        [InlineData("", "Label_1")]
        [InlineData("  ", "Label_1")]
        [InlineData("msg-1", "")]
        [InlineData("msg-1", "  ")]
        public async Task MoveEmailToFolder_WithMissingArguments_ReturnsInvalidRequest(string emailId, string folder)
        {
            var result = await _gmailService.MoveEmailToFolder(emailId, folder);

            Assert.False(result.Success);
            Assert.Equal(EmailOperationErrorCodes.InvalidRequest, result.ErrorCode);
            Assert.NotEmpty(result.ErrorMessage);
        }

        [Fact]
        public async Task ValidationFailure_IsLoggedOnceAsWarningWithStructuredProperties()
        {
            await _gmailService.DeleteEmail(new Email { Id = "abc", Service = EmailService.Outlook });

            var entry = Assert.Single(_logger.Entries, e => e.Level >= LogLevel.Warning);
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.Equal("Delete", entry.Properties["Operation"]);
            Assert.Equal(EmailService.Gmail, entry.Properties["Service"]);
            Assert.Equal("abc", entry.Properties["EmailId"]);
            Assert.Equal("offline@example.com", entry.Properties["UserEmail"]);
            Assert.Equal(EmailOperationErrorCodes.InvalidRequest, entry.Properties["ErrorCode"]);
        }

        [Theory]
        [InlineData("")]
        [InlineData("  ")]
        [InlineData(null)]
        public async Task CreateFolder_WithMissingName_ReturnsInvalidRequest(string? folderName)
        {
            var response = await _gmailService.CreateFolder(folderName!);

            Assert.False(response.Success);
            Assert.Equal(EmailOperationErrorCodes.InvalidRequest, response.ErrorCode);
            Assert.NotEmpty(response.Message);
            Assert.Equal(EmailService.Gmail, response.Service);
        }

        [Fact]
        public async Task CreateFolderFailure_IsLoggedOnceAsWarningWithFolderName()
        {
            await _gmailService.CreateFolder("  ");

            var entry = Assert.Single(_logger.Entries, e => e.Level >= LogLevel.Warning);
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.Equal("CreateFolder", entry.Properties["Operation"]);
            Assert.Equal(EmailService.Gmail, entry.Properties["Service"]);
            Assert.Equal("  ", entry.Properties["FolderName"]);
            Assert.Equal("offline@example.com", entry.Properties["UserEmail"]);
            Assert.Equal(EmailOperationErrorCodes.InvalidRequest, entry.Properties["ErrorCode"]);
        }

        [Fact]
        public async Task SendEmail_WithInvalidRequest_ReturnsInvalidRequestAndLogsOnce()
        {
            var result = await _gmailService.SendEmail(new SendEmailRequest { Subject = "No recipients" });

            Assert.False(result.Success);
            Assert.Equal(EmailOperationErrorCodes.InvalidRequest, result.ErrorCode);
            Assert.Equal(EmailService.Gmail, result.Service);
            Assert.Null(result.SentAt);
            Assert.Contains("recipient", result.ErrorMessage);

            var entry = Assert.Single(_logger.Entries);
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.Equal("Send", entry.Properties["Operation"]);
        }

        [Fact]
        public async Task SendEmail_WithNullRequest_Throws()
        {
            await Assert.ThrowsAsync<ArgumentNullException>(() => _gmailService.SendEmail(null!));
        }

        public void Dispose() => _gmailService.Dispose();
    }
}
