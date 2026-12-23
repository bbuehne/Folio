using System.Text.Json;
using Folio.Core.Issues;
using Folio.Core.Issues.Eponine;
using Folio.Core.Secrets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.ViewModels.Issues;

/// <summary>
/// Issues from the person's Eponine server (ADR 0882). A document is answered at once from the copy on this computer; the server is asked
/// afterwards, when the copy was not checked for <see cref="Interval"/>, and <see cref="Changed"/> says when that brought something new.
/// Nothing is asked while no document needs it or another source is chosen. Thread-safe.
/// </summary>
internal sealed class EponineIssues : IIssueSource, IDisposable
{
    /// <summary>From one question about a list to the next, also after a failure.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    /// <summary>A list older than this says that it is old.</summary>
    internal static readonly TimeSpan OldAfter = TimeSpan.FromHours(2);

    private readonly ISecretStore _secrets;
    private readonly EponineCopies _copies;
    private readonly EponineClient _client;
    private readonly TimeProvider _time;
    private readonly Func<string> _otherDocuments;
    private readonly ILogger _log;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _asked = new(StringComparer.Ordinal);
    private readonly Queue<string> _toAsk = new();
    private readonly ITimer _timer;
    private CancellationTokenSource _asking = new();
    private Task _work = Task.CompletedTask;
    private EponineConnection? _connection;
    private bool _isLoaded;
    private bool _isChosen;
    private bool _isTimerSet;
    private bool _disposed;
    private EponineProblem? _problem;

