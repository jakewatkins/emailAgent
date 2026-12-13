using AgentServices.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentServices.Tests;

public class ListServiceSearchTests : IDisposable
{
    private readonly string _tempDir;
    private readonly ListService _service;

    public ListServiceSearchTests()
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
    public void Search_ReturnsTrue_ExactMatch()
    {
        File.WriteAllLines(Path.Combine(_tempDir, "test.txt"), ["jake@example.com"]);
        Assert.True(_service.Search("test", "jake@example.com"));
    }

    [Fact]
    public void Search_ReturnsTrue_CaseInsensitiveMatch()
    {
        File.WriteAllLines(Path.Combine(_tempDir, "test.txt"), ["jake@example.com"]);
        Assert.True(_service.Search("test", "JAKE@EXAMPLE.COM"));
    }

    [Fact]
    public void Search_ReturnsFalse_ValueNotInFile()
    {
        File.WriteAllLines(Path.Combine(_tempDir, "test.txt"), ["jake@example.com"]);
        Assert.False(_service.Search("test", "other@example.com"));
    }

    [Fact]
    public void Search_ReturnsNull_FileDoesNotExist()
    {
        Assert.Null(_service.Search("nonexistent", "jake@example.com"));
    }
}
