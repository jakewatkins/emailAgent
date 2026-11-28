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

    public EmailDeleteClient(HttpClient httpClient, string deleteEmailBaseUrl, ILogger logger)
    {
        _httpClient = httpClient;
        _deleteEmailBaseUrl = deleteEmailBaseUrl.EndsWith('/') ? deleteEmailBaseUrl : deleteEmailBaseUrl + "/";
        _logger = logger;

        _retryPipeline = new ResiliencePipelineBuilder<HttpResponseMessage>()
            .AddRetry(new RetryStrategyOptions<HttpResponseMessage>
            {
                MaxRetryAttempts = 3,
                BackoffType = DelayBackoffType.Exponential,
                Delay = TimeSpan.FromSeconds(1),
                ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                    .Handle<HttpRequestException>()
                    .Handle<TaskCanceledException>()
                    .HandleResult(response => (int)response.StatusCode >= 500)
            })
            .Build();
    }

    public async Task<bool> DeleteAsync(string id, string service, string userEmail)
    {
        var url = $"{_deleteEmailBaseUrl}{Uri.EscapeDataString(id)}" +
                  $"?service={Uri.EscapeDataString(service)}&userEmail={Uri.EscapeDataString(userEmail)}";

        try
        {
            var response = await _retryPipeline.ExecuteAsync(async _ =>
                await _httpClient.DeleteAsync(url));

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                _logger.LogInformation("Email {Id} was already deleted (404 Not Found), treating as success", id);
                return true;
            }

            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            _logger.LogError("Failed to delete email {Id}: HTTP {StatusCode}", id, (int)response.StatusCode);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete email {Id} after retries", id);
            return false;
        }
    }
}
