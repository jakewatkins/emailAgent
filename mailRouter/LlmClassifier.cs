using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Microsoft.Extensions.Logging;

namespace MailRouter;

public class LlmClassifier
{
    private static readonly Regex WordRegex = new(@"[a-z]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);

    private readonly HttpClient _http;
    private readonly string _serviceUrl;
    private readonly string _model;
    private readonly string _promptTemplate;
    private readonly HashSet<string> _classifications;
    private readonly ILogger<LlmClassifier> _logger;

    public LlmClassifier(HttpClient http, string serviceUrl, string model, string promptTemplate,
        IEnumerable<string> classifications, ILogger<LlmClassifier> logger)
    {
        _http = http;
        _serviceUrl = serviceUrl.TrimEnd('/');
        _model = model;
        _promptTemplate = promptTemplate;
        _classifications = new HashSet<string>(classifications, StringComparer.OrdinalIgnoreCase);
        _logger = logger;
    }

    public async Task<string> ClassifyAsync(string subject, string body)
    {
        var plainBody = StripHtml(body);
        if (plainBody.Length > 4000)
            plainBody = plainBody[..4000];

        var prompt = _promptTemplate
            .Replace("{{classifications}}", string.Join(", ", _classifications))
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
            var category = ParseClassification(raw);

            _logger.LogDebug("LLM response raw={Raw} resolved={Category}", raw, category);
            return category;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "LLM classification failed for subject={Subject} — defaulting to other", subject);
            return "other";
        }
    }

    // Takes the first word in the response that is a configured classification, so replies like
    // "Spam.", "**spam**", "Classification: spam" or "spam\nThis email..." all resolve to "spam".
    private string ParseClassification(string raw)
    {
        var match = WordRegex.Matches(raw)
            .Select(m => m.Value.ToLowerInvariant())
            .FirstOrDefault(_classifications.Contains);
        return match ?? "other";
    }

    private static string StripHtml(string input)
    {
        if (string.IsNullOrWhiteSpace(input) || !input.TrimStart().StartsWith('<'))
            return input;

        try
        {
            var doc = new HtmlDocument();
            doc.LoadHtml(input);

            // Drop non-visible content (CSS, scripts, head metadata, Outlook conditional comments) before taking the text
            var hidden = doc.DocumentNode.SelectNodes("//head|//style|//script|//comment()");
            if (hidden != null)
                foreach (var node in hidden)
                    node.Remove();

            // Join text nodes with spaces so adjacent block elements don't run together
            var textNodes = doc.DocumentNode.SelectNodes("//text()");
            var text = textNodes == null
                ? string.Empty
                : WebUtility.HtmlDecode(string.Join(" ", textNodes.Select(n => n.InnerText)));
            return WhitespaceRegex.Replace(text, " ").Trim();
        }
        catch
        {
            return input;
        }
    }
}
