using System.Diagnostics;
using System.Threading.Channels;
using Folio.Core.Documents;
using Folio.Core.Workspace;

namespace Folio.Core.Search;

/// <summary>
/// Find in Files (SPEC 5.7): streams the matches of a query in a workspace folder, file by file, on the thread pool.
/// </summary>
/// <remarks>
/// <para>One producer lists files (<see cref="WorkspaceFileEnumerator"/>: ignore files, default folder skips, globs); up to
/// <see cref="FindInFilesLimits.MaxDegreeOfParallelism"/> workers read and search them. Each file is read in one call into
/// memory and closed before it is decoded and searched, so no handle is held while matching (ADR 0375). Files are decoded with
/// the editor's own detection, so lines, columns and text match what the editor shows (ADR 0502).</para>
/// <para>Nothing runs on the caller's thread: <see cref="Start"/> returns at once. Results arrive per file in completion order,
/// not path order. Errors in the query are reported in the summary, never thrown.</para>
/// </remarks>
public sealed class FindInFilesEngine
{
    private const int SniffBytes = 8 * 1024;
    private const int MaxTimedOutFilesListed = 100;

    private readonly IWorkspaceFileSystem _fileSystem;
    private readonly FindInFilesLimits _limits;

    /// <param name="fileSystem">Null for the real file system.</param>
    /// <param name="limits">Null for the defaults (ADR 0501).</param>
    public FindInFilesEngine(IWorkspaceFileSystem? fileSystem = null, FindInFilesLimits? limits = null)
    {
        _fileSystem = fileSystem ?? PhysicalWorkspaceFileSystem.Instance;
        _limits = limits ?? new FindInFilesLimits();
        ArgumentOutOfRangeException.ThrowIfLessThan(_limits.MaxMatches, 1, nameof(limits));
        ArgumentOutOfRangeException.ThrowIfLessThan(_limits.MaxDegreeOfParallelism, 1, nameof(limits));
        ArgumentOutOfRangeException.ThrowIfNegative(_limits.MaxFileBytes, nameof(limits));
    }

    /// <summary>
    /// Starts a search and returns at once. Read <see cref="FindInFilesRun.Results"/> as they come and await
    /// <see cref="FindInFilesRun.Completion"/> for the totals. An invalid query completes the run with
    /// <see cref="FindInFilesStatus.InvalidQuery"/>. Even the validation (compiling the regex, checking the folder, which can be
    /// slow on a network path) runs on the thread pool, never on the caller's thread.
    /// </summary>
    public FindInFilesRun Start(FindInFilesQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var run = new FindInFilesRun(query, cancellationToken);
        _ = Task.Run(() => ValidateAndRunAsync(run), CancellationToken.None);
        return run;
    }

    private async Task ValidateAndRunAsync(FindInFilesRun run)
    {
        FindInFilesQuery query = run.Query;
        if (!TextSearcher.TryCreate(query, _limits, out TextSearcher? searcher, out string? error))
        {
            run.CompleteInvalid(error!);
            return;
        }

        string root;
        try
        {
            root = Path.GetFullPath(query.Root);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            run.CompleteInvalid($"The folder path is not valid: {query.Root}");
            return;
        }

        if (!_fileSystem.DirectoryExists(root))
        {
            run.CompleteInvalid($"The folder does not exist: {root}");
            return;
        }

        await RunAsync(run, root, searcher!).ConfigureAwait(false);
    }

