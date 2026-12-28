using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace EmailServices.Api.Tests.Integration;

/// <summary>
/// End-to-end tests against the live deployed API.
/// Requires the service to be running; the default URL matches deploy/docker-compose.yml run locally
/// (cd deploy && docker compose up -d --build). Set EMAIL_API_BASE_URL to target another host.
/// Example: EMAIL_API_BASE_URL=http://192.168.1.10:5005 dotnet test --filter "Category=Live"
/// </summary>
[Trait("Category", "Live")]
public class LiveApiEndToEndTests : IDisposable
{
    private readonly HttpClient _client;
    private readonly string _userEmail;
    private readonly string _service;

    public LiveApiEndToEndTests()
    {
        var baseUrl = Environment.GetEnvironmentVariable("EMAIL_API_BASE_URL") ?? "http://localhost:5005";
        _userEmail = Environment.GetEnvironmentVariable("EMAIL_API_USER") ?? "jakew@guerillaprogrammer.com";
        _service = Environment.GetEnvironmentVariable("EMAIL_API_SERVICE") ?? "Gmail";

        _client = new HttpClient { BaseAddress = new Uri(baseUrl) };
    }

    [Fact]
    public async Task GetEmails_ThenDeleteFirstEmail_ShouldSucceed()
    {
        // Step 1: retrieve emails
        var getResponse = await _client.GetAsync(
            $"/api/v1/emails?service={_service}&userEmail={_userEmail}&count=1");

        getResponse.StatusCode.Should().Be(HttpStatusCode.OK,
            "GET /api/v1/emails should return 200");

        var getBody = await getResponse.Content.ReadAsStringAsync();
        var getJson = JsonDocument.Parse(getBody);

        getJson.RootElement.GetProperty("success").GetBoolean().Should().BeTrue(
            $"API response indicated failure: {getBody}");

        var data = getJson.RootElement.GetProperty("data");
        data.GetProperty("success").GetBoolean().Should().BeTrue(
            $"Email service authentication or retrieval failed: {data.GetProperty("message").GetString()}");

        var emails = data.GetProperty("emails");
        emails.GetArrayLength().Should().BeGreaterThan(0,
            "inbox must have at least one email to delete");

        var firstEmail = emails[0];
        var emailId = firstEmail.GetProperty("id").GetString()!;
        var subject = firstEmail.TryGetProperty("subject", out var subj) ? subj.GetString() : "(no subject)";
        var from = firstEmail.TryGetProperty("from", out var f) ? f.GetString() : "(unknown)";

        Console.WriteLine($"Deleting - From: {from} | Subject: {subject} | Id: {emailId}");

        // Step 2: delete that email via the API
        var deleteResponse = await _client.DeleteAsync(
            $"/api/v1/emails/{emailId}?service={_service}&userEmail={_userEmail}");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK,
            "DELETE /api/v1/emails/{id} should return 200");

        var deleteBody = await deleteResponse.Content.ReadAsStringAsync();
        var deleteJson = JsonDocument.Parse(deleteBody);

        deleteJson.RootElement.GetProperty("success").GetBoolean().Should().BeTrue(
            $"Delete response indicated failure: {deleteBody}");
        deleteJson.RootElement.GetProperty("data").GetProperty("deleted").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task DeleteNonexistentEmail_ShouldReturn404WithReason()
    {
        var response = await _client.DeleteAsync(
            $"/api/v1/emails/0000000000000000?service={_service}&userEmail={_userEmail}");

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.NotFound, body);

        var problem = JsonDocument.Parse(body).RootElement;
        problem.GetProperty("status").GetInt32().Should().Be(404);
        problem.GetProperty("detail").GetString().Should().NotBeNullOrWhiteSpace();
    }

    // Sends to the +test address, which a Gmail filter keeps out of the inbox (label SendTests).
    [Theory]
    [InlineData("Gmail", "jakew@guerillaprogrammer.com")]
    [InlineData("Outlook", "RunsInCirclesScreaming@msn.com")]
    public async Task SendEmail_FromEachMailbox_ShouldSucceed(string service, string userEmail)
    {
        var response = await _client.PostAsJsonAsync($"/api/v1/emails/send?service={service}&userEmail={userEmail}", new
        {
            to = new[] { "jake.watkins+test@gmail.com" },
            subject = $"[emailAgent send test] API {service} {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}",
            body = $"<p>Live test of <b>POST /api/v1/emails/send</b> from {service}.</p>",
            isHtml = true,
            attachments = new[]
            {
                new { name = "send-test.bin", type = "application/octet-stream", content = Convert.ToBase64String(new byte[] { 1, 2, 3 }) }
            }
        });

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);

        var data = JsonDocument.Parse(body).RootElement.GetProperty("data");
        data.GetProperty("success").GetBoolean().Should().BeTrue(body);
        data.GetProperty("service").GetString().Should().Be(service);
        if (service == "Gmail")
            data.GetProperty("messageId").GetString().Should().NotBeNullOrEmpty();
    }

    // A 26 MB attachment is ~35 MB once encoded: over Kestrel's default ~28.6 MB body limit but under the endpoint's
    // 40 MB. Getting the validator's 400 (not 413) proves the larger limit is in force. Nothing is sent.
    [Fact]
    public async Task SendEmail_OverGmailLimit_ReachesValidationAndReturns400()
    {
        var response = await _client.PostAsJsonAsync($"/api/v1/emails/send?service=Gmail&userEmail=jakew@guerillaprogrammer.com", new
        {
            to = new[] { "jake.watkins+test@gmail.com" },
            subject = "[emailAgent send test] should never be sent",
            attachments = new[]
            {
                new { name = "too-big.bin", type = "application/octet-stream", content = Convert.ToBase64String(new byte[26 * 1024 * 1024]) }
            }
        });

        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body);
        JsonDocument.Parse(body).RootElement.GetProperty("detail").GetString().Should().Contain("limit");
    }

    public void Dispose() => _client.Dispose();
}
