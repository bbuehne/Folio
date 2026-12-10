using System.Text;
using Folio.Core.Paths;
using Folio.Core.Preview;
using Xunit;

namespace Folio.Core.Tests.Preview;

/// <summary>The user's preview stylesheet (ADR 0271, 0273) against the real file system. Waits are on events with a timeout guard, never fixed sleeps.</summary>
public sealed class UserStyleStoreTests : IDisposable
{
    private static readonly TimeSpan Guard = TimeSpan.FromSeconds(20);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "folio-userstyle-tests-" + Guid.NewGuid().ToString("N"));
    private readonly AppPaths _paths;

    public UserStyleStoreTests()
    {
        Directory.CreateDirectory(_root);
        _paths = AppPaths.Resolve(_root, _ => null, _ => throw new InvalidOperationException("Real known folders must not be used."));
    }

    private string StylesDirectory => _paths.StylesDirectory;

    private string CssFile => Path.Combine(StylesDirectory, UserStyleStore.FileName);

    private void Write(string css)
    {
        Directory.CreateDirectory(StylesDirectory);
        File.WriteAllText(CssFile, css);
    }

    private static UserStyleStoreOptions Fast(int maxBytes = UserStyleStoreOptions.DefaultMaxBytes) =>
        new() { Debounce = TimeSpan.FromMilliseconds(40), MaxBytes = maxBytes };

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup of a temp folder.
        }
    }

    [Fact]
    public void FilePath_IsPreviewCssInTheStylesFolderOfTheSettingsRoot()
    {
        using var store = new UserStyleStore(_paths);
        Assert.Equal(Path.Combine(_paths.RoamingRoot, "styles", "preview.css"), store.FilePath);
    }

    [Fact]
    public void MissingFile_MeansNothingToApply_AndCreatesNothing()
    {
        using var store = new UserStyleStore(_paths, Fast());

        Assert.Equal(UserStyleSnapshot.None, store.Current);
        Assert.False(Directory.Exists(StylesDirectory));
    }

    [Fact]
    public void ExistingFile_IsLoadedAtConstruction()
    {
        Write(".folio-markdown h1 { color: red; }");
        using var store = new UserStyleStore(_paths, Fast());

        Assert.Equal(UserStyleStatus.Loaded, store.Current.Status);
        Assert.Equal(".folio-markdown h1 { color: red; }", store.Current.Css);
    }

    [Fact]
    public void Utf8Bom_IsDropped_AndNonAsciiTextSurvives()
    {
        Directory.CreateDirectory(StylesDirectory);
        File.WriteAllBytes(CssFile, [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("/* héllo ☃ */ p { margin: 0 }")]);
        using var store = new UserStyleStore(_paths, Fast());

        Assert.Equal("/* héllo ☃ */ p { margin: 0 }", store.Current.Css);
    }

    [Fact]
    public void EmptyFile_IsLoadedAsEmptyCss()
    {
        Write(string.Empty);
        using var store = new UserStyleStore(_paths, Fast());

        Assert.Equal(new UserStyleSnapshot(string.Empty, UserStyleStatus.Loaded), store.Current);
    }

    [Fact]
    public void FileOfExactlyTheLimit_IsApplied_OneByteMoreIsNot()
    {
        Directory.CreateDirectory(StylesDirectory);
        File.WriteAllText(CssFile, new string('a', 100));
        using (var atLimit = new UserStyleStore(_paths, Fast(maxBytes: 100)))
        {
            Assert.Equal(UserStyleStatus.Loaded, atLimit.Current.Status);
            Assert.Equal(100, atLimit.Current.Css.Length);
        }

        File.WriteAllText(CssFile, new string('a', 101));
        using var over = new UserStyleStore(_paths, Fast(maxBytes: 100));
        Assert.Equal(UserStyleStatus.TooLarge, over.Current.Status);
        Assert.Equal(string.Empty, over.Current.Css);
        Assert.Contains("100", over.Current.Message ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void DefaultLimit_Is256KiB()
    {
        Assert.Equal(256 * 1024, UserStyleStoreOptions.DefaultMaxBytes);
        Assert.Equal(256 * 1024, new UserStyleStoreOptions().MaxBytes);
    }

    [Fact]
    public void LimitBelowOne_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new UserStyleStore(_paths, new UserStyleStoreOptions { MaxBytes = 0 }));
    }

    [Fact]
    public void StartWatching_CreatesTheStylesFolder_ButNotTheFile()
    {
        using var store = new UserStyleStore(_paths, Fast());
        Assert.False(Directory.Exists(StylesDirectory));

        store.StartWatching();

        Assert.True(Directory.Exists(StylesDirectory));
        Assert.False(File.Exists(CssFile));
    }

    [Fact]
    public async Task StartWatching_PicksUpAFileCreatedBetweenConstructionAndStart()
    {
        using var store = new UserStyleStore(_paths, Fast());
        using var recorder = new Recorder(store);
        Write("p { color: blue }");

        store.StartWatching();

        UserStyleSnapshot got = await recorder.WaitFor(s => s.Css.Length > 0);
        Assert.Equal("p { color: blue }", got.Css);
    }

    [Theory]
    [InlineData("inplace")]
    [InlineData("temp-rename")]
    [InlineData("delete-create")]
    [InlineData("vim")]
    public async Task ExternalEdit_AppliesLive_ForEachSavePattern(string pattern)
    {
        Write("p { color: red }");
        using var store = new UserStyleStore(_paths, Fast());
        using var recorder = new Recorder(store);
        store.StartWatching();

        const string Next = "p { color: green }";
        switch (pattern)
        {
            case "inplace":
                File.WriteAllText(CssFile, Next);
                break;
            case "temp-rename":
                File.WriteAllText(CssFile + ".agent.tmp", Next);
                File.Move(CssFile + ".agent.tmp", CssFile, overwrite: true);
                break;
            case "delete-create":
                File.Delete(CssFile);
                File.WriteAllText(CssFile, Next);
                break;
            case "vim":
                File.Move(CssFile, CssFile + "~");
                File.WriteAllText(CssFile, Next);
                File.Delete(CssFile + "~");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(pattern), pattern, null);
        }

        UserStyleSnapshot got = await recorder.WaitFor(s => s.Css == Next);
        Assert.Equal(UserStyleStatus.Loaded, got.Status);
        Assert.Equal(Next, store.Current.Css);
    }

    [Fact]
    public async Task DeletingTheFile_RemovesTheStylesheet_AndRecreatingItAppliesAgain()
    {
        Write("p { color: red }");
        using var store = new UserStyleStore(_paths, Fast());
        using var recorder = new Recorder(store);
        store.StartWatching();

        File.Delete(CssFile);
        UserStyleSnapshot gone = await recorder.WaitFor(s => s.Status == UserStyleStatus.Missing);
        Assert.Equal(string.Empty, gone.Css);

        File.WriteAllText(CssFile, "p { color: teal }");
        await recorder.WaitFor(s => s.Css == "p { color: teal }");
    }

    [Fact]
    public async Task GrowingPastTheLimit_RemovesTheStylesheet_ShrinkingAppliesAgain()
    {
        Write("p{}");
        using var store = new UserStyleStore(_paths, Fast(maxBytes: 64));
        using var recorder = new Recorder(store);
        store.StartWatching();

        File.WriteAllText(CssFile, new string('x', 65));
        UserStyleSnapshot big = await recorder.WaitFor(s => s.Status == UserStyleStatus.TooLarge);
        Assert.Equal(string.Empty, big.Css);

        File.WriteAllText(CssFile, "b{}");
        await recorder.WaitFor(s => s.Css == "b{}");
    }

    [Fact]
    public async Task OtherFilesInTheStylesFolder_AreIgnored()
    {
        Write("p{}");
        using var store = new UserStyleStore(_paths, Fast());
        using var recorder = new Recorder(store);
        store.StartWatching();

        File.WriteAllText(Path.Combine(StylesDirectory, "other.css"), "x{}");
        File.WriteAllText(Path.Combine(StylesDirectory, "preview.css.bak"), "y{}");
        // A real change afterwards proves the watcher ran and saw nothing in between.
        File.WriteAllText(CssFile, "q{}");

        await recorder.WaitFor(s => s.Css == "q{}");
        Assert.Equal(["q{}"], recorder.Seen.Select(s => s.Css));
    }

    [Fact]
    public async Task AnUnchangedRewrite_RaisesNothing()
    {
        Write("p{}");
        using var store = new UserStyleStore(_paths, Fast());
        using var recorder = new Recorder(store);
        store.StartWatching();

        File.WriteAllText(CssFile, "p{}");
        File.WriteAllText(CssFile, "p{}");
        File.WriteAllText(CssFile, "z{}");

        await recorder.WaitFor(s => s.Css == "z{}");
        Assert.Equal(["z{}"], recorder.Seen.Select(s => s.Css));
    }

    [Fact]
    public async Task ALockedFile_KeepsTheLastGoodStylesheet_AndAppliesWhenReleased()
    {
        Write("p { color: red }");
        using var store = new UserStyleStore(_paths, new UserStyleStoreOptions { Debounce = TimeSpan.FromMilliseconds(20), ReadRetries = 2 });
        using var recorder = new Recorder(store);
        // An exclusive open with no sharing: the store's FileShare.ReadWrite read cannot succeed. The store's own first
        // re-read in StartWatching meets it, retries, and then reports the file unreadable.
        using (var locked = new FileStream(CssFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            locked.Write("p { color: purple }"u8);
            locked.Flush();
            store.StartWatching();
            UserStyleSnapshot unreadable = await recorder.WaitFor(s => s.Status == UserStyleStatus.Unreadable);
            Assert.Equal("p { color: red }", unreadable.Css);
            Assert.NotNull(unreadable.Message);
        }

        File.WriteAllText(CssFile, "p { color: orange }");
        await recorder.WaitFor(s => s.Status == UserStyleStatus.Loaded && s.Css == "p { color: orange }");
    }

    [Fact]
    public async Task ASubscriberThatThrows_GoesToSubscriberFailed_NotTheWatcherThread()
    {
        Write("p{}");
        var failed = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var store = new UserStyleStore(_paths, new UserStyleStoreOptions
        {
            Debounce = TimeSpan.FromMilliseconds(30),
            SubscriberFailed = ex => failed.TrySetResult(ex),
        });
        store.Changed += (_, _) => throw new InvalidOperationException("boom");
        store.StartWatching();

        File.WriteAllText(CssFile, "q{}");

        Exception ex = await failed.Task.WaitAsync(Guard, TestContext.Current.CancellationToken);
        Assert.Equal("boom", ex.Message);
    }

    [Fact]
    public async Task AfterDispose_NothingIsRaised()
    {
        Write("p{}");
        var store = new UserStyleStore(_paths, Fast());
        using var recorder = new Recorder(store);
        store.StartWatching();
        store.Dispose();

        File.WriteAllText(CssFile, "q{}");
        await Task.Delay(300, TestContext.Current.CancellationToken); // a negative: nothing may arrive in several debounce periods

        Assert.Empty(recorder.Seen);
        Assert.Throws<ObjectDisposedException>(store.StartWatching);
    }

    private sealed class Recorder : IDisposable
    {
        private readonly UserStyleStore _store;
        private readonly object _lock = new();
        private readonly List<UserStyleSnapshot> _seen = [];
        private readonly List<(Func<UserStyleSnapshot, bool> Predicate, TaskCompletionSource<UserStyleSnapshot> Source)> _waiters = [];

        public Recorder(UserStyleStore store)
        {
            _store = store;
            store.Changed += OnChanged;
        }

        public IReadOnlyList<UserStyleSnapshot> Seen
        {
            get
            {
                lock (_lock)
                {
                    return [.. _seen];
                }
            }
        }

        public async Task<UserStyleSnapshot> WaitFor(Func<UserStyleSnapshot, bool> predicate)
        {
            var source = new TaskCompletionSource<UserStyleSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_lock)
            {
                UserStyleSnapshot? existing = _seen.FirstOrDefault(predicate);
                if (existing is not null)
                {
                    return existing;
                }

                _waiters.Add((predicate, source));
            }

            return await source.Task.WaitAsync(Guard, TestContext.Current.CancellationToken);
        }

        public void Dispose() => _store.Changed -= OnChanged;

        private void OnChanged(object? sender, UserStyleSnapshot snapshot)
        {
            List<TaskCompletionSource<UserStyleSnapshot>> done = [];
            lock (_lock)
            {
                _seen.Add(snapshot);
                for (int i = _waiters.Count - 1; i >= 0; i--)
                {
                    if (_waiters[i].Predicate(snapshot))
                    {
                        done.Add(_waiters[i].Source);
                        _waiters.RemoveAt(i);
                    }
                }
            }

            foreach (TaskCompletionSource<UserStyleSnapshot> source in done)
            {
                source.TrySetResult(snapshot);
            }
        }
    }
}
