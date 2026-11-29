using System.Text.Json;
using MailboxCleaner.Models;

namespace MailboxCleaner.Services;

public class AuditFile
{
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Dictionary<string, AuditRecord> _records = new();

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
                auditFile._records[record.Id] = record;
            }
        }

        return auditFile;
    }

    public bool WasSuccessfullyDeleted(string id) => _records.TryGetValue(id, out var record) && record.Deleted;

    public void RecordResult(string id, DeleteResult result)
    {
        _records[id] = new AuditRecord
        {
            Id = id,
            Deleted = result.Deleted,
            ErrorCode = result.Deleted ? null : result.ErrorCode,
            ErrorMessage = result.Deleted ? null : result.ErrorMessage
        };

        var json = JsonSerializer.Serialize(_records.Values.ToList(), WriteOptions);
        File.WriteAllText(_path, json);
    }
}
