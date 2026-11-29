using System.Text.Json;
using MailboxCleaner.Models;
using MailboxCleaner.Services;

namespace mailboxCleaner.Tests;

public class AuditFileTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"audit-test-{Guid.NewGuid():N}");
    private string AuditPath => Path.Combine(_directory, "emails-deleted.json");

    public AuditFileTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void Failure_IsPersistedWithErrorCodeAndMessage()
    {
        var audit = AuditFile.Load(AuditPath);
        audit.RecordResult("ok-1", DeleteResult.Success);
        audit.RecordResult("bad-1", DeleteResult.Failure(403, "insufficient permission"));

        var reloaded = AuditFile.Load(AuditPath);
        Assert.True(reloaded.WasSuccessfullyDeleted("ok-1"));
        Assert.False(reloaded.WasSuccessfullyDeleted("bad-1"));

        var json = JsonDocument.Parse(File.ReadAllText(AuditPath)).RootElement;
        var bad = json.EnumerateArray().Single(e => e.GetProperty("id").GetString() == "bad-1");
        Assert.False(bad.GetProperty("deleted").GetBoolean());
        Assert.Equal(403, bad.GetProperty("errorCode").GetInt32());
        Assert.Equal("insufficient permission", bad.GetProperty("errorMessage").GetString());

        // Success records keep the original compact shape.
        var ok = json.EnumerateArray().Single(e => e.GetProperty("id").GetString() == "ok-1");
        Assert.False(ok.TryGetProperty("errorCode", out _));
        Assert.False(ok.TryGetProperty("errorMessage", out _));
    }

    [Fact]
    public void OldFormatFile_LoadsAndIsPreserved()
    {
        File.WriteAllText(AuditPath, """[{"id":"a","deleted":true},{"id":"b","deleted":false}]""");

        var audit = AuditFile.Load(AuditPath);
        Assert.True(audit.WasSuccessfullyDeleted("a"));
        Assert.False(audit.WasSuccessfullyDeleted("b"));

        audit.RecordResult("c", DeleteResult.Failure(null, "connection refused"));

        var ids = JsonDocument.Parse(File.ReadAllText(AuditPath)).RootElement
            .EnumerateArray().Select(e => e.GetProperty("id").GetString()).ToList();
        Assert.Equal(new[] { "a", "b", "c" }, ids);
    }

    [Fact]
    public void RetrySuccess_ClearsPreviousError()
    {
        var audit = AuditFile.Load(AuditPath);
        audit.RecordResult("x", DeleteResult.Failure(502, "provider hiccup"));
        audit.RecordResult("x", DeleteResult.Success);

        var record = JsonDocument.Parse(File.ReadAllText(AuditPath)).RootElement.EnumerateArray().Single();
        Assert.True(record.GetProperty("deleted").GetBoolean());
        Assert.False(record.TryGetProperty("errorCode", out _));
        Assert.True(AuditFile.Load(AuditPath).WasSuccessfullyDeleted("x"));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
