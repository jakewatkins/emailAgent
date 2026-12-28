using System.Net;
using System.Text;
using FluentAssertions;
using MailRouter;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MailRouter.Tests;

/// <summary>
/// AgentServices' classify always returns 200 with {"category": "...", "found": bool}; see
/// src/agentServices ListController.Classify.
/// </summary>
public class AgentServicesClientTests
{
    private static AgentServicesClient Client(HttpStatusCode status, string body, List<HttpRequestMessage>? requests = null) =>
        new(new HttpClient(new StubHandler(status, body, requests)), "http://agentservices/api/list",
            NullLogger<AgentServicesClient>.Instance);

    [Fact]
    public async Task Classify_KnownSender_ReturnsCategory()
    {
        var client = Client(HttpStatusCode.OK, """{"category":"spam","found":true}""");

        (await client.ClassifyAsync("a@b.com")).Should().Be("spam");
    }

    [Fact]
    public async Task Classify_UnknownSender_ReturnsNullSoTheLlmIsAsked()
    {
        var client = Client(HttpStatusCode.OK, """{"category":"","found":false}""");

        (await client.ClassifyAsync("a@b.com")).Should().BeNull();
    }

    [Fact]
    public async Task Classify_FoundButEmptyCategory_ReturnsNull()
    {
        var client = Client(HttpStatusCode.OK, """{"category":"","found":true}""");

        (await client.ClassifyAsync("a@b.com")).Should().BeNull();
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Classify_ErrorStatus_ReturnsNull(HttpStatusCode status)
    {
        var client = Client(status, "");

        (await client.ClassifyAsync("a@b.com")).Should().BeNull();
    }

    [Fact]
    public async Task Classify_UnreadableBody_ReturnsNull()
    {
        var client = Client(HttpStatusCode.OK, "not json");

        (await client.ClassifyAsync("a@b.com")).Should().BeNull();
    }

    [Fact]
    public async Task Classify_SendsEscapedAddressToClassify()
    {
        var requests = new List<HttpRequestMessage>();
        var client = Client(HttpStatusCode.OK, """{"category":"","found":false}""", requests);

        await client.ClassifyAsync("a+b@c.com");

        requests.Should().ContainSingle()
            .Which.RequestUri!.AbsoluteUri.Should().Be("http://agentservices/api/list/classify?value=a%2Bb%40c.com");
    }

    [Fact]
    public async Task ClassifyByDomain_ReturnsFirstMatch()
    {
        var client = Client(HttpStatusCode.OK, """
            {"message":null,"matches":[{"domain":"mail.zapier.com","classification":"other"},{"domain":"zapier.com","classification":"news"}]}
            """);

        (await client.ClassifyByDomainAsync("a@mail.zapier.com")).Should().Be("other");
    }

    [Fact]
    public async Task ClassifyByDomain_NoMatches_ReturnsNull()
    {
        var client = Client(HttpStatusCode.OK, """{"message":null,"matches":[]}""");

        (await client.ClassifyByDomainAsync("a@b.com")).Should().BeNull();
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.BadRequest, """{"message":"domain is missing or invalid"}""")]
    [InlineData(HttpStatusCode.InternalServerError, """{"message":"internal error"}""")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "{}")]
    public async Task ClassifyByDomain_ErrorOrUnreadableBody_ReturnsNull(HttpStatusCode status, string body)
    {
        (await Client(status, body).ClassifyByDomainAsync("a@b.com")).Should().BeNull();
    }

    [Fact]
    public async Task ClassifyByDomain_SendsOnlyTheDomain()
    {
        var requests = new List<HttpRequestMessage>();
        var client = Client(HttpStatusCode.OK, """{"message":null,"matches":[]}""", requests);

        await client.ClassifyByDomainAsync("a+b@mail.c.com");

        requests.Should().ContainSingle()
            .Which.RequestUri!.AbsoluteUri.Should().Be("http://agentservices/api/list/matchDomain?domain=mail.c.com");
    }

    [Theory]
    [InlineData("")]
    [InlineData("undisclosed sender")]
    [InlineData("a@")]
    public async Task ClassifyByDomain_AddressWithoutDomain_ReturnsNullWithoutCallingTheService(string address)
    {
        var requests = new List<HttpRequestMessage>();

        (await Client(HttpStatusCode.OK, "{}", requests).ClassifyByDomainAsync(address)).Should().BeNull();

        requests.Should().BeEmpty();
    }

    [Fact]
    public async Task AddToClassification_PostsAddressAndClassification()
    {
        var requests = new List<HttpRequestMessage>();
        var client = Client(HttpStatusCode.OK, "", requests);

        await client.AddToClassificationAsync("a@b.com", "bills");

        var request = requests.Should().ContainSingle().Subject;
        request.Method.Should().Be(HttpMethod.Post);
        request.RequestUri!.AbsoluteUri.Should()
            .Be("http://agentservices/api/list/addToClassification?value=a%40b.com&classification=bills");
    }

    private class StubHandler(HttpStatusCode status, string body, List<HttpRequestMessage>? requests) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            requests?.Add(request);
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }
}
