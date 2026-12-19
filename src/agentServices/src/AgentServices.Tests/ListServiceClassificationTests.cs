using AgentServices.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentServices.Tests;

public class ListServiceClassificationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly ListService _service;

    public ListServiceClassificationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(_tempDir);
        _service = CreateService(_tempDir);
    }

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    private static ListService CreateService(string dataDirectory)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DataDirectory"] = dataDirectory })
            .Build();
        return new ListService(config, NullLogger<ListService>.Instance);
    }

    private string PathFor(string name) => Path.Combine(_tempDir, $"{name}.txt");

    [Fact]
    public void AddClassification_CreatesEmptyFile()
    {
        Assert.True(_service.AddClassification("news"));
        Assert.True(File.Exists(PathFor("news")));
        Assert.Equal(0, new FileInfo(PathFor("news")).Length);
    }

    [Fact]
    public void AddClassification_LeavesExistingFileUntouched()
    {
        File.WriteAllText(PathFor("news"), "a@example.com\n");
        Assert.False(_service.AddClassification("news"));
        Assert.Equal("a@example.com\n", File.ReadAllText(PathFor("news")));
    }

    [Fact]
    public void GetClassifications_ReturnsSortedNamesOfTxtFilesOnly()
    {
        File.WriteAllText(PathFor("spam"), "");
        File.WriteAllText(PathFor("bills"), "");
        File.WriteAllText(PathFor("news"), "");
        File.WriteAllText(Path.Combine(_tempDir, "notes.md"), "");

        Assert.Equal(["bills", "news", "spam"], _service.GetClassifications());
    }

    [Fact]
    public void GetClassifications_ReturnsEmpty_WhenNoFiles()
    {
        Assert.Empty(_service.GetClassifications());
    }

    [Fact]
    public void GetClassificationList_ReturnsNonBlankLinesAsWritten()
    {
        File.WriteAllText(PathFor("bills"), "a@example.com\n\n  B@Example.com \n   \nc@example.com\na@example.com");
        Assert.Equal(["a@example.com", "  B@Example.com ", "c@example.com", "a@example.com"], _service.GetClassificationList("bills"));
    }

    [Fact]
    public void GetClassificationList_ReturnsEmpty_WhenFileEmpty()
    {
        File.WriteAllText(PathFor("bills"), "");
        var list = _service.GetClassificationList("bills");
        Assert.NotNull(list);
        Assert.Empty(list);
    }

    [Fact]
    public void GetClassificationList_ReturnsNull_WhenMissing()
    {
        Assert.Null(_service.GetClassificationList("missing"));
    }

    [Fact]
    public void DeleteClassification_RemovesFile()
    {
        File.WriteAllText(PathFor("bills"), "a@example.com\n");
        Assert.True(_service.DeleteClassification("bills"));
        Assert.False(File.Exists(PathFor("bills")));
    }

    [Fact]
    public void DeleteClassification_ReturnsFalse_WhenMissing()
    {
        Assert.False(_service.DeleteClassification("missing"));
    }

    [Fact]
    public void AllOperations_Throw_WhenDataDirectoryMissing()
    {
        var service = CreateService(Path.Combine(_tempDir, "does-not-exist"));
        Assert.Throws<DirectoryNotFoundException>(() => service.AddClassification("x"));
        Assert.Throws<DirectoryNotFoundException>(() => service.GetClassifications());
        Assert.Throws<DirectoryNotFoundException>(() => service.GetClassificationList("x"));
        Assert.Throws<DirectoryNotFoundException>(() => service.DeleteClassification("x"));
    }
}
