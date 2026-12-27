using System.Text.Json.Serialization;

namespace MailRouter;

public class EmailMessage
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("service")]
    public string Service { get; set; } = string.Empty;

    [JsonPropertyName("mailbox")]
    public string Mailbox { get; set; } = string.Empty;

    // Set by mailRouter before dispatch so handlers know how the email was classified
    [JsonPropertyName("classification")]
    public string Classification { get; set; } = string.Empty;

    [JsonPropertyName("from")]
    public string From { get; set; } = string.Empty;

    [JsonPropertyName("to")]
    public List<string> To { get; set; } = [];

    [JsonPropertyName("cc")]
    public List<string> Cc { get; set; } = [];

    [JsonPropertyName("bcc")]
    public List<string> Bcc { get; set; } = [];

    [JsonPropertyName("sentDateTime")]
    public string SentDateTime { get; set; } = string.Empty;

    [JsonPropertyName("subject")]
    public string Subject { get; set; } = string.Empty;

    [JsonPropertyName("body")]
    public string Body { get; set; } = string.Empty;

    [JsonPropertyName("attachments")]
    public List<object> Attachments { get; set; } = [];
}

public class MailRouterSettings
{
    public string EmailDirectory { get; set; } = string.Empty;
    public string ArchiveDirectory { get; set; } = string.Empty;
    public string AgentServicesUrl { get; set; } = string.Empty;
    public string LLMServiceUrl { get; set; } = string.Empty;
    public string LLMModel { get; set; } = string.Empty;
    public string PromptTemplate { get; set; } = string.Empty;
    public List<string> Classifications { get; set; } = [];
    public List<RouteConfig> Routes { get; set; } = [];
}

public class RouteConfig
{
    public string Classification { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
}

// OpenAI-compatible chat completions API models
internal record ChatRequest(
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("messages")] List<ChatMessage> Messages,
    [property: JsonPropertyName("max_tokens")] int MaxTokens = 10,
    [property: JsonPropertyName("temperature")] float Temperature = 0);

internal record ChatMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string Content);

internal record ChatResponse(
    [property: JsonPropertyName("choices")] List<ChatChoice> Choices);

internal record ChatChoice(
    [property: JsonPropertyName("message")] ChatChoiceMessage Message);

internal record ChatChoiceMessage(
    [property: JsonPropertyName("content")] string Content);
