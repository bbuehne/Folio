using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Folio.ViewModels.Tests.Editor;

/// <summary>
/// A logger that writes to the running test's output, so a race test that fails under load shows what the session did
/// (folio-hks). The output helper is taken when the logger is made (in the test class constructor), because the session also
/// logs from the test UI thread and the thread pool. Lines written after the test ended are dropped.
/// </summary>
internal sealed class TestOutputLogger : ILogger
{
    private readonly ITestOutputHelper? _output = TestContext.Current.TestOutputHelper;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => _output is not null;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (_output is null)
        {
            return;
        }

        try
        {
            _output.WriteLine($"{_clock.ElapsedMilliseconds,6} ms [{Environment.CurrentManagedThreadId,3}] {logLevel}: {formatter(state, exception)}");
        }
        catch (InvalidOperationException)
        {
            // The test already ended: a late line from a session still shutting down has nowhere to go.
        }
    }
}
