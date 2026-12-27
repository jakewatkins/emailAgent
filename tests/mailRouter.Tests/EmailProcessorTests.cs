using System.Net;
using System.Text;
using FluentAssertions;
using MailRouter;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MailRouter.Tests;

/// <summary>
/// Classification order: complete address, then domain, then LLM.
/// </summary>
public class EmailProcessorTests : IDisposable
{
    private const string NotListed = """{"category":"","found":false}""";
    private const string NoDomainMatch = """{"message":null,"matches":[]}""";

    private string? _lastBody;
    private readonly string _tempDir = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_tempDir, recursive: true);

    [Fact]
    public async Task KnownAddress_SkipsDomainAndLlm()
    {
        var calls = await ProcessEmailAsync(
            classify: """{"category":"spam","found":true}""",
            matchDomain: """{"message":null,"matches":[{"domain":"b.com","classification":"news"}]}""");

        calls.Should().Equal("/api/list/classify", "/route/spam");
    }

    [Fact]
    public async Task KnownDomain_SkipsLlm_AndDoesNotSaveTheAddress()
    {
        var calls = await ProcessEmailAsync(
            classify: NotListed,
            matchDomain: """{"message":null,"matches":[{"domain":"b.com","classification":"News"}]}""");

        calls.Should().Equal("/api/list/classify", "/api/list/matchDomain", "/route/news");
    }

    [Fact]
    public async Task UnknownAddressAndDomain_AsksLlm_AndSavesTheAddress()
    {
        var calls = await ProcessEmailAsync(classify: NotListed, matchDomain: NoDomainMatch);

        calls.Should().Equal("/api/list/classify", "/api/list/matchDomain", "/v1/chat/completions",
            "/api/list/addToClassification", "/route/spam");
    }

    [Fact]
    public async Task DomainLookupFails_AsksLlm()
    {
        var calls = await ProcessEmailAsync(classify: NotListed, matchDomain: null);

        calls.Should().Equal("/api/list/classify", "/api/list/matchDomain", "/v1/chat/completions",
            "/api/list/addToClassification", "/route/spam");
    }

    [Fact]
    public async Task UnroutedClassification_GoesToDefault_WithItsClassificationInThePayload()
    {
        var calls = await ProcessEmailAsync(classify: """{"category":"shopping","found":true}""", matchDomain: NoDomainMatch);

        calls.Should().Equal("/api/list/classify", "/route/default");
        _lastBody.Should().Contain("\"classification\":\"shopping\"");
    }

    // Processes one email from a@b.com and returns the paths called, in order. The LLM always answers "spam".
    // A null matchDomain makes that call return 500.
    private async Task<List<string>> ProcessEmailAsync(string classify, string? matchDomain)
    {
        File.WriteAllText(Path.Combine(_tempDir, "me-20261220080000.json"),
            """[{"id":"1","from":"Someone <a@b.com>","subject":"Hi","body":"Hello"}]""");

        var handler = new RoutingHandler(path => path switch
        {
            "/api/list/classify" => classify,
            "/api/list/matchDomain" => matchDomain,
            "/v1/chat/completions" => """{"choices":[{"message":{"content":"spam"}}]}""",
            _ => ""
        });
        var http = new HttpClient(handler);
        var settings = new MailRouterSettings
        {
            EmailDirectory = _tempDir,
            ArchiveDirectory = Path.Combine(_tempDir, "archive"),
            Routes =
            [
                new() { Classification = "spam", Url = "http://handlers/route/spam" },
                new() { Classification = "news", Url = "http://handlers/route/news" },
                new() { Classification = "default", Url = "http://handlers/route/default" }
            ]
        };

        await new EmailProcessor(
            settings,
            new AgentServicesClient(http, "http://agentservices/api/list", NullLogger<AgentServicesClient>.Instance),
            new LlmClassifier(http, "http://llm/v1", "model", "{{subject}}", ["spam", "news"], NullLogger<LlmClassifier>.Instance),
            http,
            NullLogger<EmailProcessor>.Instance).ProcessAsync();

        _lastBody = handler.LastBody;
        return handler.Paths;
    }

    private class RoutingHandler(Func<string, string?> respond) : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            var body = respond(path);
            return new HttpResponseMessage(body is null ? HttpStatusCode.InternalServerError : HttpStatusCode.OK)
            {
                Content = new StringContent(body ?? "", Encoding.UTF8, "application/json")
            };
        }
    }
}
