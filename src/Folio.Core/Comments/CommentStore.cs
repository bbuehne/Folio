using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Folio.Core.History;
using Folio.Core.IO;
using Folio.Core.Latex;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Folio.Core.Recent;
using Folio.Core.Text;
using Folio.Core.Watching;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Core.Comments;

/// <summary>
/// Review comments (ADR 0869), kept in <c>&lt;LocalRoot&gt;\Comments</c> and never in or beside the document: <c>&lt;file key&gt;.json</c>
/// for each commented document (<see cref="HistoryStore.FileKey"/>), written whole with <see cref="AtomicFile"/>.
/// <para>Folio and <c>folio mcp</c> both write. Every change reads the file, changes it and writes it while holding
/// <c>&lt;file key&gt;.lock</c> (<see cref="CacheFileLock"/>), so no change is lost. Reading takes no lock: the file is replaced, never
/// rewritten in place.</para>
/// <para>A file that is damaged, was written by a newer Folio, or holds another document's path is never overwritten: the operation
/// says so and leaves it. Failures come back as a status and are logged (without paths or text); nothing here throws except
/// <see cref="OperationCanceledException"/> for the caller's token.</para>
/// <para>Thread-safe; every method does its file work on the thread pool.</para>
/// </summary>
public sealed partial class CommentStore
{
    /// <summary>Length of a comment's id.</summary>
    public const int IdLength = 12;

    /// <summary>A larger file is not one Folio wrote (<see cref="CommentStatus.Unreadable"/>).</summary>
    private const int MaxReadBytes = 16 * 1024 * 1024;

    /// <summary>Adding stops here, so resolving and deleting still fit under <see cref="MaxReadBytes"/>.</summary>
    private const int MaxGrowBytes = 8 * 1024 * 1024;

    private const string FileExtension = ".json";
    private const string LockExtension = ".lock";
    private const string NoSuchComment = "There is no comment with that id for this file.";
    private static readonly TimeSpan LockPoll = TimeSpan.FromMilliseconds(10);

    private static readonly EnumerationOptions Everything = new()
    {
        AttributesToSkip = 0, // hidden and system files are ours too
        IgnoreInaccessible = false,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
    };

    private readonly TimeProvider _clock;
    private readonly ILogger _log;

    /// <param name="directory">The comments folder (<see cref="AppPaths.CommentsDirectory"/>); created by the first comment.</param>
    /// <param name="clock">Clock for the times of comments and replies; null for the system clock. Lock waits always use real time.</param>
    /// <param name="loggerFactory">Logging; null for none.</param>
    public CommentStore(string directory, TimeProvider? clock = null, ILoggerFactory? loggerFactory = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        RootDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        _clock = clock ?? TimeProvider.System;
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<CommentStore>();
    }

    /// <summary>The comments folder, for watching. It does not exist until there is a comment.</summary>
    public string RootDirectory { get; }

    /// <summary>How long a change waits for another one of the same document before it gives up as <see cref="CommentStatus.Busy"/>.</summary>
    public TimeSpan LockTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How long reading waits for a change when the file is not there. A file that is there is read without waiting.</summary>
    internal TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Called when a read did not find the file, before it looks again (tests).</summary>
    internal Action? OnMissing { get; init; }

    /// <summary>The store for <paramref name="paths"/>.</summary>
    public static CommentStore For(AppPaths paths, TimeProvider? clock = null, ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return new CommentStore(paths.CommentsDirectory, clock, loggerFactory);
    }

    /// <summary>
    /// The name in <see cref="RootDirectory"/> of the file that holds <paramref name="path"/>'s comments, so a watcher can tell whose
    /// comments changed. Null for a path that is not fully qualified.
    /// </summary>
    public static string? FileNameFor(string? path) => HistoryStore.FileKey(path) is { } key ? key + FileExtension : null;

