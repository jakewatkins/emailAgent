using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using AgentServices.Models;

namespace AgentServices.Tests;

public class ListControllerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public ListControllerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(_tempDir);

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
                builder.ConfigureAppConfiguration((_, config) =>
                    config.AddInMemoryCollection(new Dictionary<string, string?> { ["DataDirectory"] = _tempDir })));

        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        Directory.Delete(_tempDir, recursive: true);
    }

    [Fact]
    public async Task IsInList_Returns200_FoundTrue_WhenValueInList()
    {
        File.WriteAllLines(Path.Combine(_tempDir, "test.txt"), ["jake@example.com"]);
        var response = await _client.GetAsync("/api/list/isInList?listName=test&value=jake@example.com");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        Assert.True(body.GetProperty("found").GetBoolean());
    }

    [Fact]
    public async Task IsInList_Returns200_FoundFalse_WhenValueNotInList()
    {
        File.WriteAllLines(Path.Combine(_tempDir, "test.txt"), ["jake@example.com"]);
        var response = await _client.GetAsync("/api/list/isInList?listName=test&value=other@example.com");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        Assert.False(body.GetProperty("found").GetBoolean());
    }

    [Fact]
    public async Task IsInList_Returns404_WhenListFileDoesNotExist()
    {
        var response = await _client.GetAsync("/api/list/isInList?listName=nonexistent&value=foo");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task IsInList_Returns400_WhenListNameMissing()
    {
        var response = await _client.GetAsync("/api/list/isInList?value=foo");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task IsInList_Returns400_WhenValueMissing()
    {
        var response = await _client.GetAsync("/api/list/isInList?listName=test&value=");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task IsInList_Returns400_WhenListNameEmptyAfterSanitization()
    {
        var response = await _client.GetAsync("/api/list/isInList?listName=...&value=foo");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task IsInList_Returns500_WhenDataDirectoryDoesNotExist()
    {
        var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
                builder.ConfigureAppConfiguration((_, config) =>
                    config.AddInMemoryCollection(new Dictionary<string, string?> { ["DataDirectory"] = "/nonexistent/path" })));

        var client = factory.CreateClient();
        var response = await client.GetAsync("/api/list/isInList?listName=test&value=foo");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task Classify_Returns200_FoundTrue_WhenValueInList()
    {
        File.WriteAllLines(Path.Combine(_tempDir, "Bills.txt"), ["no.reply.alerts@chase.com"]);
        var response = await _client.GetAsync("/api/list/classify?value=no.reply.alerts%40chase.com");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var classification = JsonSerializer.Deserialize<ClassifyResult>(await response.Content.ReadAsStringAsync(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(classification);
        Assert.True(classification!.Found);
        Assert.Equal("Bills", classification!.Category);
    }
 
    [Fact]
    public async Task Classify_Returns200_FoundFalse_WhenValueNotInAnyList()
    {
        File.WriteAllLines(Path.Combine(_tempDir, "Bills.txt"), ["no.reply.alerts@chase.com"]);
        var response = await _client.GetAsync("/api/list/classify?value=nonexistent@example.com");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var classification = JsonSerializer.Deserialize<ClassifyResult>(await response.Content.ReadAsStringAsync(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(classification);
        Assert.False(classification!.Found);
        Assert.True(string.IsNullOrEmpty(classification!.Category));
    }

    [Fact]
    public async Task Classify_Returns400_WhenValueMissing()
    {
        var response = await _client.GetAsync("/api/list/classify?value=");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Classify_Returns500_WhenDataDirectoryDoesNotExist()
    {
        var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
                builder.ConfigureAppConfiguration((_, config) =>
                    config.AddInMemoryCollection(new Dictionary<string, string?> { ["DataDirectory"] = "yuup yuyp" })));

        var client = factory.CreateClient();
        var response = await client.GetAsync("/api/list/classify?value=foo");
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }
}
