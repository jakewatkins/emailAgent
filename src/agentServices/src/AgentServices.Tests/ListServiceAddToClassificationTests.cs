using AgentServices.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentServices.Tests;

public class ListServiceAddToClassificationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly ListService _service;

    public ListServiceAddToClassificationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(_tempDir);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DataDirectory"] = _tempDir })
            .Build();

        _service = new ListService(config, NullLogger<ListService>.Instance);
    }

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    [Fact]
    public void AddToClassification_CreatesFile_WhenMissing()
    {
        _service.AddToClassification("new-list", "first@example.com");

        var filePath = Path.Combine(_tempDir, "new-list.txt");
        Assert.True(File.Exists(filePath));
        Assert.Equal(["first@example.com"], File.ReadAllLines(filePath));
    }

    [Fact]
    public void AddToClassification_AppendsValue_WhenFileAlreadyEndsWithNewLine()
    {
        var filePath = Path.Combine(_tempDir, "existing.txt");
        File.WriteAllText(filePath, $"existing@example.com{Environment.NewLine}");

        _service.AddToClassification("existing", "next@example.com");

        Assert.Equal(["existing@example.com", "next@example.com"], File.ReadAllLines(filePath));
    }

    [Fact]
    public void AddToClassification_AddsMissingTrailingNewLine_BeforeAppending()
    {
        var filePath = Path.Combine(_tempDir, "existing.txt");
        File.WriteAllText(filePath, "existing@example.com");

        _service.AddToClassification("existing", "next@example.com");

        Assert.Equal(["existing@example.com", "next@example.com"], File.ReadAllLines(filePath));
    }

    [Fact]
    public void AddToClassification_ThrowsInvalidOperationException_WhenFileCannotBeCreated()
    {
        var conflictingPath = Path.Combine(_tempDir, "conflict.txt");
        Directory.CreateDirectory(conflictingPath);

        Assert.Throws<InvalidOperationException>(() => _service.AddToClassification("conflict", "value"));
    }
}
