using Microsoft.Extensions.Logging;

namespace emailServices.Tests.Unit
{
    /// <summary>Records log entries, including structured properties, for assertions.</summary>
    public class CapturingLogger<T> : ILogger<T>
    {
        public record Entry(LogLevel Level, string Message, IReadOnlyDictionary<string, object?> Properties, Exception? Exception);

        public List<Entry> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var properties = state is IEnumerable<KeyValuePair<string, object?>> pairs
                ? pairs.ToDictionary(p => p.Key, p => p.Value)
                : new Dictionary<string, object?>();
            Entries.Add(new Entry(logLevel, formatter(state, exception), properties, exception));
        }
    }
}
