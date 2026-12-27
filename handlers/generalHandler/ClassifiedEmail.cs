using System.Text.Json.Serialization;
using EmailAgent.Entities;

namespace GeneralHandler;

/// <summary>
/// An email as mailRouter posts it, with the classification it was routed by.
/// </summary>
public class ClassifiedEmail : Email
{
    [JsonPropertyName("classification")]
    public string Classification { get; set; } = string.Empty;
}