    /// <param name="otherDocuments">The project for documents in no project of their own; empty for none. Called on any thread.</param>
    public EponineIssues(ISecretStore secrets, string copiesFolder, EponineClient client, TimeProvider time, Func<string> otherDocuments, ILogger? log = null)
    {
        _secrets = secrets;
        _copies = new EponineCopies(copiesFolder, time);
        _client = client;
        _time = time;
        _otherDocuments = otherDocuments;
        _log = log ?? NullLogger.Instance;
        _timer = time.CreateTimer(_ => OnTimer(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <inheritdoc />
    public event Action? Changed;

    /// <summary>The connection, or what the last request said about it, is another. Raised on any thread.</summary>
    public event Action? ConnectionChanged;

    internal EponineClient Client => _client;

    /// <summary>The last failure, or null after a success.</summary>
    public EponineProblem? Problem
    {
        get
        {
            lock (_gate)
            {
                return _problem;
            }
        }
    }

    /// <summary>The connection, or null. Reads the disk the first time.</summary>
    public EponineConnection? Connection
    {
        get
        {
            lock (_gate)
            {
                if (!_isLoaded)
                {
                    _connection = EponineConnection.Load(_secrets);
                    _isLoaded = true;
                }

                return _connection;
            }
        }
    }

    /// <summary>
    /// Whether this is the source the person chose. When it is not, nothing is asked and the copies are deleted, also those of a time
    /// before this start. Does its disk work on the thread pool.
    /// </summary>
    public void SetChosen(bool isChosen)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _isChosen = isChosen;
            if (!isChosen)
            {
                StopAsking();
            }

            // After the request that may still run, which must not leave a copy behind.
            _work = _work.ContinueWith(_ => CleanUp(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    /// <summary>Keeps a new connection. Lists of the one before are deleted.</summary>
    /// <exception cref="IOException">The key could not be kept.</exception>
    public void Connect(EponineConnection connection)
    {
        lock (_gate)
        {
            connection.Save(_secrets);
            Use(connection);
        }

        ConnectionChanged?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>Deletes the key and every copy.</summary>
    /// <exception cref="IOException">The key is still there.</exception>
    public void Disconnect()
    {
        lock (_gate)
        {
            EponineConnection.Delete(_secrets);
            Use(null);
        }

        ConnectionChanged?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>The lists to choose from; none without a connection.</summary>
    /// <exception cref="EponineException">The server did not give them.</exception>
    public async Task<IReadOnlyList<EponineListName>> GetNamesAsync(CancellationToken cancellationToken)
    {
        if (await Task.Run(() => Connection, cancellationToken).ConfigureAwait(false) is not { } connection)
        {
            return [];
        }

        try
        {
            IReadOnlyList<EponineListName> names = await _client.GetNamesAsync(connection, cancellationToken).ConfigureAwait(false);
            Report(connection, null);
            return names;
        }
        catch (EponineException ex)
        {
            Report(connection, ex.Problem);
            throw;
        }
    }

    /// <inheritdoc />
    public IssueAnswer Read(string documentPath, string text)
    {
        if (Connection is null || (BeadsProject.IdOf(documentPath) ?? Other()) is not { } project)
        {
            return new IssueAnswer(null, DocumentIssues.None);
        }

        DateTimeOffset now = _time.GetUtcNow();
        lock (_gate)
        {
            if (!_isChosen || _disposed)
            {
                return new IssueAnswer(null, DocumentIssues.None);
            }

            if (!_asked.TryGetValue(project, out DateTimeOffset asked) || now - asked >= Interval)
            {
                _asked[project] = now;
                _toAsk.Enqueue(project);
                CancellationToken token = _asking.Token;
                _work = _work.ContinueWith(_ => AskAsync(token), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
            }

            if (!_isTimerSet)
            {
                _isTimerSet = true;
                _timer.Change(Interval, Timeout.InfiniteTimeSpan);
            }
        }

        return new IssueAnswer(null, _copies.Get(project) is { } copy ? new DocumentIssues(copy.List.Issues.FindIn(text), Describe(copy.List, now)) : DocumentIssues.None);
    }

    /// <summary>Completes when nothing is being asked or deleted (for tests).</summary>
    internal async Task WhenIdleAsync()
    {
        Task work;
        do
        {
            lock (_gate)
            {
                work = _work;
            }

            await work.ConfigureAwait(false);
        }
        while (!ReferenceEquals(work, CurrentWork()));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            StopAsking();
        }

        _timer.Dispose();
        _client.Dispose();
    }

    private static string Describe(EponineList list, DateTimeOffset now) =>
        now - list.Issues.AsOf > OldAfter
            ? $"From {list.Name} on Eponine. Not updated since {list.Issues.AsOf.ToLocalTime():g}"
            : $"From {list.Name} on Eponine, as of {list.Issues.AsOf.ToLocalTime():g}";

    private string? Other() => _otherDocuments() is { Length: > 0 } project && EponineList.IsProject(project) ? project : null;

    private Task CurrentWork()
    {
        lock (_gate)
        {
            return _work;
        }
    }

    // With the gate held.
    private void Use(EponineConnection? connection)
    {
        StopAsking();
        _connection = connection;
        _isLoaded = true;
        _problem = null;
        _copies.Clear();
        _work = _work.ContinueWith(_ => CleanUp(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    // With the gate held.
    private void StopAsking()
    {
        _asking.Cancel();
        _asking = new CancellationTokenSource();
        _toAsk.Clear();
        _asked.Clear();
    }

    private void CleanUp()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (!_isChosen)
            {
                if (!_copies.Clear())
                {
                    _log.LogWarning("Copies of issue lists could not be deleted; the next start tries again.");
                }

                return;
            }
        }

        _copies.Prune();
    }

    private void OnTimer()
    {
        lock (_gate)
        {
            _isTimerSet = false;
            if (!_isChosen || _disposed)
            {
                return;
            }
        }

        Changed?.Invoke(); // the documents that are shown are read again, which asks again; also for the words about the list's age
    }

    private async Task AskAsync(CancellationToken cancellationToken)
    {
        var projects = new List<string>();
        lock (_gate)
        {
            while (!cancellationToken.IsCancellationRequested && _toAsk.TryDequeue(out string? project))
            {
                projects.Add(project);
            }
        }

        if (projects.Count == 0 || Connection is not { } connection)
        {
            return;
        }

        bool isNew = false;
        EponineProblem? problem = null;
        try
        {
            var there = (await _client.GetNamesAsync(connection, cancellationToken).ConfigureAwait(false)).Select(l => l.Project).ToHashSet(StringComparer.Ordinal);
            foreach (string project in projects)
            {
                // Only what the server says it has is asked for: the ids of other repositories stay here.
                isNew |= there.Contains(project) ? await AskAsync(connection, project, cancellationToken).ConfigureAwait(false) : Forget(project, cancellationToken);
            }
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (EponineException ex)
        {
            problem = ex.Problem;
            _log.LogInformation("Issue lists could not be read from the server: {Kind}", problem);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Issue lists could not be read."); // a bug; the copies stay in use
        }

        Report(connection, problem);
        if (isNew)
        {
            Changed?.Invoke();
        }
    }

    private async Task<bool> AskAsync(EponineConnection connection, string project, CancellationToken cancellationToken)
    {
        EponineListAnswer answer = await _client.GetListAsync(connection, project, _copies.Get(project)?.Tag, cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            // Asked under the gate, so that a list cannot be kept after its source was switched off.
            cancellationToken.ThrowIfCancellationRequested();
            if (answer.IsUnchanged)
            {
                _copies.Confirm(project);
                return false;
            }

            if (answer.Content is null)
            {
                return Forget(project, cancellationToken);
            }

            try
            {
                _copies.Put(project, answer.Content, answer.Tag);
                return true;
            }
            catch (JsonException ex)
            {
                throw new EponineException(EponineProblem.BadAnswer, "The server sent an issue list Folio cannot read.", ex);
            }
        }
    }

    private bool Forget(string project, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool wasThere = _copies.Get(project) is not null;
            _copies.Remove(project);
            return wasThere;
        }
    }

    private void Report(EponineConnection connection, EponineProblem? problem)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(connection, _connection) || _problem == problem || _disposed)
            {
                return;
            }

            _problem = problem;
        }

        ConnectionChanged?.Invoke();
    }
}
