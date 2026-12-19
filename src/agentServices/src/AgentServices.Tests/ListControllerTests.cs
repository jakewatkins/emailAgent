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
    public async Task IsInList_Returns400_WhenListNameInvalid()
    {
        var response = await _client.GetAsync("/api/list/isInList?listName=...&value=foo");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task IsInList_Returns400_WhenListNameHasDot()
    {
        File.WriteAllLines(Path.Combine(_tempDir, "mylist.txt"), ["foo"]);
        var response = await _client.GetAsync("/api/list/isInList?listName=my.list&value=foo");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task IsInList_LowercasesListName()
    {
        File.WriteAllLines(Path.Combine(_tempDir, "test.txt"), ["jake@example.com"]);
        var response = await _client.GetAsync("/api/list/isInList?listName=Test&value=jake@example.com");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        Assert.True(body.GetProperty("found").GetBoolean());
    }

    [Fact]
    public async Task AddToClassification_Returns400_WhenNameEscapesDataDirectory()
    {
        var response = await _client.PostAsync("/api/list/addToClassification?classification=..%2Fx&value=foo", null);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(_tempDir)!, "x.txt")));
        Assert.Empty(Directory.GetFiles(_tempDir));
    }

    [Fact]
    public async Task AddToClassification_LowercasesName()
    {
        var response = await _client.PostAsync("/api/list/addToClassification?classification=Bills&value=a%40example.com", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var file = Assert.Single(Directory.GetFiles(_tempDir));
        Assert.Equal("bills.txt", Path.GetFileName(file));
        Assert.Equal(["a@example.com"], File.ReadAllLines(file));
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

    private static async Task<JsonElement> BodyOf(HttpResponseMessage response) =>
        JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());

    private static string[] StringsIn(JsonElement body, string property) =>
        body.GetProperty(property).EnumerateArray().Select(e => e.GetString()!).ToArray();

    [Fact]
    public async Task AddClassification_Returns200_CreatedThenAlreadyExists()
    {
        var first = await _client.PostAsync("/api/list/addClassification?classification=news", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("created", (await BodyOf(first)).GetProperty("message").GetString());

        File.WriteAllText(Path.Combine(_tempDir, "news.txt"), "a@example.com\n");
        var second = await _client.PostAsync("/api/list/addClassification?classification=news", null);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("already exists", (await BodyOf(second)).GetProperty("message").GetString());
        Assert.Equal("a@example.com\n", File.ReadAllText(Path.Combine(_tempDir, "news.txt")));
    }

    [Fact]
    public async Task AddClassification_CreatesLowercaseFile_ForMixedCaseName()
    {
        var response = await _client.PostAsync("/api/list/addClassification?classification=%20News%20", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("news.txt", Path.GetFileName(Assert.Single(Directory.GetFiles(_tempDir))));
    }

    [Fact]
    public async Task GetClassifications_Returns200_WithSortedNames()
    {
        File.WriteAllText(Path.Combine(_tempDir, "spam.txt"), "");
        File.WriteAllText(Path.Combine(_tempDir, "bills.txt"), "");
        var response = await _client.GetAsync("/api/list/getClassifications");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await BodyOf(response);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("message").ValueKind);
        Assert.Equal(["bills", "spam"], StringsIn(body, "classifications"));
    }

    [Fact]
    public async Task GetClassifications_Returns200_EmptyList_WhenNoClassifications()
    {
        var response = await _client.GetAsync("/api/list/getClassifications");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(StringsIn(await BodyOf(response), "classifications"));
    }

    [Fact]
    public async Task GetClassificationList_Returns200_WithNonBlankLines()
    {
        File.WriteAllText(Path.Combine(_tempDir, "bills.txt"), "a@example.com\n\nb@example.com\n");
        var response = await _client.GetAsync("/api/list/getClassificationList?classification=bills");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await BodyOf(response);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("message").ValueKind);
        Assert.Equal(["a@example.com", "b@example.com"], StringsIn(body, "emails"));
    }

    [Fact]
    public async Task GetClassificationList_Returns200_EmptyList_WhenFileEmpty()
    {
        File.WriteAllText(Path.Combine(_tempDir, "bills.txt"), "");
        var response = await _client.GetAsync("/api/list/getClassificationList?classification=bills");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(StringsIn(await BodyOf(response), "emails"));
    }

    [Fact]
    public async Task GetClassificationList_Returns404_WhenMissing()
    {
        var response = await _client.GetAsync("/api/list/getClassificationList?classification=missing");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await BodyOf(response);
        Assert.Equal("doesn't exist", body.GetProperty("message").GetString());
        Assert.Empty(StringsIn(body, "emails"));
    }

    [Fact]
    public async Task DeleteClassification_Returns200_DeletedThenDoesntExist()
    {
        File.WriteAllText(Path.Combine(_tempDir, "bills.txt"), "a@example.com\n");
        var first = await _client.DeleteAsync("/api/list/deleteClassification?classification=bills");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal("deleted", (await BodyOf(first)).GetProperty("message").GetString());
        Assert.False(File.Exists(Path.Combine(_tempDir, "bills.txt")));

        var second = await _client.DeleteAsync("/api/list/deleteClassification?classification=bills");
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("doesn't exist", (await BodyOf(second)).GetProperty("message").GetString());
    }

    public static TheoryData<string, string> NamedEndpoints => new()
    {
        { "POST", "/api/list/addClassification" },
        { "GET", "/api/list/getClassificationList" },
        { "DELETE", "/api/list/deleteClassification" },
    };

    [Theory]
    [MemberData(nameof(NamedEndpoints))]
    public async Task NewEndpoints_Return400_WithMessage_ForInvalidOrMissingName(string method, string path)
    {
        foreach (var query in new[] { "?classification=..%2Fx", "?classification=a.b", "?classification=", "" })
        {
            var response = await _client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path + query));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.False(string.IsNullOrEmpty((await BodyOf(response)).GetProperty("message").GetString()));
        }
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(_tempDir)!, "x.txt"));
    }

    [Theory]
    [InlineData("POST", "/api/list/addClassification?classification=x")]
    [InlineData("GET", "/api/list/getClassifications")]
    [InlineData("GET", "/api/list/getClassificationList?classification=x")]
    [InlineData("DELETE", "/api/list/deleteClassification?classification=x")]
    [InlineData("GET", "/api/list/matchDomain?domain=amazon.com")]
    public async Task NewEndpoints_Return500_WhenDataDirectoryDoesNotExist(string method, string url)
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
                builder.ConfigureAppConfiguration((_, config) =>
                    config.AddInMemoryCollection(new Dictionary<string, string?> { ["DataDirectory"] = "/nonexistent/path" })));

        var client = factory.CreateClient();
        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url));
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(string.IsNullOrEmpty((await BodyOf(response)).GetProperty("message").GetString()));
    }

    [Fact]
    public async Task MatchDomain_Returns200_WithMatches()
    {
        var domains = Directory.CreateDirectory(Path.Combine(_tempDir, "domains"));
        File.WriteAllLines(Path.Combine(domains.FullName, "shopping.txt"), ["amazon.com"]);
        var response = await _client.GetAsync("/api/list/matchDomain?domain=Marketing.Amazon.com");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            """{"message":null,"matches":[{"domain":"amazon.com","classification":"shopping"}]}""",
            await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task MatchDomain_Returns200_EmptyList_WhenNothingMatches()
    {
        var response = await _client.GetAsync("/api/list/matchDomain?domain=amazon.com");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("""{"message":null,"matches":[]}""", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("?domain=")]
    [InlineData("?domain=com")]
    [InlineData("?domain=user%40amazon.com")]
    [InlineData("?domain=..%2Fx")]
    public async Task MatchDomain_Returns400_WithMessage_ForInvalidOrMissingDomain(string query)
    {
        var response = await _client.GetAsync("/api/list/matchDomain" + query);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(string.IsNullOrEmpty((await BodyOf(response)).GetProperty("message").GetString()));
    }

    [Fact]
    public async Task HandlerFlow_AddListPopulateReadDelete()
    {
        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync("/api/list/addClassification?classification=convoy-1", null)).StatusCode);
        Assert.Contains("convoy-1", StringsIn(await BodyOf(await _client.GetAsync("/api/list/getClassifications")), "classifications"));

        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync("/api/list/addToClassification?classification=convoy-1&value=sender%40example.com", null)).StatusCode);
        Assert.Equal(["sender@example.com"], StringsIn(await BodyOf(await _client.GetAsync("/api/list/getClassificationList?classification=convoy-1")), "emails"));

        var classify = await BodyOf(await _client.GetAsync("/api/list/classify?value=sender%40example.com"));
        Assert.Equal("convoy-1", classify.GetProperty("category").GetString());

        Assert.Equal(HttpStatusCode.OK, (await _client.DeleteAsync("/api/list/deleteClassification?classification=convoy-1")).StatusCode);
        Assert.Empty(StringsIn(await BodyOf(await _client.GetAsync("/api/list/getClassifications")), "classifications"));
    }
}
