using System.Net.Http.Json;
using Microsoft.Extensions.Logging;

namespace MailRouter;

public class AgentServicesClient
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly ILogger<AgentServicesClient> _logger;

    public AgentServicesClient(HttpClient http, string baseUrl, ILogger<AgentServicesClient> logger)
    {
        _http = http;
        _baseUrl = baseUrl.TrimEnd('/') + '/';
        _logger = logger;
    }

    public async Task<string?> ClassifyAsync(string emailAddress)
    {
        try
        {
            var url = $"{_baseUrl}classify?value={Uri.EscapeDataString(emailAddress)}";
            var response = await _http.GetAsync(url);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("AgentServices classify returned {Status} for {Address}", (int)response.StatusCode, emailAddress);
                return null;
            }

            // Classify always returns 200 with { category, found }; an unknown sender has found = false
            var result = await response.Content.ReadFromJsonAsync<ClassifyResponse>();
            return result is { Found: true } && !string.IsNullOrWhiteSpace(result.Category) ? result.Category : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "AgentServices classify failed for {Address} — falling through to LLM", emailAddress);
            return null;
        }
    }

    public async Task AddToClassificationAsync(string emailAddress, string classification)
    {
        try
        {
            var url = $"{_baseUrl}addToClassification?value={Uri.EscapeDataString(emailAddress)}&classification={Uri.EscapeDataString(classification)}";
            var response = await _http.PostAsync(url, content: null);

            if (!response.IsSuccessStatusCode)
                _logger.LogWarning("AgentServices addToClassification returned {Status} for {Address}/{Classification}",
                    (int)response.StatusCode, emailAddress, classification);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "AgentServices addToClassification failed for {Address}/{Classification} — continuing",
                emailAddress, classification);
        }
    }

    private record ClassifyResponse(string? Category, bool Found);
}