    private async Task RunAsync(FindInFilesRun run, string root, TextSearcher searcher)
    {
        var stopwatch = Stopwatch.StartNew();
        var state = new SearchState(_limits.MaxMatches);
        var stats = new WorkspaceEnumerationStats();
        CancellationToken token = run.Token;
        FindInFilesStatus status = FindInFilesStatus.Completed;
        string? error = null;
        FindInFilesQuery query = run.Query;
        var options = new WorkspaceEnumerationOptions
        {
            UseIgnoreFiles = query.UseIgnoreFiles,
            ExcludedDirectoryNames = query.ExcludedDirectoryNames ?? WorkspaceDefaults.ExcludedDirectoryNames,
            Include = PathGlobSet.Parse(query.Include),
            Exclude = PathGlobSet.Parse(query.Exclude),
        };

        Channel<WorkspaceFile> files = Channel.CreateBounded<WorkspaceFile>(
            new BoundedChannelOptions(1024) { SingleWriter = true, SingleReader = false, FullMode = BoundedChannelFullMode.Wait });

        try
        {
            Task producer = Task.Run(
                async () =>
                {
                    try
                    {
                        var enumerator = new WorkspaceFileEnumerator(_fileSystem);
                        foreach (WorkspaceFile file in enumerator.Enumerate(root, options, stats, token))
                        {
                            await files.Writer.WriteAsync(file, token).ConfigureAwait(false);
                        }

                        files.Writer.TryComplete();
                    }
                    catch (Exception ex)
                    {
                        files.Writer.TryComplete(ex);
                        throw;
                    }
                },
                CancellationToken.None);

            var parallel = new ParallelOptions { MaxDegreeOfParallelism = _limits.MaxDegreeOfParallelism, CancellationToken = token };
            Task consumers = Parallel.ForEachAsync(
                files.Reader.ReadAllAsync(token),
                parallel,
                (file, ct) =>
                {
                    SearchFile(file, searcher, run, state, ct);
                    return ValueTask.CompletedTask;
                });

            try
            {
                await consumers.ConfigureAwait(false);
            }
            finally
            {
                // The consumers may stop early (cancel, cap): stop the producer too, then observe it.
                run.StopInternally();
                try
                {
                    await producer.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
                catch (ChannelClosedException)
                {
                }
            }
        }
        catch (OperationCanceledException)
        {
            status = state.Truncated && !run.CancelledByCaller ? FindInFilesStatus.Completed : FindInFilesStatus.Cancelled;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only the root listing throws (subfolders that cannot be listed are counted and skipped).
            status = FindInFilesStatus.Failed;
            error = $"The folder could not be read: {ex.Message}";
        }
#pragma warning disable CA1031 // The run must always complete: an unexpected failure is reported in the summary, not lost.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            status = FindInFilesStatus.Failed;
            error = $"The search failed: {ex.Message}";
        }

        if (status == FindInFilesStatus.Completed && run.CancelledByCaller && !state.Truncated)
        {
            status = FindInFilesStatus.Cancelled;
        }

        run.Complete(new FindInFilesSummary
        {
            Status = status,
            ErrorMessage = error,
            FilesSearched = state.FilesSearched,
            FilesWithMatches = state.FilesWithMatches,
            MatchCount = state.MatchCount,
            Truncated = state.Truncated,
            SkippedBinaryFiles = state.SkippedBinary,
            SkippedLargeFiles = state.SkippedLarge,
            UnreadableFiles = state.Unreadable,
            TimedOutFiles = state.TimedOutFiles(),
            IgnoredDirectories = stats.IgnoredDirectories,
            ExcludedDirectories = stats.ExcludedDirectories,
            UnreadableDirectories = stats.UnreadableDirectories,
            Elapsed = stopwatch.Elapsed,
        });
    }

