using System.Text.Json.Serialization;

namespace MailboxCleaner.Models;

public class AuditRecord
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("deleted")]
    public bool Deleted { get; set; }
}
