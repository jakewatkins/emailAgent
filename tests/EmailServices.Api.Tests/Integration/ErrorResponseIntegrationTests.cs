using System.Net;
using System.Text.Json;
using EmailAgent.Entities;
using EmailServices.Api.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace EmailServices.Api.Tests.Integration;

/// <summary>
/// Failed operations must come back as ProblemDetails with status = ErrorCode and detail = the reason.
/// </summary>
public class ErrorResponseIntegrationTests
{
    private readonly Mock<IEmailOperationsService> _mockEmailService = new();
    private readonly HttpClient _client;

    public static TheoryData<int> ErrorCodes => new()
    {
        EmailOperationErrorCodes.InvalidRequest,
        EmailOperationErrorCodes.AuthenticationFailed,
        EmailOperationErrorCodes.PermissionDenied,
        EmailOperationErrorCodes.NotFound,
        EmailOperationErrorCodes.Conflict,
        EmailOperationErrorCodes.RateLimited,
        EmailOperationErrorCodes.InternalError,
        EmailOperationErrorCodes.ProviderError,
    };

    public ErrorResponseIntegrationTests()
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                var descriptor = services.SingleOrDefault(d => d.ServiceType == typeof(IEmailOperationsService));
                if (descriptor != null)
                    services.Remove(descriptor);
                services.AddScoped<IEmailOperationsService>(_ => _mockEmailService.Object);
            }));
        _client = factory.CreateClient();
    }

    private static async Task<JsonElement> ReadProblem(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    [Theory]
    [MemberData(nameof(ErrorCodes))]
    public async Task DeleteEmail_WhenOperationFails_ReturnsErrorCodeAsStatusWithDetail(int errorCode)
    {
        var message = $"Gmail could not delete email abc: reason {errorCode}";
        _mockEmailService.Setup(s => s.DeleteEmailAsync("abc", "Gmail", "user@example.com"))
            .ReturnsAsync(EmailOperationResult.Fail(errorCode, message));

        var response = await _client.DeleteAsync("/api/v1/emails/abc?service=Gmail&userEmail=user@example.com");

        ((int)response.StatusCode).Should().Be(errorCode);
        var problem = await ReadProblem(response);
        problem.GetProperty("status").GetInt32().Should().Be(errorCode);
        problem.GetProperty("detail").GetString().Should().Be(message);
        problem.GetProperty("title").GetString().Should().Be("Email deletion failed");
    }

    [Theory]
    [MemberData(nameof(ErrorCodes))]
    public async Task MoveEmail_WhenOperationFails_ReturnsErrorCodeAsStatusWithDetail(int errorCode)
    {
        var message = $"Outlook could not move email abc to folder 'X': reason {errorCode}";
        _mockEmailService.Setup(s => s.MoveEmailAsync("abc", "Outlook", "user@example.com", "X"))
            .ReturnsAsync(EmailOperationResult.Fail(errorCode, message));

        var response = await _client.PutAsync("/api/v1/emails/abc/move?service=Outlook&userEmail=user@example.com&folder=X", null);

        ((int)response.StatusCode).Should().Be(errorCode);
        var problem = await ReadProblem(response);
        problem.GetProperty("detail").GetString().Should().Be(message);
        problem.GetProperty("title").GetString().Should().Be("Email move failed");
    }

    [Theory]
    [MemberData(nameof(ErrorCodes))]
    public async Task CreateFolder_WhenOperationFails_ReturnsErrorCodeAsStatusWithDetail(int errorCode)
    {
        var message = $"Gmail could not create folder 'X': reason {errorCode}";
        _mockEmailService.Setup(s => s.CreateFolderAsync("Gmail", "user@example.com", "X"))
            .ReturnsAsync(new CreateFolderResponse { Success = false, ErrorCode = errorCode, Message = message, Service = EmailService.Gmail });

        var response = await _client.PostAsync("/api/v1/folders?service=Gmail&userEmail=user@example.com&folderName=X", null);

        ((int)response.StatusCode).Should().Be(errorCode);
        var problem = await ReadProblem(response);
        problem.GetProperty("detail").GetString().Should().Be(message);
        problem.GetProperty("title").GetString().Should().Be("Folder creation failed");
    }

    [Fact]
    public async Task DeleteEmail_WhenFailureHasNoErrorCode_Returns500()
    {
        _mockEmailService.Setup(s => s.DeleteEmailAsync("abc", "Gmail", "user@example.com"))
            .ReturnsAsync(new EmailOperationResult { Success = false, ErrorMessage = "unknown" });

        var response = await _client.DeleteAsync("/api/v1/emails/abc?service=Gmail&userEmail=user@example.com");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await ReadProblem(response)).GetProperty("detail").GetString().Should().Be("unknown");
    }

    [Fact]
    public async Task DeleteEmail_WhenServiceThrowsUnexpectedly_ReturnsGeneric500()
    {
        _mockEmailService.Setup(s => s.DeleteEmailAsync("abc", "Gmail", "user@example.com"))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var response = await _client.DeleteAsync("/api/v1/emails/abc?service=Gmail&userEmail=user@example.com");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
    }
}
