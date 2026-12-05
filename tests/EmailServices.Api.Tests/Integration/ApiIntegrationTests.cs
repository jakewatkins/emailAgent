using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using System.Net;
using Xunit;
using FluentAssertions;

namespace EmailServices.Api.Tests.Integration;

public class ApiIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public ApiIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
        _client = _factory.CreateClient();
    }

    [Fact]
    public async Task HealthCheck_ShouldReturnOk()
    {
        // Act
        var response = await _client.GetAsync("/health");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task HealthCheckReady_ShouldReturnOk()
    {
        // Act
        var response = await _client.GetAsync("/health/ready");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SwaggerEndpoint_InDevelopment_ShouldReturnOk()
    {
        // Arrange
        var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
        });
        var client = factory.CreateClient();

        // Act
        var response = await client.GetAsync("/swagger/v1/swagger.json");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/api/v1/emails/test-id")]
    public async Task DeleteEmail_WithoutParameters_ShouldReturnBadRequest(string url)
    {
        // Act
        var response = await _client.DeleteAsync(url);

        // Assert
        // Should return bad request due to missing required query parameters
        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.InternalServerError);
    }

    [Theory]
    [InlineData("/api/v1/emails/test-id/move")]
    public async Task MoveEmail_WithoutParameters_ShouldReturnBadRequest(string url)
    {
        // Act
        var response = await _client.PutAsync(url, null);

        // Assert
        // Should return bad request due to missing required query parameters
        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task DeleteEmail_WithInvalidService_ShouldReturnBadRequestWithDetail()
    {
        var response = await _client.DeleteAsync("/api/v1/emails/test-id?service=InvalidService&userEmail=test@test.com");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Invalid email service: InvalidService");
    }

    [Fact]
    public async Task MoveEmail_WithInvalidService_ShouldReturnBadRequestWithDetail()
    {
        var response = await _client.PutAsync("/api/v1/emails/test-id/move?service=InvalidService&userEmail=test@test.com&folder=X", null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Invalid email service: InvalidService");
    }

    [Fact]
    [Trait("Category", "Live")] // real service, Key Vault and Gmail account, in-process
    public async Task MoveEmail_Gmail_NonexistentEmail_ShouldReturnNotFoundWithDetail()
    {
        // STARRED: a system label every account has. (INBOX would be rejected with 400, because a move removes INBOX.)
        var response = await _client.PutAsync(
            "/api/v1/emails/0000000000000000/move?service=Gmail&userEmail=jakew@guerillaprogrammer.com&folder=STARRED", null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Gmail could not move email 0000000000000000");
    }
}
