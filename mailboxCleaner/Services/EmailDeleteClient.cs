using System.Net;
using System.Text.Json;
using MailboxCleaner.Models;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Retry;

namespace MailboxCleaner.Services;

public class EmailDeleteClient
{
    private readonly HttpClient _httpClient;
    private readonly string _deleteEmailBaseUrl;
    private readonly ILogger _logger;
    private readonly ResiliencePipeline<HttpResponseMessage> _retryPipeline;

    /// <param name="retryDelay">Base delay for exponential backoff between retries (default 1 second).</param>
    public EmailDeleteClient(HttpClient httpClient, string deleteEmailBaseUrl, ILogger logger, TimeSpan? retryDelay = null)
    {
        _httpClient = httpClient;
        _deleteEmailBaseUrl = deleteEmailBaseUrl.EndsWith('/') ? deleteEmailBaseUrl : deleteEmailBaseUrl + "/";
        _logger = logger;

        // Retry only transient failures: network errors, timeouts, rate limiting and server errors.
        // 4xx responses (bad request, auth, permission, conflict) won't succeed on retry.
        _retryPipeline = new ResiliencePipelineBuilder<HttpResponseMessage>()
            .AddRetry(new RetryStrategyOptions<HttpResponseMessage>
            {
                MaxRetryAttempts = 3,
                BackoffType = DelayBackoffType.Exponential,
                Delay = retryDelay ?? TimeSpan.FromSeconds(1),
                ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                    .Handle<HttpRequestException>()
                    .Handle<TaskCanceledException>()
                    .HandleResult(response =>
                        response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
            })
            .Build();
    }

    public async Task<DeleteResult> DeleteAsync(string id, string service, string userEmail)
    {
        var url = $"{_deleteEmailBaseUrl}{Uri.EscapeDataString(id)}" +
                  $"?service={Uri.EscapeDataString(service)}&userEmail={Uri.EscapeDataString(userEmail)}";

        try
        {
            var response = await _retryPipeline.ExecuteAsync(async _ =>
                await _httpClient.DeleteAsync(url));

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _logger.LogInformation("Email {Id} was already deleted (404 Not Found), treating as success", id);
                return DeleteResult.Success;
            }

            if (response.IsSuccessStatusCode)
            {
                return DeleteResult.Success;
            }

            var statusCode = (int)response.StatusCode;
            var detail = await ReadErrorDetailAsync(response);
            _logger.LogError("Failed to delete email {Id}: HTTP {StatusCode} {Detail}", id, statusCode, detail);
            return DeleteResult.Failure(statusCode, detail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete email {Id} after retries: {Detail}", id, ex.Message);
            return DeleteResult.Failure(null, $"Request failed after retries: {ex.Message}");
        }
    }

    /// <summary>The API returns ProblemDetails; use its "detail", else the raw body, else the status description.</summary>
    private static async Task<string> ReadErrorDetailAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();

        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                if (document.RootElement.ValueKind == JsonValueKind.Object &&
                    document.RootElement.TryGetProperty("detail", out var detail) &&
                    detail.ValueKind == JsonValueKind.String)
                {
                    return detail.GetString()!;
                }
            }
            catch (JsonException)
            {
                // Not JSON: fall through to the raw body.
            }

            return body.Trim();
        }

        return $"{(int)response.StatusCode} {response.ReasonPhrase}".Trim();
    }
}
