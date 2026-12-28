using EmailAgent.Entities;
using EmailServices.Api.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;
using FluentAssertions;

namespace EmailServices.Api.Tests.Integration;

public class SendEmailEndpointTests
{
    private const string Url = "/api/v1/emails/send?service=Gmail&userEmail=me@example.com";

    private readonly Mock<IEmailOperationsService> _mockEmailService = new();
    private readonly HttpClient _client;

    public SendEmailEndpointTests()
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(IEmailOperationsService));
                if (descriptor != null)
                    services.Remove(descriptor);

                services.AddScoped<IEmailOperationsService>(_ => _mockEmailService.Object);
            });
        });

        _client = factory.CreateClient();
    }

    private static object Body() => new
    {
        to = new[] { "him@example.com" },
        cc = new[] { "cc@example.com" },
        subject = "Fwd: Your move",
        body = "<p>Forwarded</p>",
        isHtml = true,
        attachments = new[] { new { name = "a.pdf", type = "application/pdf", content = "AQID" } }
    };

    [Fact]
    public async Task Send_Success_Returns200WithResultAndPassesRequestThrough()
    {
        SendEmailRequest? received = null;
        _mockEmailService
            .Setup(s => s.SendEmailAsync("Gmail", "me@example.com", It.IsAny<SendEmailRequest>()))
            .Callback<string, string, SendEmailRequest>((_, _, r) => received = r)
            .ReturnsAsync(SendEmailResult.Ok(EmailService.Gmail, "msg-123"));

        var response = await _client.PostAsJsonAsync(Url, Body());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        json.GetProperty("success").GetBoolean().Should().BeTrue();
        var data = json.GetProperty("data");
        data.GetProperty("messageId").GetString().Should().Be("msg-123");
        data.GetProperty("service").GetString().Should().Be("Gmail");
        data.GetProperty("sentAt").GetDateTime().Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

        received.Should().NotBeNull();
        received!.To.Should().Equal("him@example.com");
        received.CC.Should().Equal("cc@example.com");
        received.Subject.Should().Be("Fwd: Your move");
        received.IsHtml.Should().BeTrue();
        received.Attachments.Should().ContainSingle(a => a.Name == "a.pdf" && a.Content == "AQID");
    }

    [Theory]
    [InlineData(EmailOperationErrorCodes.InvalidRequest)]
    [InlineData(EmailOperationErrorCodes.AuthenticationFailed)]
    [InlineData(EmailOperationErrorCodes.ProviderError)]
    public async Task Send_Failure_ReturnsProblemDetailsWithErrorCode(int errorCode)
    {
        _mockEmailService
            .Setup(s => s.SendEmailAsync("Gmail", "me@example.com", It.IsAny<SendEmailRequest>()))
            .ReturnsAsync(SendEmailResult.Fail(EmailService.Gmail, errorCode, "why it failed"));

        var response = await _client.PostAsJsonAsync(Url, Body());

        ((int)response.StatusCode).Should().Be(errorCode);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        problem.GetProperty("status").GetInt32().Should().Be(errorCode);
        problem.GetProperty("title").GetString().Should().Be("Email send failed");
        problem.GetProperty("detail").GetString().Should().Be("why it failed");
    }

    [Fact]
    public async Task Send_MissingBody_Returns400WithoutCallingService()
    {
        var response = await _client.PostAsync(Url, new StringContent("", Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _mockEmailService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Send_MalformedJson_Returns400WithoutCallingService()
    {
        var response = await _client.PostAsync(Url, new StringContent("{ not json", Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        _mockEmailService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Send_UnexpectedException_Returns500()
    {
        _mockEmailService
            .Setup(s => s.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<SendEmailRequest>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var response = await _client.PostAsJsonAsync(Url, Body());

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }
}
