using System.Net;
using Microsoft.Extensions.Logging;

namespace mailboxCleaner.Tests;

/// <summary>Returns scripted responses (or throws) and records every request.</summary>
public class FakeHandler : HttpMessageHandler
{
    private readonly Func<int, HttpResponseMessage> _respond;

    public FakeHandler(Func<int, HttpResponseMessage> respond) => _respond = respond;

    public List<HttpRequestMessage> Requests { get; } = new();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(_respond(Requests.Count));
    }

    public static HttpResponseMessage Problem(HttpStatusCode status, string detail) => new(status)
    {
        Content = new StringContent(
            $$"""{"type":"x","title":"Email deletion failed","status":{{(int)status}},"detail":"{{detail}}"}""",
            System.Text.Encoding.UTF8, "application/problem+json")
    };
}

public class CapturingLogger : ILogger
{
    public List<(LogLevel Level, string Message)> Entries { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Entries.Add((logLevel, formatter(state, exception)));
}
