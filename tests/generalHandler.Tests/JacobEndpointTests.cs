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

public class JacobEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Mailbox = "jake.watkins@gmail.com";
    private const string Id = "19e4c3b01386e1fe";

    private readonly WebApplicationFactory<Program> _factory;
    private readonly Mock<IMailboxOperations> _mailbox = new();

    public JacobEndpointTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.Replace(ServiceDescriptor.Singleton(_mailbox.Object))));
    }

    private static string EmailJson(string mailbox = Mailbox, string id = Id) => $$"""
        {
          "id": "{{id}}",
          "service": "Gmail",
          "mailbox": "{{mailbox}}",
          "from": "Webexpenses <donotreply@notification.gb.webexpenses.com>",
          "to": ["jake.watkins@gmail.com"],
          "sentDateTime": "2026-12-18T09:30:00-06:00",
          "subject": "Claim approved",
          "body": "Your expense claim was approved.",
          "attachments": []
        }
        """;

    private Task<HttpResponseMessage> PostJacob(string json, WebApplicationFactory<Program>? factory = null) =>
        (factory ?? _factory).CreateClient().PostAsync("/email/jacob", new StringContent(json, Encoding.UTF8, "application/json"));

    private void SendReturns(EmailOperationResult result) =>
        _mailbox.Setup(m => m.SendAsync(It.IsAny<EmailService>(), It.IsAny<string>(), It.IsAny<SendEmailRequest>()))
            .ReturnsAsync(result);

    private void TrashReturns(EmailOperationResult result) =>
        _mailbox.Setup(m => m.TrashAsync(It.IsAny<EmailService>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(result);

    [Fact]
    public async Task ForwardsFromSameMailbox_ThenTrashes()
    {
        var calls = new List<string>();
        _mailbox.Setup(m => m.SendAsync(EmailService.Gmail, Mailbox,
                It.Is<SendEmailRequest>(r => r.To.Count == 1 && r.To[0] == "jakewatki@gmail.com" && r.Subject == "Fwd: Claim approved")))
            .Callback(() => calls.Add("send"))
            .ReturnsAsync(EmailOperationResult.Ok());
        _mailbox.Setup(m => m.TrashAsync(EmailService.Gmail, Mailbox, Id))
            .Callback(() => calls.Add("trash"))
            .ReturnsAsync(EmailOperationResult.Ok());

        var response = await PostJacob(EmailJson());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("forwarded and trashed").And.Contain("jakewatki@gmail.com");
        calls.Should().Equal("send", "trash");
    }

    [Fact]
    public async Task SendFails_DoesNotTrash()
    {
        SendReturns(EmailOperationResult.Fail(EmailOperationErrorCodes.AuthenticationFailed, "token expired"));

        var response = await PostJacob(EmailJson());

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Forward not sent").And.Contain("token expired");
        _mailbox.Verify(m => m.TrashAsync(It.IsAny<EmailService>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task TrashFailsAfterSend_SaysTheForwardWasSent()
    {
        SendReturns(EmailOperationResult.Ok());
        TrashReturns(EmailOperationResult.Fail(EmailOperationErrorCodes.NotFound, "not found"));

        var response = await PostJacob(EmailJson());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().Contain("The forward was sent");
    }

    [Theory]
    [InlineData("", Id)]
    [InlineData(Mailbox, "")]
    public async Task WithoutMailboxOrId_Returns400AndDoesNothing(string mailbox, string id)
    {
        var response = await PostJacob(EmailJson(mailbox, id));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _mailbox.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task WithoutForwardAddress_Returns500AndDoesNothing()
    {
        var factory = _factory.WithWebHostBuilder(b => b.UseSetting("Handlers:Jacob:ForwardTo", ""));

        var response = await PostJacob(EmailJson(), factory);

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await response.Content.ReadAsStringAsync()).Should().Contain("ForwardTo is not set");
        _mailbox.VerifyNoOtherCalls();
    }
}