    private void SearchFile(WorkspaceFile file, TextSearcher searcher, FindInFilesRun run, SearchState state, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (file.Length > _limits.MaxFileBytes)
        {
            state.AddSkippedLarge();
            return;
        }

        byte[] bytes;
        try
        {
            if (file.Length > _limits.SniffFirstAboveBytes && LooksBinary(_fileSystem.ReadFile(file.FullPath, SniffBytes)))
            {
                state.AddSkippedBinary();
                return;
            }

            // One open, whole file (one byte more than the limit to see that it is exceeded), closed before decoding (ADR 0375).
            bytes = _fileSystem.ReadFile(file.FullPath, _limits.MaxFileBytes + 1);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            state.AddUnreadable();
            return;
        }

        if (bytes.LongLength > _limits.MaxFileBytes)
        {
            state.AddSkippedLarge();
            return;
        }

        if (LooksBinary(bytes) || !DocumentCodec.TryDecodeText(bytes, out string text, out DocumentEncoding encoding))
        {
            state.AddSkippedBinary();
            return;
        }

        token.ThrowIfCancellationRequested();
        state.AddSearched();
        var matches = new List<SearchMatch>();
        // One more than the cap, so a single file with more matches than the cap reports truncation.
        bool completed = searcher.Search(text, matches, _limits.MaxMatches + 1, token);
        if (!completed)
        {
            state.AddTimedOut(file.RelativePath);
        }

        if (matches.Count == 0)
        {
            return;
        }

        int allowed = state.Reserve(matches.Count);
        if (allowed < matches.Count)
        {
            matches.RemoveRange(allowed, matches.Count - allowed);
        }

        if (allowed > 0)
        {
            state.AddFileWithMatches();
            run.Publish(new FileSearchResult(file.FullPath, file.RelativePath, encoding, matches, !completed)
            {
                ContentSha256 = Text.ContentHash.Compute(bytes), // only for files with matches: Replace in Files' stale check (ADR 0825)
            });
        }

        if (state.Truncated)
        {
            run.StopInternally();
            token.ThrowIfCancellationRequested();
        }
    }

    /// <summary>
    /// Quick binary check on the first 8 KiB: NUL bytes without a BOM, unless they look like UTF-16 without a BOM (the
    /// editor's own rule, ADR 0034). The full decode applies the editor's complete rules afterwards.
    /// </summary>
    internal static bool LooksBinary(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> head = bytes[..Math.Min(bytes.Length, SniffBytes)];
        if (DocumentCodec.DetectBom(head) is not null || !head.Contains((byte)0))
        {
            return false;
        }

        return DocumentCodec.DetectUtf16WithoutBom(head[..(head.Length & ~1)]) is null;
    }

    /// <summary>Counters shared by the workers.</summary>
    private sealed class SearchState(int maxMatches)
    {
        private readonly Lock _timedOutLock = new();
        private readonly List<string> _timedOut = [];
        private int _filesSearched;
        private int _filesWithMatches;
        private int _reserved;
        private int _skippedBinary;
        private int _skippedLarge;
        private int _unreadable;
        private volatile bool _truncated;

        public int FilesSearched => Volatile.Read(ref _filesSearched);
        public int FilesWithMatches => Volatile.Read(ref _filesWithMatches);
        public int MatchCount => Math.Min(Volatile.Read(ref _reserved), maxMatches);
        public int SkippedBinary => Volatile.Read(ref _skippedBinary);
        public int SkippedLarge => Volatile.Read(ref _skippedLarge);
        public int Unreadable => Volatile.Read(ref _unreadable);
        public bool Truncated => _truncated;

        public void AddSearched() => Interlocked.Increment(ref _filesSearched);
        public void AddFileWithMatches() => Interlocked.Increment(ref _filesWithMatches);
        public void AddSkippedBinary() => Interlocked.Increment(ref _skippedBinary);
        public void AddSkippedLarge() => Interlocked.Increment(ref _skippedLarge);
        public void AddUnreadable() => Interlocked.Increment(ref _unreadable);

        public void AddTimedOut(string relativePath)
        {
            lock (_timedOutLock)
            {
                if (_timedOut.Count < MaxTimedOutFilesListed)
                {
                    _timedOut.Add(relativePath);
                }
            }
        }

        public IReadOnlyList<string> TimedOutFiles()
        {
            lock (_timedOutLock)
            {
                return [.. _timedOut];
            }
        }

        /// <summary>Reserves room for <paramref name="count"/> matches; returns how many fit under the cap.</summary>
        public int Reserve(int count)
        {
            int after = Interlocked.Add(ref _reserved, count);
            int before = after - count;
            int allowed = Math.Clamp(maxMatches - before, 0, count);
            if (allowed < count)
            {
                _truncated = true;
            }

            return allowed;
        }
    }
}
