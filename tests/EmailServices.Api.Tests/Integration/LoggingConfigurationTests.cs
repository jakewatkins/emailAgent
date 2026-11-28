using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Extensions.Logging;
using Xunit;

namespace EmailServices.Api.Tests.Integration;

/// <summary>
/// Logging must go through Serilog with sinks taken from configuration (R4), so New Relic can be added
/// by configuration alone.
/// </summary>
public class LoggingConfigurationTests : IDisposable
{
    private readonly string _logDirectory = Path.Combine(Path.GetTempPath(), $"emailapi-logtest-{Guid.NewGuid():N}");

    private WebApplicationFactory<Program> CreateFactory(string logPath) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Serilog:WriteTo:File:Args:path"] = logPath
                })));

    [Fact]
    public void LoggerFactory_IsSerilog()
    {
        using var factory = new WebApplicationFactory<Program>();

        factory.Services.GetRequiredService<ILoggerFactory>().Should().BeOfType<SerilogLoggerFactory>();
    }

    [Fact]
    public async Task FailedRequest_IsWrittenToConfiguredFileSink_AsJson_AndLoggedOnce()
    {
        var logPath = Path.Combine(_logDirectory, "emailapi.log");
        using (var factory = CreateFactory(logPath))
        {
            var client = factory.CreateClient();
            var response = await client.DeleteAsync("/api/v1/emails/abc?service=Bogus&userEmail=user@example.com");
            ((int)response.StatusCode).Should().Be(400);
        } // disposing the host flushes and closes the sink

        var entries = Directory.GetFiles(_logDirectory, "emailapi*.log")
            .SelectMany(File.ReadAllLines)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => JsonDocument.Parse(line).RootElement) // every line must be JSON
            .ToList();

        entries.Should().NotBeEmpty();

        // Ignore framework noise (e.g. HTTPS redirection warnings); count our own warnings and errors.
        var appProblems = entries.Where(e =>
            e.GetProperty("Level").GetString() is "Warning" or "Error" or "Fatal" &&
            !(e.TryGetProperty("Properties", out var p) && p.TryGetProperty("SourceContext", out var sc) &&
              sc.GetString()!.StartsWith("Microsoft"))).ToList();

        appProblems.Should().ContainSingle();
        appProblems[0].GetProperty("Properties").GetProperty("ErrorCode").GetInt32().Should().Be(400);
        appProblems[0].GetProperty("Properties").GetProperty("Service").GetString().Should().Be("Bogus");
    }

    public void Dispose()
    {
        if (Directory.Exists(_logDirectory))
            Directory.Delete(_logDirectory, recursive: true);
    }
}
