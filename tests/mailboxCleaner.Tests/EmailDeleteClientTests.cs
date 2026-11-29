using System.Net;
using MailboxCleaner.Services;
using Microsoft.Extensions.Logging;

namespace mailboxCleaner.Tests;

public class EmailDeleteClientTests
{
    private const int MaxAttempts = 4; // first try + 3 retries
    private readonly CapturingLogger _logger = new();

    private (EmailDeleteClient Client, FakeHandler Handler) Create(Func<int, HttpResponseMessage> respond)
    {
        var handler = new FakeHandler(respond);
        var client = new EmailDeleteClient(new HttpClient(handler), "http://api.test/api/v1/emails", _logger, retryDelay: TimeSpan.Zero);
        return (client, handler);
    }

    [Fact]
    public async Task Success_ReturnsDeleted_WithNoError()
    {
        var (client, handler) = Create(_ => new HttpResponseMessage(HttpStatusCode.OK));

        var result = await client.DeleteAsync("abc", "Gmail", "user@example.com");

        Assert.True(result.Deleted);
        Assert.Null(result.ErrorCode);
        Assert.Null(result.ErrorMessage);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task NotFound_IsTreatedAsAlreadyDeleted()
    {
        var (client, handler) = Create(_ => FakeHandler.Problem(HttpStatusCode.NotFound, "Requested entity was not found."));

        var result = await client.DeleteAsync("abc", "Gmail", "user@example.com");

        Assert.True(result.Deleted);
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Conflict)]
    public async Task PermanentFailure_IsNotRetried_AndCarriesDetail(HttpStatusCode status)
    {
        var (client, handler) = Create(_ => FakeHandler.Problem(status, $"reason {(int)status}"));

        var result = await client.DeleteAsync("abc", "Gmail", "user@example.com");

        Assert.False(result.Deleted);
        Assert.Equal((int)status, result.ErrorCode);
        Assert.Equal($"reason {(int)status}", result.ErrorMessage);
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task TransientFailure_IsRetried_ThenFailsWithDetail(HttpStatusCode status)
    {
        var (client, handler) = Create(_ => FakeHandler.Problem(status, $"reason {(int)status}"));

        var result = await client.DeleteAsync("abc", "Gmail", "user@example.com");

        Assert.False(result.Deleted);
        Assert.Equal((int)status, result.ErrorCode);
        Assert.Equal($"reason {(int)status}", result.ErrorMessage);
        Assert.Equal(MaxAttempts, handler.Requests.Count);
    }

    [Fact]
    public async Task TransientFailure_ThenSuccess_IsDeleted()
    {
        var (client, handler) = Create(call => call == 1
            ? FakeHandler.Problem(HttpStatusCode.BadGateway, "provider hiccup")
            : new HttpResponseMessage(HttpStatusCode.OK));

        var result = await client.DeleteAsync("abc", "Gmail", "user@example.com");

        Assert.True(result.Deleted);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task NetworkFailure_IsRetried_ThenFailsWithMessage()
    {
        var (client, handler) = Create(_ => throw new HttpRequestException("connection refused"));

        var result = await client.DeleteAsync("abc", "Gmail", "user@example.com");

        Assert.False(result.Deleted);
        Assert.Null(result.ErrorCode);
        Assert.Contains("connection refused", result.ErrorMessage);
        Assert.Equal(MaxAttempts, handler.Requests.Count);
    }

    [Fact]
    public async Task NonJsonErrorBody_UsesBodyText()
    {
        var (client, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("plain text failure") });

        var result = await client.DeleteAsync("abc", "Gmail", "user@example.com");

        Assert.Equal(403, result.ErrorCode);
        Assert.Equal("plain text failure", result.ErrorMessage);
    }

    [Fact]
    public async Task EmptyErrorBody_UsesStatusDescription()
    {
        var (client, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));

        var result = await client.DeleteAsync("abc", "Gmail", "user@example.com");

        Assert.Equal(403, result.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public async Task Request_EscapesIdServiceAndUser()
    {
        var (client, handler) = Create(_ => new HttpResponseMessage(HttpStatusCode.OK));

        await client.DeleteAsync("a/b+c", "Gmail", "user+tag@example.com");

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, request.Method);
        Assert.Equal("http://api.test/api/v1/emails/a%2Fb%2Bc?service=Gmail&userEmail=user%2Btag%40example.com",
            request.RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Failure_IsLoggedOnceWithIdStatusAndDetail()
    {
        var (client, _) = Create(_ => FakeHandler.Problem(HttpStatusCode.Forbidden, "insufficient permission"));

        await client.DeleteAsync("abc", "Gmail", "user@example.com");

        var entry = Assert.Single(_logger.Entries, e => e.Level >= LogLevel.Warning);
        Assert.Contains("abc", entry.Message);
        Assert.Contains("403", entry.Message);
        Assert.Contains("insufficient permission", entry.Message);
    }
}
