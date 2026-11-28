using System.Text.Json;
using MailboxCleaner.Models;

namespace MailboxCleaner.Services;

public class AuditFile
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Dictionary<string, bool> _records = new();

    private AuditFile(string path)
    {
        _path = path;
    }

    public static AuditFile Load(string path)
    {
        var auditFile = new AuditFile(path);

        if (File.Exists(path))
        {
            var json = File.ReadAllText(path);
            var records = JsonSerializer.Deserialize<List<AuditRecord>>(json) ?? new List<AuditRecord>();
            foreach (var record in records)
            {
                auditFile._records[record.Id] = record.Deleted;
            }
        }

        return auditFile;
    }

    public bool WasSuccessfullyDeleted(string id) => _records.TryGetValue(id, out var deleted) && deleted;

    public void RecordResult(string id, bool deleted)
    {
        _records[id] = deleted;

        var records = _records.Select(kvp => new AuditRecord { Id = kvp.Key, Deleted = kvp.Value }).ToList();
        var json = JsonSerializer.Serialize(records, WriteOptions);
        File.WriteAllText(_path, json);
    }
}
