using EmailAgent.Entities;
using EmailServices.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using FluentAssertions;

namespace EmailServices.Api.Tests.Unit;

public class EmailOperationsServiceTests
{
    private readonly Mock<ILogger<EmailOperationsService>> _mockLogger = new();
    private readonly ILoggerFactory _loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());

    // Offline: no keyvaultName, so any attempt to reach a provider fails during setup, before any network call.
    private EmailOperationsService CreateOfflineService() =>
        new(new ConfigurationBuilder().Build(), _mockLogger.Object, _loggerFactory);

    [Theory]
    [InlineData("InvalidService")]
    [InlineData("")]
    public async Task DeleteEmailAsync_WithInvalidService_ReturnsInvalidRequest(string service)
    {
        var result = await CreateOfflineService().DeleteEmailAsync("test-id", service, "test@example.com");

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(EmailOperationErrorCodes.InvalidRequest);
        result.ErrorMessage.Should().Contain("Invalid email service");
    }

    [Fact]
    public async Task MoveEmailAsync_WithInvalidService_ReturnsInvalidRequest()
    {
        var result = await CreateOfflineService().MoveEmailAsync("test-id", "InvalidService", "test@example.com", "TestFolder");

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(EmailOperationErrorCodes.InvalidRequest);
        result.ErrorMessage.Should().Contain("InvalidService");
    }

    [Fact]
    public async Task CreateFolderAsync_WithInvalidService_ReturnsInvalidRequest()
    {
        var response = await CreateOfflineService().CreateFolderAsync("InvalidService", "test@example.com", "TestFolder");

        response.Success.Should().BeFalse();
        response.ErrorCode.Should().Be(EmailOperationErrorCodes.InvalidRequest);
        response.Message.Should().Contain("InvalidService");
    }

    [Fact]
    public async Task Operations_WithOwaService_ReturnInvalidRequest_NotSupported()
    {
        var service = CreateOfflineService();

        var delete = await service.DeleteEmailAsync("id", "OWA", "test@example.com");
        var move = await service.MoveEmailAsync("id", "owa", "test@example.com", "Folder");
        var create = await service.CreateFolderAsync("OWA", "test@example.com", "Folder");

        delete.ErrorCode.Should().Be(EmailOperationErrorCodes.InvalidRequest);
        delete.ErrorMessage.Should().Contain("not supported");
        move.ErrorCode.Should().Be(EmailOperationErrorCodes.InvalidRequest);
        create.ErrorCode.Should().Be(EmailOperationErrorCodes.InvalidRequest);
    }

    [Theory]
    [InlineData("Gmail")]
    [InlineData("Outlook")]
    public async Task Operations_WhenProviderSetupFails_ReturnInternalErrorWithReason(string serviceName)
    {
        // Missing keyvaultName makes KeyVaultService / AgentConfiguration throw while the provider is being created.
        var service = CreateOfflineService();

        var delete = await service.DeleteEmailAsync("id", serviceName, "test@example.com");
        var move = await service.MoveEmailAsync("id", serviceName, "test@example.com", "Folder");
        var create = await service.CreateFolderAsync(serviceName, "test@example.com", "Folder");

        delete.Success.Should().BeFalse();
        delete.ErrorCode.Should().Be(EmailOperationErrorCodes.InternalError);
        delete.ErrorMessage.Should().Contain(serviceName).And.Contain("keyvaultName");
        move.ErrorCode.Should().Be(EmailOperationErrorCodes.InternalError);
        move.ErrorMessage.Should().Contain("keyvaultName");
        create.Success.Should().BeFalse();
        create.ErrorCode.Should().Be(EmailOperationErrorCodes.InternalError);
        create.Message.Should().Contain("keyvaultName");
    }

    private static SendEmailRequest ValidSend() => new() { To = new() { "to@example.com" }, Subject = "Hi", Body = "Body" };

    [Theory]
    [InlineData("InvalidService", "Invalid email service")]
    [InlineData("OWA", "not supported")]
    public async Task SendEmailAsync_WithInvalidOrUnsupportedService_ReturnsInvalidRequest(string serviceName, string reason)
    {
        var result = await CreateOfflineService().SendEmailAsync(serviceName, "test@example.com", ValidSend());

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(EmailOperationErrorCodes.InvalidRequest);
        result.ErrorMessage.Should().Contain(reason);
    }

    [Theory]
    [InlineData("Gmail", EmailService.Gmail)]
    [InlineData("outlook", EmailService.Outlook)]
    public async Task SendEmailAsync_WhenProviderSetupFails_ReturnsInternalErrorWithService(string serviceName, EmailService expected)
    {
        var result = await CreateOfflineService().SendEmailAsync(serviceName, "test@example.com", ValidSend());

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(EmailOperationErrorCodes.InternalError);
        result.ErrorMessage.Should().Contain("keyvaultName");
        result.Service.Should().Be(expected);
    }

    [Theory]
    [Trait("Category", "Live")] // real Key Vault and mailboxes
    [InlineData("gmail", "jakew@guerillaprogrammer.com", "Gmail")]
    [InlineData("GMAIL", "jakew@guerillaprogrammer.com", "Gmail")]
    [InlineData("Gmail", "jakew@guerillaprogrammer.com", "Gmail")]
    [InlineData("outlook", "RunsInCirclesScreaming@msn.com", "Outlook")]
    [InlineData("OUTLOOK", "RunsInCirclesScreaming@msn.com", "Outlook")]
    [InlineData("Outlook", "RunsInCirclesScreaming@msn.com", "Outlook")]
    public async Task DeleteEmailAsync_WithValidServiceNames_RoutesToProvider(string serviceName, string userEmail, string provider)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["keyvaultName"] = "kvGPSecrets" })
            .Build();
        var service = new EmailOperationsService(configuration, _mockLogger.Object, _loggerFactory);

        // A well-formed ID that doesn't exist: the provider must be reached and must explain the failure.
        var result = await service.DeleteEmailAsync("0000000000000000", serviceName, userEmail);

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().StartWith($"{provider} could not delete email 0000000000000000");
        result.ErrorCode.Should().BeOneOf(EmailOperationErrorCodes.NotFound, EmailOperationErrorCodes.InvalidRequest);
    }

    [Fact]
    public void Constructor_WithNullConfiguration_ShouldThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new EmailOperationsService(null!, _mockLogger.Object, _loggerFactory));
    }

    [Fact]
    public void Constructor_WithNullLogger_ShouldThrowArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new EmailOperationsService(new ConfigurationBuilder().Build(), null!, _loggerFactory));
    }
}
