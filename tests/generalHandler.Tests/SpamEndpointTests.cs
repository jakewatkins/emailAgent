using System.Net;
using System.Text;
using EmailAgent.Entities;
using FluentAssertions;
using GeneralHandler.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace GeneralHandler.Tests;

public class SpamEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly Mock<IMailboxOperations> _mailbox = new();
    private readonly Mock<ILogger<Program>> _logger = new();

    public SpamEndpointTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton(_mailbox.Object));
                services.AddSingleton(_logger.Object);
            }));
    }

    // The last thing logged, as "Level: message"
    private string LastLog() => _logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => $"{i.Arguments[0]}: {i.Arguments[2]}").Last();

    // Shaped like the JSON mailRouter posts (its EmailMessage model re-serialized)
    private static string EmailJson(string service = "Gmail", string mailbox = "jake.watkins@gmail.com", string id = "19e4c3b01386e1fe") => $$"""
        {
          "id": "{{id}}",
          "service": "{{service}}",
          "mailbox": "{{mailbox}}",
          "from": "Chip Summerall <howdy@callmilestone.com>",
          "to": ["jake.watkins@gmail.com"],
          "cc": [],
          "bcc": [],
          "sentDateTime": "2026-05-21T15:29:50-05:00",
          "subject": "(1) Unused Credit: $399 duct cleaning",
          "body": "<html><body>Buy now</body></html>",
          "attachments": []
        }
        """;

    private async Task<HttpResponseMessage> PostSpam(string json) =>
        await _factory.CreateClient().PostAsync("/email/spam", new StringContent(json, Encoding.UTF8, "application/json"));

    [Theory]
    [InlineData("Gmail", EmailService.Gmail)]
    [InlineData("Outlook", EmailService.Outlook)]
    public async Task Spam_TrashesEmailInItsMailbox(string service, EmailService expected)
    {
        _mailbox.Setup(m => m.TrashAsync(expected, "jake.watkins@gmail.com", "19e4c3b01386e1fe"))
            .ReturnsAsync(EmailOperationResult.Ok());

        var response = await PostSpam(EmailJson(service));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _mailbox.Verify(m => m.TrashAsync(expected, "jake.watkins@gmail.com", "19e4c3b01386e1fe"), Times.Once);
        LastLog().Should().Be("Information: Spam: trashed email 19e4c3b01386e1fe from Chip Summerall <howdy@callmilestone.com>");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Spam_WithoutMailbox_Returns400AndDoesNothing(string mailbox)
    {
        var response = await PostSpam(EmailJson(mailbox: mailbox));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _mailbox.Verify(m => m.TrashAsync(It.IsAny<EmailService>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Spam_WithoutId_Returns400AndDoesNothing()
    {
        var response = await PostSpam(EmailJson(id: ""));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _mailbox.Verify(m => m.TrashAsync(It.IsAny<EmailService>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData(EmailOperationErrorCodes.NotFound, HttpStatusCode.NotFound)]
    [InlineData(EmailOperationErrorCodes.AuthenticationFailed, HttpStatusCode.Unauthorized)]
    [InlineData(EmailOperationErrorCodes.None, HttpStatusCode.InternalServerError)]
    public async Task Spam_WhenProviderFails_ReturnsMappedStatusWithDetail(int errorCode, HttpStatusCode expected)
    {
        _mailbox.Setup(m => m.TrashAsync(It.IsAny<EmailService>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(EmailOperationResult.Fail(errorCode, "Gmail could not trash email 19e4c3b01386e1fe: not found"));

        var response = await PostSpam(EmailJson());

        response.StatusCode.Should().Be(expected);
        (await response.Content.ReadAsStringAsync()).Should().Contain("could not trash email");
        LastLog().Should().StartWith("Error: Spam: email 19e4c3b01386e1fe").And.Contain("was not trashed").And.Contain("not found");
    }
}