    /// <summary>
    /// Why <paramref name="path"/> takes no comments, or null when it does: it usually holds secrets, or one of the user's own patterns
    /// (<c>history.exclude</c>) names it. A comment keeps a copy of its passage.
    /// </summary>
    public static string? WhyExcluded(string? path, IReadOnlyList<string>? userPatterns) =>
        HistoryExclusions.Match(path, userPatterns) is not { } match ? null
        : match.Group == HistoryExclusionGroup.User
            ? $"Files named like {match.Pattern} are excluded from local history in Settings, so they take no comments: a comment keeps a copy of its passage."
            : $"Files named like {match.Pattern} usually hold secrets, so they take no comments: a comment keeps a copy of its passage.";

    // ---- reading -----------------------------------------------------------------------------------------------------

    /// <summary>The comments of one document, in the order they were added.</summary>
    public Task<CommentListResult> ListAsync(string path, CancellationToken cancellationToken = default) => Task.Run(
        () =>
        {
            if (HistoryStore.FileKey(path) is not { } key)
            {
                return new CommentListResult(CommentStatus.Invalid, [], string.Empty, "The path is not a full path.");
            }

            Stored stored = Read(key);
            return new CommentListResult(stored.Status, stored.Comments, stored.Revision, stored.Reason);
        },
        cancellationToken);

