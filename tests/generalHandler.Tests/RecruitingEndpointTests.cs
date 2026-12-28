using System.Net;
using System.Text;
using EmailAgent.Entities;
using FluentAssertions;
using GeneralHandler.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Xunit;

namespace GeneralHandler.Tests;

public class RecruitingEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly Mock<IMailboxOperations> _mailbox = new();

    public RecruitingEndpointTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.Replace(ServiceDescriptor.Singleton(_mailbox.Object))));
    }

    private static string EmailJson(string mailbox = "jake.watkins@gmail.com", string id = "19e4c3b01386e1fe") => $$"""
        {
          "id": "{{id}}",
          "service": "Gmail",
          "mailbox": "{{mailbox}}",
          "from": "Recruiter <jobs@staffing.example>",
          "to": ["jake.watkins@gmail.com"],
          "subject": "Exciting opportunity",
          "body": "Hi Jake",
          "attachments": []
        }
        """;

    private async Task<HttpResponseMessage> PostRecruiting(string json) =>
        await _factory.CreateClient().PostAsync("/email/recruiting", new StringContent(json, Encoding.UTF8, "application/json"));

    [Fact]
    public async Task TrashesEmailInItsMailbox()
    {
        _mailbox.Setup(m => m.TrashAsync(EmailService.Gmail, "jake.watkins@gmail.com", "19e4c3b01386e1fe"))
            .ReturnsAsync(EmailOperationResult.Ok());

        var response = await PostRecruiting(EmailJson());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("trashed");
        _mailbox.Verify(m => m.TrashAsync(EmailService.Gmail, "jake.watkins@gmail.com", "19e4c3b01386e1fe"), Times.Once);
    }

    [Theory]
    [InlineData("", "19e4c3b01386e1fe")]
    [InlineData("jake.watkins@gmail.com", "")]
    public async Task WithoutMailboxOrId_Returns400AndDoesNothing(string mailbox, string id)
    {
        var response = await PostRecruiting(EmailJson(mailbox, id));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _mailbox.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task WhenProviderFails_ReturnsMappedStatusWithDetail()
    {
        _mailbox.Setup(m => m.TrashAsync(It.IsAny<EmailService>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(EmailOperationResult.Fail(EmailOperationErrorCodes.NotFound, "Gmail could not trash email: not found"));

        var response = await PostRecruiting(EmailJson());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().Contain("could not trash email");
    }
}
