using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Session;
using Xunit;

namespace Folio.Core.Tests.Session;

/// <summary>A throwaway data directory (AppPaths override) plus a docs folder for user files. Never touches real data.</summary>
internal sealed class TempSessionDir : IDisposable
{
    public TempSessionDir()
    {
        Root = Path.Combine(Path.GetTempPath(), "folio-session-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Paths = AppPaths.Resolve(
            Root,
            _ => null,
            _ => throw new InvalidOperationException("Real known folders must not be used when an override is given."));
        Docs = Path.Combine(Root, "docs");
        Directory.CreateDirectory(Docs);
    }

    public string Root { get; }

    public AppPaths Paths { get; }

    public string Docs { get; }

    public string SessionFile => Paths.SessionFile;

    public string BufferDirectory => Paths.HotExitDirectory;

    public string[] BufferFiles() =>
        Directory.Exists(BufferDirectory)
            ? [.. Directory.GetFiles(BufferDirectory).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)]
            : [];

    /// <summary>Writes a user file in the docs folder and loads it as a document.</summary>
    public async Task<TextDocument> CreateDocumentAsync(string name, string content)
    {
        string path = Path.Combine(Docs, name);
        await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
        return await LoadAsync(path);
    }

    public static async Task<TextDocument> LoadAsync(string path)
    {
        DocumentLoadResult result = await DocumentFile.LoadAsync(path, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(DocumentLoadStatus.Loaded, result.Status);
        return result.Document!;
    }

    public SessionStore CreateStore(SessionStoreOptions? options = null) => new(Paths, options ?? Options());

    /// <summary>Options with a debounce long enough that background writes never interfere unless a test wants them.</summary>
    public static SessionStoreOptions Options(
        bool hotExit = true,
        Action<SessionWriteStep>? hook = null,
        Action<TimeSpan>? restoreWaitHook = null,
        long maxBuffer = SessionStoreOptions.DefaultMaxBufferBytes,
        long maxTotal = SessionStoreOptions.DefaultMaxTotalBufferBytes) => new()
        {
            HotExitEnabled = hotExit,
            Debounce = TimeSpan.FromHours(1),
            MaxDelay = TimeSpan.FromHours(2),
            RetryDelay = TimeSpan.FromHours(1), // a failed write is tried again in the background too
            MaxRetryDelay = TimeSpan.FromHours(2),
            StepHook = hook,
            RestoreWaitHook = restoreWaitHook,
            MaxBufferBytes = maxBuffer,
            MaxTotalBufferBytes = maxTotal,
        };

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>Thrown by a step hook to simulate the process dying at that point.</summary>
internal sealed class SimulatedCrashException : Exception
{
    public SimulatedCrashException()
        : base("simulated crash")
    {
    }

    public SimulatedCrashException(string message)
        : base(message)
    {
    }

    public SimulatedCrashException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

internal static class SessionAssert
{
    public static readonly WindowPlacement Placement = new(new PlacementRect(10, 20, 800, 600), false, new PlacementRect(0, 0, 1920, 1040));

    public static TabSnapshot Tab(string id, TextDocument document, bool dirty, string? path = null) =>
        new(id, document, dirty) { Path = path ?? document.Disk?.Path };

    public static SessionSnapshot OneWindow(params TabSnapshot[] tabs) =>
        new([new WindowSnapshot(Placement, tabs, 0)]);

    public static TextDocument Edit(TextDocument document, string insert) =>
        document.ApplyEdits([TextEdit.Insert(1, 1, insert)]);

    /// <summary>Asserts the two snapshots are the same document in every way that matters for saving and editing.</summary>
    public static void SameDocument(TextDocument expected, TextDocument actual)
    {
        Assert.Equal(expected.Text, actual.Text);
        Assert.Equal(expected.Encoding, actual.Encoding);
        Assert.Equal(expected.NewLineEnding, actual.NewLineEnding);
        Assert.Equal(expected.Disk, actual.Disk);
        Assert.Equal(expected.ReadOnlyReason, actual.ReadOnlyReason);
        Assert.Equal(expected.LineCount, actual.LineCount);
        Assert.Equal(expected.LineEndingCounts, actual.LineEndingCounts);
        Assert.Equal(expected.HasTrailingNewline, actual.HasTrailingNewline);
        Assert.Equal(expected.GetSplitCrLfOffsets(), actual.GetSplitCrLfOffsets());
        for (int line = 1; line <= expected.LineCount; line++)
        {
            Assert.Equal(expected.GetLineText(line), actual.GetLineText(line));
            Assert.Equal(expected.GetLineEnding(line), actual.GetLineEnding(line));
        }

        if (!expected.IsReadOnly)
        {
            Assert.Equal(DocumentCodec.Encode(expected).Bytes.ToArray(), DocumentCodec.Encode(actual).Bytes.ToArray());
        }
    }

    public static TabRestore SingleTab(SessionRestoreResult result) => Assert.Single(Assert.Single(result.Windows).Tabs);
}
