using AgentServices.Models;
using AgentServices.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentServices.Tests;

public class ListServiceDomainTests : IDisposable
{
    private readonly string _tempDir;
    private readonly ListService _service;

    public ListServiceDomainTests()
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

    private void WriteDomains(string classification, params string[] lines)
    {
        var dir = Directory.CreateDirectory(Path.Combine(_tempDir, "domains"));
        File.WriteAllLines(Path.Combine(dir.FullName, $"{classification}.txt"), lines);
    }

    [Theory]
    [InlineData("amazon.com", "amazon.com")]
    [InlineData("  Marketing.Amazon.COM ", "marketing.amazon.com")]
    [InlineData("e-offers.dominos.com", "e-offers.dominos.com")]
    public void TryNormalizeDomain_AcceptsValidDomains(string raw, string expected)
    {
        Assert.True(ListService.TryNormalizeDomain(raw, out var domain));
        Assert.Equal(expected, domain);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("com")]
    [InlineData(".com")]
    [InlineData("amazon.com.")]
    [InlineData("amazon..com")]
    [InlineData("user@amazon.com")]
    [InlineData("../x")]
    public void TryNormalizeDomain_RejectsInvalidDomains(string? raw) =>
        Assert.False(ListService.TryNormalizeDomain(raw, out _));

    [Theory]
    [InlineData("amazon.com", "amazon.com", true)]
    [InlineData("amazon.com", "marketing.amazon.com", true)]
    [InlineData("amazon.com", "a.b.amazon.com", true)]
    [InlineData("Amazon.COM", "marketing.amazon.com", true)]
    [InlineData("amazon.com", "notamazon.com", false)]
    [InlineData("amazon.com", "amazon.com.example.net", false)]
    [InlineData("amazon.com", "amazon.co.uk", false)]
    [InlineData("mail.zapier.com", "zapier.com", false)]
    public void MatchDomain_MatchesSameDomainAndSubdomains(string entry, string domain, bool expected)
    {
        WriteDomains("shopping", entry);
        Assert.Equal(expected, _service.MatchDomain(domain).Count == 1);
    }

    [Fact]
    public void MatchDomain_ReturnsMostSpecificFirst_ThenByClassification()
    {
        WriteDomains("a-news", "zapier.com");
        WriteDomains("spam", "mail.zapier.com");
        WriteDomains("other", "mail.zapier.com");
        Assert.Equal(
            [new("mail.zapier.com", "other"), new("mail.zapier.com", "spam"), new DomainMatch("zapier.com", "a-news")],
            _service.MatchDomain("mail.zapier.com"));
    }

    [Fact]
    public void MatchDomain_ReturnsDuplicateLinesOnce()
    {
        WriteDomains("shopping", "amazon.com", "AMAZON.com");
        Assert.Equal([new DomainMatch("amazon.com", "shopping")], _service.MatchDomain("amazon.com"));
    }

    [Fact]
    public void MatchDomain_IgnoresBlankAndInvalidLines()
    {
        WriteDomains("shopping", "", "com", "a@amazon.com", "   ", "  amazon.com  ");
        Assert.Equal([new DomainMatch("amazon.com", "shopping")], _service.MatchDomain("amazon.com"));
    }

    [Fact]
    public void MatchDomain_PicksUpFileChanges()
    {
        WriteDomains("shopping", "amazon.com");
        Assert.Empty(_service.MatchDomain("ups.com"));
        WriteDomains("shopping", "amazon.com", "ups.com");
        Assert.Single(_service.MatchDomain("ups.com"));
    }

    [Fact]
    public void MatchDomain_ReturnsEmpty_WhenDomainsFolderMissing() =>
        Assert.Empty(_service.MatchDomain("amazon.com"));

    [Fact]
    public void MatchDomain_Throws_WhenDataDirectoryMissing() =>
        Assert.Throws<DirectoryNotFoundException>(() => CreateService("/nonexistent/path").MatchDomain("amazon.com"));

    [Fact]
    public void DomainFiles_DoNotAffectAddressOperations()
    {
        File.WriteAllLines(Path.Combine(_tempDir, "shopping.txt"), ["a@example.com"]);
        WriteDomains("shopping", "amazon.com");
        WriteDomains("recruiting", "vdartinc.com");

        Assert.Equal(["shopping"], _service.GetClassifications());
        Assert.Equal(["a@example.com"], _service.GetClassificationList("shopping"));
        Assert.Null(_service.Classify("amazon.com"));
        Assert.Null(_service.Classify("someone@amazon.com"));

        Assert.True(_service.DeleteClassification("shopping"));
        Assert.Single(_service.MatchDomain("amazon.com"));
    }
}
