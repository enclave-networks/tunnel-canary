using System.Collections.Concurrent;
using TunnelCanary.Models;

namespace TunnelCanary.Logging;

public sealed class DashboardLoggerProvider : ILoggerProvider
{
    private readonly Status _status;
    private readonly ConcurrentDictionary<string, DashboardLogger> _loggers = new();

    public DashboardLoggerProvider(Status status)
    {
        _status = status;
    }

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new DashboardLogger(name, _status));

    public void Dispose() => _loggers.Clear();
}

public sealed class DashboardLogger : ILogger
{
    private const string CategoryPrefix = "TunnelCanary.";
    private readonly string _category;
    private readonly Status _status;

    public DashboardLogger(string category, Status status)
    {
        _category = category;
        _status = status;
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) =>
        logLevel >= LogLevel.Information && _category.StartsWith(CategoryPrefix, StringComparison.Ordinal);

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        _status.Log(DateTime.UtcNow, formatter(state, exception));
    }
}
