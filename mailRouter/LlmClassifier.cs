using System.Net;
using System.Net.Http.Json;
using HtmlAgilityPack;
using Microsoft.Extensions.Logging;

namespace MailRouter;

public class LlmClassifier
{
    private static readonly HashSet<string> ValidCategories =
        new(StringComparer.OrdinalIgnoreCase) { "spam", "shopping", "news", "personal", "recruiting", "other" };

    private readonly HttpClient _http;
    private readonly string _serviceUrl;
    private readonly string _model;
    private readonly string _promptTemplate;
    private readonly ILogger<LlmClassifier> _logger;

    public LlmClassifier(HttpClient http, string serviceUrl, string model, string promptTemplate,
        ILogger<LlmClassifier> logger)
    {
        _http = http;
        _serviceUrl = serviceUrl.TrimEnd('/');
        _model = model;
        _promptTemplate = promptTemplate;
        _logger = logger;
    }

    public async Task<string> ClassifyAsync(string subject, string body)
    {
        var plainBody = StripHtml(body);
        if (plainBody.Length > 4000)
            plainBody = plainBody[..4000];

        var prompt = _promptTemplate
            .Replace("{{subject}}", subject)
            .Replace("{{body}}", plainBody);

        var request = new ChatRequest(_model, [new("user", prompt)]);

        _logger.LogDebug("LLM request subject={Subject} bodyLen={Len}", subject, plainBody.Length);

        try
        {
            var response = await _http.PostAsJsonAsync($"{_serviceUrl}/chat/completions", request);
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<ChatResponse>();
            var raw = result?.Choices.FirstOrDefault()?.Message.Content?.Trim() ?? string.Empty;
            var word = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLower() ?? string.Empty;
            var category = ValidCategories.Contains(word) ? word : "other";

            _logger.LogDebug("LLM response raw={Raw} resolved={Category}", raw, category);
            return category;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "LLM classification failed for subject={Subject} — defaulting to other", subject);
            return "other";
        }
    }

    private static string StripHtml(string input)
    {
        if (string.IsNullOrWhiteSpace(input) || !input.TrimStart().StartsWith('<'))
            return input;

        try
        {
            var doc = new HtmlDocument();
            doc.LoadHtml(input);
            return WebUtility.HtmlDecode(doc.DocumentNode.InnerText);
        }
        catch
        {
            return input;
        }
    }
}