    /// <summary>
    /// The documents below <paramref name="folder"/> that have comments, by path; at most <paramref name="maxFiles"/> of them.
    /// <c>C:\a</c> does not include <c>C:\ab</c>. The documents themselves are not looked at and may be gone.
    /// </summary>
    public Task<CommentFolderResult> ListFolderAsync(string folder, int maxFiles = 200, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxFiles);
        return Task.Run(() => ListFolder(folder, maxFiles, cancellationToken), cancellationToken);
    }

    private CommentFolderResult ListFolder(string folder, int maxFiles, CancellationToken cancellationToken)
    {
        if (RecentPath.TryNormalize(folder) is not { } root)
        {
            return new CommentFolderResult(CommentStatus.Invalid, [], 0, 0, "The path is not a full path.");
        }

        try
        {
            if (WhyRefused(out bool missing) is { } refused)
            {
                return new CommentFolderResult(CommentStatus.Failed, [], 0, 0, refused);
            }

            var files = new List<CommentedFile>();
            int unreadable = 0;
            foreach (FileInfo item in missing ? [] : OwnFiles())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!FileName().IsMatch(item.Name))
                {
                    continue;
                }

                Stored stored = Read(Path.GetFileNameWithoutExtension(item.Name));
                if (stored.Status != CommentStatus.Done)
                {
                    unreadable++;
                }
                else if (stored.Path is { } path && stored.Comments.Count > 0 && PathIdentity.IsSameOrBelow(path, root))
                {
                    files.Add(new CommentedFile(path, stored.Comments, stored.Revision));
                }
            }

            files.Sort((a, b) => PathIdentity.Comparer.Compare(a.Path, b.Path));
            int omitted = Math.Max(0, files.Count - maxFiles);
            return new CommentFolderResult(CommentStatus.Done, omitted == 0 ? files : files[..maxFiles], omitted, unreadable, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "Comments: the comments folder could not be listed");
            return new CommentFolderResult(CommentStatus.Failed, [], 0, 0, "The comments could not be read: " + ex.Message);
        }
    }

    // ---- changes -----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Adds a comment of the person. Refused for a file that takes none (<see cref="WhyExcluded"/>).
    /// </summary>
    /// <param name="path">The document's full path.</param>
    /// <param name="anchor">The passage (<see cref="CommentAnchors.Create"/>).</param>
    /// <param name="text">What the person wrote; line ends become <c>\n</c>.</param>
    /// <param name="excludedPatterns">The user's patterns (<c>history.exclude</c>); null for none.</param>
    /// <param name="cancellationToken">Stops waiting; a write once started is finished.</param>
    public Task<CommentChangeResult> AddAsync(
        string path, CommentAnchor anchor, string text, IReadOnlyList<string>? excludedPatterns, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentNullException.ThrowIfNull(text);
        if (WhyExcluded(path, excludedPatterns) is { } excluded)
        {
            return Refuse(CommentStatus.Excluded, excluded);
        }

        text = CommentText.NormalizeLineEnds(text);
        if (CommentText.ProblemWithPersonText(text) is { } problem)
        {
            return Refuse(CommentStatus.Invalid, problem);
        }

        if (!CommentAnchors.IsValid(anchor))
        {
            return Refuse(CommentStatus.Invalid, "The passage cannot be used.");
        }

        return ChangeAsync(
            path,
            comments =>
            {
                if (comments.Count >= CommentLimits.MaxCommentsPerFile)
                {
                    return Outcome.Refused(CommentStatus.LimitReached, $"A document can have at most {CommentLimits.MaxCommentsPerFile} comments. Delete some that are done.");
                }

                var comment = new ReviewComment { Id = NewId(comments), Text = text, Time = Now, Anchor = anchor };
                return Outcome.Changed(comment, [.. comments, comment], grows: true);
            },
            cancellationToken);
    }

    /// <summary>
    /// Adds a reply and, with <paramref name="resolve"/>, resolves the comment in the same write. An agent's text and name are held to
    /// stricter rules (<see cref="CommentText.ProblemWithAgentText"/>).
    /// </summary>
    public Task<CommentChangeResult> ReplyAsync(
        string path, string id, string text, CommentAuthor author, bool resolve = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        text = CommentText.NormalizeLineEnds(text);
        string? problem = ProblemWith(author)
            ?? (author.Kind == CommentAuthorKind.Agent ? CommentText.ProblemWithAgentText(text) : CommentText.ProblemWithPersonText(text));
        if (problem is not null)
        {
            return Refuse(CommentStatus.Invalid, problem);
        }

        return ChangeOneAsync(
            path,
            id,
            comment =>
            {
                if (comment.Replies.Count >= CommentLimits.MaxRepliesPerComment)
                {
                    return Outcome.Refused(CommentStatus.LimitReached, $"A comment can have at most {CommentLimits.MaxRepliesPerComment} replies.");
                }

                DateTimeOffset now = Now;
                return Outcome.Changed(
                    comment with
                    {
                        Replies = [.. comment.Replies, new CommentReply(author, text, now)],
                        Resolution = comment.Resolution ?? (resolve ? new CommentResolution(author, now) : null),
                    },
                    grows: true);
            },
            cancellationToken);
    }

    /// <summary>Resolves a comment. One that is resolved already keeps who resolved it first.</summary>
    public Task<CommentChangeResult> ResolveAsync(string path, string id, CommentAuthor by, CancellationToken cancellationToken = default) =>
        ProblemWith(by) is { } problem
            ? Refuse(CommentStatus.Invalid, problem)
            : ChangeOneAsync(
                path, id, c => c.IsOpen ? Outcome.Changed(c with { Resolution = new CommentResolution(by, Now) }) : Outcome.Unchanged(c), cancellationToken);

    /// <summary>Opens a resolved comment again.</summary>
    public Task<CommentChangeResult> ReopenAsync(string path, string id, CancellationToken cancellationToken = default) =>
        ChangeOneAsync(path, id, c => c.IsOpen ? Outcome.Unchanged(c) : Outcome.Changed(c with { Resolution = null }), cancellationToken);

    /// <summary>Deletes a comment and its replies. With the last one the document's file goes too.</summary>
    public Task<CommentChangeResult> DeleteAsync(string path, string id, CancellationToken cancellationToken = default) => ChangeAsync(
        path,
        comments => comments.FirstOrDefault(c => c.Id == id) is { } gone
            ? Outcome.Changed(gone, [.. comments.Where(c => c.Id != id)])
            : Outcome.Refused(CommentStatus.NotFound, NoSuchComment),
        cancellationToken);

    /// <summary>
    /// Brings the stored places up to date with <paramref name="savedText"/>, the document's text as it is saved. Only a passage that is
    /// found, without doubt, gets a new anchor: a changed or lost one keeps its original quote, so it is found again if the text comes
    /// back. Call it with saved text only (ADR 0869). Writes nothing when nothing moved.
    /// </summary>
    /// <returns><see cref="CommentStatus.Done"/> with no comment, or why it could not be done.</returns>
    public Task<CommentChangeResult> RefreshAnchorsAsync(string path, string savedText, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(savedText);
        return Task.Run(
            async () =>
            {
                if (HistoryStore.FileKey(path) is not { } key)
                {
                    return new CommentChangeResult(CommentStatus.Invalid, null, "The path is not a full path.");
                }

                // The search can take a while in a large text, so it runs before the lock is taken.
                Stored seen = Read(key);
                if (seen.Status != CommentStatus.Done)
                {
                    return new CommentChangeResult(seen.Status, null, seen.Reason);
                }

                IReadOnlyList<AnchorMatch> places = CommentAnchors.FindAll(savedText, [.. seen.Comments.Select(c => c.Anchor)], cancellationToken);
                var moved = new Dictionary<string, (CommentAnchor Old, CommentAnchor New)>(StringComparer.Ordinal);
                for (int i = 0; i < places.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    CommentAnchor old = seen.Comments[i].Anchor;
                    if (places[i] is { State: AnchorState.Found, Uncertain: false, Range: { } range }
                        && CommentAnchors.Create(savedText, range) is { } now && now != old)
                    {
                        moved[seen.Comments[i].Id] = (old, now);
                    }
                }

                if (moved.Count == 0)
                {
                    return new CommentChangeResult(CommentStatus.Done, null, null);
                }

                return await ChangeAsync(
                    path,
                    comments => Outcome.Changed(
                        null, [.. comments.Select(c => moved.TryGetValue(c.Id, out var anchor) && c.Anchor == anchor.Old ? c with { Anchor = anchor.New } : c)]),
                    cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);
    }

    /// <summary>
    /// Deletes every comment of every document, damaged files and those of a newer Folio included: the person asked for all of them.
    /// Only plain files with Folio's own names directly in the folder; links are neither followed nor deleted.
    /// </summary>
    public Task<CommentDeleteAllResult> DeleteAllAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => DeleteAllCoreAsync(cancellationToken), cancellationToken);

    private async Task<CommentDeleteAllResult> DeleteAllCoreAsync(CancellationToken cancellationToken)
    {
        int deleted = 0, failures = 0;
        try
        {
            if (WhyRefused(out bool missing) is { } refused)
            {
                _log.LogWarning("Comments: {Reason}; nothing is deleted", refused);
                return new CommentDeleteAllResult(CommentStatus.Failed, 0, 0, refused);
            }

            foreach (IGrouping<string, FileInfo> own in (missing ? [] : OwnFiles()).Where(f => OwnName().IsMatch(f.Name)).GroupBy(f => f.Name[..64]))
            {
                // Under the document's lock no write is in flight, so a temp file here is one that a crash left behind.
                using (CacheFileLock? held = await LockAsync(own.Key, cancellationToken).ConfigureAwait(false))
                {
                    foreach (FileInfo file in own.Where(f => !f.Name.EndsWith(LockExtension, StringComparison.Ordinal)))
                    {
                        if (held is null || !TryDeleteOwn(file))
                        {
                            failures++;
                        }
                        else if (FileName().IsMatch(file.Name))
                        {
                            deleted++;
                        }
                    }
                }

                RemoveIdleLock(own.Key);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "Comments: deleting all comments failed");
            failures++;
        }

        _log.LogInformation("Comments: all deleted: {Files} documents, {Failures} failures", deleted, failures);
        return failures == 0
            ? new CommentDeleteAllResult(CommentStatus.Done, deleted, 0, null)
            : new CommentDeleteAllResult(CommentStatus.Failed, deleted, failures, "Some comments could not be deleted because their files are in use or access was denied. Try again.");
    }

    // ---- the read, change, write cycle -------------------------------------------------------------------------------

    /// <summary>What a change does: a refusal, nothing, or something to write.</summary>
    /// <param name="Status">Done, or why not.</param>
    /// <param name="Comment">The comment to report.</param>
    /// <param name="Reason">Why not.</param>
    private sealed record Outcome(CommentStatus Status, ReviewComment? Comment, string? Reason)
    {
        /// <summary>True when there is something to write.</summary>
        public bool Writes { get; private init; }

        /// <summary>True when the change adds text, so the file's size limit applies.</summary>
        public bool Grows { get; private init; }

        /// <summary>All comments after the change; null when only <see cref="Comment"/> changed.</summary>
        public IReadOnlyList<ReviewComment>? Comments { get; init; }

        public static Outcome Changed(ReviewComment? comment, IReadOnlyList<ReviewComment>? comments = null, bool grows = false) =>
            new(CommentStatus.Done, comment, null) { Writes = true, Grows = grows, Comments = comments };

        public static Outcome Unchanged(ReviewComment comment) => new(CommentStatus.Done, comment, null);

        public static Outcome Refused(CommentStatus status, string reason) => new(status, null, reason);
    }

    private Task<CommentChangeResult> ChangeOneAsync(string path, string id, Func<ReviewComment, Outcome> change, CancellationToken cancellationToken) =>
        ChangeAsync(
            path,
            comments =>
            {
                if (comments.FirstOrDefault(c => c.Id == id) is not { } comment)
                {
                    return Outcome.Refused(CommentStatus.NotFound, NoSuchComment);
                }

                Outcome outcome = change(comment);
                return outcome.Writes ? outcome with { Comments = [.. comments.Select(c => c.Id == id ? outcome.Comment! : c)] } : outcome;
            },
            cancellationToken);

    private Task<CommentChangeResult> ChangeAsync(string path, Func<IReadOnlyList<ReviewComment>, Outcome> change, CancellationToken cancellationToken) =>
        Task.Run(() => ChangeCoreAsync(path, change, cancellationToken), cancellationToken);

    private async Task<CommentChangeResult> ChangeCoreAsync(string path, Func<IReadOnlyList<ReviewComment>, Outcome> change, CancellationToken cancellationToken)
    {
        if (HistoryStore.FileKey(path) is not { } key)
        {
            return new CommentChangeResult(CommentStatus.Invalid, null, "The path is not a full path.");
        }

        try
        {
            if (WhyRefused(out _) is { } refused)
            {
                _log.LogWarning("Comments: {Reason}; nothing is changed", refused);
                return new CommentChangeResult(CommentStatus.Failed, null, refused);
            }

            using (CacheFileLock? held = await LockAsync(key, cancellationToken).ConfigureAwait(false))
            {
                if (held is null)
                {
                    _log.LogInformation("Comments: the comments of {File} stayed busy for {Timeout}", LogPrivacy.HashPath(path), LockTimeout);
                    return new CommentChangeResult(CommentStatus.Busy, null, "The comments of this file are busy; nothing was changed. Try again.");
                }

                Stored stored = Read(key, underLock: true);
                if (stored.Status != CommentStatus.Done)
                {
                    return new CommentChangeResult(stored.Status, null, stored.Reason);
                }

                Outcome outcome = change(stored.Comments);
                if (outcome.Writes)
                {
                    IReadOnlyList<ReviewComment> comments = outcome.Comments!;
                    if (comments.Count == 0)
                    {
                        File.Delete(FilePath(key));
                    }
                    else
                    {
                        byte[] bytes = CommentFile.Serialize(new CommentFile
                        {
                            Version = CommentFile.CurrentVersion,
                            Path = stored.Path ?? RecentPath.Normalize(path),
                            Comments = comments,
                        });
                        if (outcome.Grows && bytes.Length > MaxGrowBytes)
                        {
                            return new CommentChangeResult(CommentStatus.LimitReached, null, "The comments of this file take too much space. Delete some that are done.");
                        }

                        AtomicFile.WriteAllBytes(FilePath(key), bytes);
                    }
                }

                return new CommentChangeResult(outcome.Status, outcome.Comment, outcome.Reason);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "Comments: the comments of {File} could not be changed", LogPrivacy.HashPath(path));
            return new CommentChangeResult(CommentStatus.Failed, null, "The comments could not be saved: " + ex.Message);
        }
        finally
        {
            RemoveIdleLock(key);
        }
    }

    private static Task<CommentChangeResult> Refuse(CommentStatus status, string reason) => Task.FromResult(new CommentChangeResult(status, null, reason));

    private static string? ProblemWith(CommentAuthor author)
    {
        ArgumentNullException.ThrowIfNull(author);
        return author.Kind switch
        {
            CommentAuthorKind.You => author.Name is null ? null : "The person has no name here.",
            CommentAuthorKind.Agent => CommentText.ProblemWithAgentName(author.Name),
            _ => throw new ArgumentOutOfRangeException(nameof(author), author.Kind, null),
        };
    }

    private DateTimeOffset Now => _clock.GetUtcNow().ToUniversalTime();

    private static string NewId(IReadOnlyList<ReviewComment> comments)
    {
        string id;
        do
        {
            id = RandomNumberGenerator.GetHexString(IdLength, lowercase: true);
        }
        while (comments.Any(c => c.Id == id));

        return id;
    }

    // ---- files -------------------------------------------------------------------------------------------------------

    /// <summary>What a document's file holds. <paramref name="Path"/> is null when there is no file.</summary>
    private sealed record Stored(CommentStatus Status, IReadOnlyList<ReviewComment> Comments, string Revision, string? Path, string? Reason)
    {
        public static Stored Nothing { get; } = new(CommentStatus.Done, [], string.Empty, null, null);

        public static Stored Problem(CommentStatus status, string reason) => new(status, [], string.Empty, null, reason);
    }

    private Stored Read(string key, bool underLock = false)
    {
        try
        {
            if (WhyRefused(out bool missing) is { } refused)
            {
                return Stored.Problem(CommentStatus.Failed, refused);
            }

            if (missing || ReadBytes(key, underLock) is not { } bytes)
            {
                return Stored.Nothing;
            }

            (CommentStatus status, CommentFile? file) = bytes.Length > MaxReadBytes ? (CommentStatus.Unreadable, null) : CommentFile.Parse(bytes);
            if (status == CommentStatus.Done && HistoryStore.FileKey(file!.Path) != key)
            {
                _log.LogWarning("Comments: a file holds the comments of another document than its name says; it is ignored and left as it is");
                return Stored.Problem(CommentStatus.Unreadable, "The stored comments belong to another file. They are left as they are.");
            }

            if (status != CommentStatus.Done)
            {
                _log.LogWarning("Comments: a file cannot be used ({Status}) and is left as it is", status);
                return Stored.Problem(status, status == CommentStatus.NewerVersion
                    ? "The comments of this file were written by a newer version of Folio. They are left as they are."
                    : "The stored comments of this file are damaged. They are left as they are.");
            }

            return new Stored(CommentStatus.Done, file!.Comments, ContentHash.Compute(bytes), file.Path, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "Comments: a file could not be read");
            return Stored.Problem(CommentStatus.Failed, "The comments could not be read: " + ex.Message);
        }
    }

    /// <summary>The file's bytes (at most one more than the limit), or null when there is none. Throws for a link, and as busy when a change does not end.</summary>
    /// <remarks>
    /// While another process replaces the file there is a moment without one, which must not be taken for "no comments". Whoever replaces
    /// it holds the document's lock, so a file that is not there is looked for again when its lock file is there, until it is back or the lock is free (only then "not there" is true), else once more.
    /// </remarks>
    private byte[]? ReadBytes(string key, bool underLock)
    {
        for (int look = 1; ; look++)
        {
            if (TryReadBytes(key) is { } bytes)
            {
                return bytes;
            }

            if (underLock)
            {
                return null;
            }

            OnMissing?.Invoke();
            if (File.Exists(LockPath(key)))
            {
                return ReadBytesInTurn(key);
            }

            if (look == 2)
            {
                return null;
            }
        }
    }

    private byte[]? ReadBytesInTurn(string key)
    {
        long start = Stopwatch.GetTimestamp();
        CacheFileLock? held;
        while ((held = CacheFileLock.TryAcquire(LockPath(key))) is null)
        {
            // Writers in a row can keep the lock taken, but each puts the file back at once.
            if (TryReadBytes(key) is { } bytes)
            {
                return bytes;
            }

            if (Stopwatch.GetElapsedTime(start) > ReadTimeout)
            {
                throw new IOException("another program is changing them.");
            }

            Thread.Sleep(LockPoll);
        }

        try
        {
            using (held)
            {
                return TryReadBytes(key);
            }
        }
        finally
        {
            RemoveIdleLock(key);
        }
    }

    private byte[]? TryReadBytes(string key)
    {
        string path = FilePath(key);
        try
        {
            if (IsLink(new FileInfo(path)))
            {
                throw new IOException("A link is in the comments folder where a file should be; it is left alone.");
            }

            byte[] bytes = [];
            AtomicFile.RetryTransient(() => bytes = SharedFile.ReadUpTo(path, MaxReadBytes + 1L));
            return bytes;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private string FilePath(string key) => Path.Combine(RootDirectory, key + FileExtension);

    private string LockPath(string key) => Path.Combine(RootDirectory, key + LockExtension);

    /// <summary>The document's lock, or null when it stayed taken for <see cref="LockTimeout"/>.</summary>
    private async Task<CacheFileLock?> LockAsync(string key, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(LockTimeout);
        try
        {
            return await CacheFileLock.AcquireAsync(LockPath(key), LockPoll, TimeProvider.System, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>
    /// Removes the lock file of a document without comments, so its name does not stay behind. Only on Windows: there a lock file that
    /// somebody holds cannot be deleted. Elsewhere it could be, and two holders would result, so the empty file stays.
    /// </summary>
    private void RemoveIdleLock(string key)
    {
        if (OperatingSystem.IsWindows() && WhyRefused(out bool missing) is null && !missing && !File.Exists(FilePath(key)))
        {
            AtomicFile.TryDelete(LockPath(key));
        }
    }

    /// <summary>Null when the comments folder is a plain folder or missing; otherwise why it is not used. A link would send writes and deletions elsewhere.</summary>
    private string? WhyRefused(out bool missing)
    {
        var info = new DirectoryInfo(RootDirectory);
        missing = !info.Exists;
        return missing
            ? File.Exists(RootDirectory) ? "the comments folder is a file" : null
            : info.Attributes.HasFlag(FileAttributes.ReparsePoint) ? "the comments folder is a link to another place" : null;
    }

    private static bool IsLink(FileInfo file) => file.Exists && file.Attributes.HasFlag(FileAttributes.ReparsePoint);

    /// <summary>The plain files directly in the comments folder; links and folders are left out.</summary>
    private List<FileInfo> OwnFiles() =>
        [.. new DirectoryInfo(RootDirectory).EnumerateFiles("*", Everything).Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint))];

    /// <summary>Deletes a plain file of <see cref="OwnFiles"/>. True when it is gone.</summary>
    private bool TryDeleteOwn(FileInfo file)
    {
        try
        {
            file.Refresh();
            if (!file.Exists)
            {
                return true;
            }

            if (file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return false; // swapped for a link since it was listed
            }

            if (file.Attributes.HasFlag(FileAttributes.ReadOnly))
            {
                file.Attributes &= ~FileAttributes.ReadOnly; // our folder: a read-only file in it is still ours (ADR 0829)
            }

            File.Delete(file.FullName);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogDebug(ex, "Comments: a file could not be deleted (open in another program?)");
            return false;
        }
    }

    [GeneratedRegex(@"^[0-9a-f]{64}\.json\z", RegexOptions.CultureInvariant)]
    private static partial Regex FileName();

    [GeneratedRegex(@"^[0-9a-f]{64}\.(json|json\.[0-9a-f]{32}\.tmp|lock)\z", RegexOptions.CultureInvariant)]
    private static partial Regex OwnName();
}
