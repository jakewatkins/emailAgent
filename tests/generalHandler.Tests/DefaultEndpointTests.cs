using System.Net;
using System.Text;
using FluentAssertions;
using GeneralHandler.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace GeneralHandler.Tests;

public class DefaultEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly Mock<IMailboxOperations> _mailbox = new();
    private readonly Mock<ILogger<Program>> _logger = new();

    public DefaultEndpointTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton(_mailbox.Object));
                services.AddSingleton(_logger.Object);
            }));
    }

    [Fact]
    public async Task LogsTheEmail_AndLeavesTheMailboxAlone()
    {
        const string json = """
            {
              "id": "19e4c3b01386e1fe",
              "service": "Gmail",
              "mailbox": "jake.watkins@gmail.com",
              "classification": "news",
              "from": "Daily News <news@paper.example>",
              "to": ["jake.watkins@gmail.com"],
              "subject": "Morning headlines",
              "body": "Hello",
              "attachments": []
            }
            """;

        var response = await _factory.CreateClient().PostAsync("/email/default",
            new StringContent(json, Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("logged");
        _mailbox.VerifyNoOtherCalls();

        var message = _logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
            .Select(i => i.Arguments[2].ToString()).Should().ContainSingle().Subject;
        message.Should().Contain("news").And.Contain("jake.watkins@gmail.com")
            .And.Contain("Morning headlines").And.Contain("Daily News <news@paper.example>");
    }
}
