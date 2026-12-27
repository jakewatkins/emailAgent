using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using NewRelic.Api.Agent;

namespace MailRouter;

public class EmailProcessor
{
    private static readonly Regex BracketAddressRegex = new(@"<([^>]+)>", RegexOptions.Compiled);
    private static readonly Regex BareAddressRegex = new(@"[\w._%+\-]+@[\w.\-]+\.[a-z]{2,}", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    // Matches emailAgent's output: {mailbox with '@' and '.' removed}-{yyyyMMddHHmmss}.json (see src/emailAgent/Program.cs)
    private static readonly Regex EmailFileNameRegex = new(@"^[^.]+-\d{14}\.json$", RegexOptions.Compiled);

    private readonly MailRouterSettings _settings;
    private readonly AgentServicesClient _agentServices;
    private readonly LlmClassifier _llmClassifier;
    private readonly HttpClient _http;
    private readonly ILogger<EmailProcessor> _logger;
    private readonly Dictionary<string, string> _routeMap;

    public EmailProcessor(
        MailRouterSettings settings,
        AgentServicesClient agentServices,
        LlmClassifier llmClassifier,
        HttpClient http,
        ILogger<EmailProcessor> logger)
    {
        _settings = settings;
        _agentServices = agentServices;
        _llmClassifier = llmClassifier;
        _http = http;
        _logger = logger;
        _routeMap = settings.Routes.ToDictionary(
            r => r.Classification.ToLower(),
            r => r.Url,
            StringComparer.OrdinalIgnoreCase);
    }

    public async Task ProcessAsync()
    {
        Directory.CreateDirectory(_settings.ArchiveDirectory);

        var files = Directory.GetFiles(_settings.EmailDirectory, "*.json")
            .Where(f => EmailFileNameRegex.IsMatch(Path.GetFileName(f)))
            .ToArray();
        _logger.LogInformation("Found {Count} email file(s) to process in {Dir}", files.Length, _settings.EmailDirectory);

        foreach (var file in files)
            await ProcessFileAsync(file);

        _logger.LogInformation("Processing complete");
    }

    private async Task ProcessFileAsync(string filePath)
    {
        var fileName = Path.GetFileName(filePath);
        _logger.LogInformation("Processing file: {File}", fileName);

        List<EmailMessage> emails;
        try
        {
            var json = await File.ReadAllTextAsync(filePath);
            emails = JsonSerializer.Deserialize<List<EmailMessage>>(json) ?? [];
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to parse {File} — skipping (file will not be archived)", fileName);
            return;
        }

        _logger.LogInformation("{Count} emails in {File}", emails.Count, fileName);

        for (var i = 0; i < emails.Count; i++)
        {
            var email = emails[i];
            _logger.LogInformation("[{Index}/{Total}] id={Id} from={From}", i + 1, emails.Count, email.Id, email.From);
            try
            {
                await ProcessEmailAsync(email);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error processing email {Id} — continuing", email.Id);
            }
        }

        ArchiveFile(filePath);
    }

    private async Task ProcessEmailAsync(EmailMessage email)
    {
        var senderAddress = ExtractAddress(email.From);

        // Step 1: classify via AgentServices (complete address, then domain), fall back to LLM
        var classification = await _agentServices.ClassifyAsync(senderAddress);
        var source = "ListService";

        if (string.IsNullOrEmpty(classification))
        {
            classification = await _agentServices.ClassifyByDomainAsync(senderAddress);
            source = "DomainList";
        }

        if (string.IsNullOrEmpty(classification))
        {
            classification = await _llmClassifier.ClassifyAsync(email.Subject, email.Body);
            source = "LLM";

            if (!string.Equals(classification, "other", StringComparison.OrdinalIgnoreCase))
                await _agentServices.AddToClassificationAsync(senderAddress, classification);
        }

        _logger.LogInformation("  classification={Classification} source={Source}", classification, source);

        // Step 2: resolve route
        if (!_routeMap.TryGetValue(classification, out var routeUrl) &&
            !_routeMap.TryGetValue("default", out routeUrl))
        {
            _logger.LogError("  No route for '{Classification}' and no default — skipping email {Id}", classification, email.Id);
            return;
        }

        // Step 3: dispatch
        _logger.LogInformation("  dispatching to {Url}", routeUrl);
        try
        {
            email.Classification = classification;
            var payload = JsonSerializer.Serialize(email);
            var content = new StringContent(payload, Encoding.UTF8, "application/json");
            var response = await _http.PostAsync(routeUrl, content);
            var responseBody = await response.Content.ReadAsStringAsync();

            if (response.IsSuccessStatusCode)
                _logger.LogInformation("  dispatch OK: {Status}", (int)response.StatusCode);
            else
                _logger.LogError("  dispatch failed: {Status} — {Body}", (int)response.StatusCode, responseBody);

            RecordNewRelicEvent(email.Id, senderAddress, classification, source, routeUrl, (int)response.StatusCode);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "  HTTP dispatch failed to {Url} for email {Id}", routeUrl, email.Id);
        }
    }

    private static string ExtractAddress(string from)
    {
        var bracketMatch = BracketAddressRegex.Match(from);
        if (bracketMatch.Success)
            return bracketMatch.Groups[1].Value.Trim().ToLower();

        var emailMatch = BareAddressRegex.Match(from);
        return emailMatch.Success ? emailMatch.Value.ToLower() : from.Trim().ToLower();
    }

    private void ArchiveFile(string filePath)
    {
        var dest = Path.Combine(_settings.ArchiveDirectory, Path.GetFileName(filePath));
        try
        {
            File.Move(filePath, dest, overwrite: true);
            _logger.LogInformation("Archived {File}", Path.GetFileName(filePath));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to archive {File}", Path.GetFileName(filePath));
        }
    }

    [Transaction]
    private static void RecordNewRelicEvent(string emailId, string from, string classification,
        string source, string routeUrl, int statusCode)
    {
        NewRelic.Api.Agent.NewRelic.RecordCustomEvent("EmailProcessed", new Dictionary<string, object>
        {
            ["emailId"] = emailId,
            ["from"] = from,
            ["classification"] = classification,
            ["classificationSource"] = source,
            ["routeUrl"] = routeUrl,
            ["statusCode"] = statusCode
        });
    }
}
