using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Folio.Core.Latex;
using Folio.Core.Tests.Documents;
using Xunit;

namespace Folio.Core.Tests.Latex;

/// <summary>Tectonic acquisition with a fake HTTP handler: nothing here touches the network (folio-7kw.1, ADR 0013, 0202).</summary>
public class TectonicInstallerTests
{
    private static readonly Uri AssetUri = new("https://github.com/tectonic-typesetting/tectonic/releases/download/test/tectonic-test.zip");

    [Fact]
    public async Task Downloads_verifies_and_installs_the_executable()
    {
        using var temp = new TempDirectory();
        (byte[] zip, TectonicRelease release) = MakeRelease("fake tectonic");
        var handler = new FakeHandler(_ => Ok(zip));
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(handler), release);
        var reports = new List<TectonicInstallProgress>();

        string exe = await installer.EnsureInstalledAsync(new ListProgress<TectonicInstallProgress>(reports), TestContext.Current.CancellationToken);

        Assert.Equal(Path.Combine(temp.Path, "bin", release.Version, "tectonic.exe"), exe);
        Assert.Equal("fake tectonic", File.ReadAllText(exe));
        Assert.True(installer.IsInstalled);
        Assert.Equal(1, handler.Requests);
        Assert.Contains(reports, r => r.Phase == TectonicInstallPhase.Downloading && r.BytesReceived == zip.Length);
        Assert.Contains(reports, r => r.Phase == TectonicInstallPhase.Verifying);
        Assert.Equal(TectonicInstallPhase.Completed, reports[^1].Phase);
        // Only the version folder and the lock file remain: no download or extraction leftovers.
        Assert.Equal(new[] { release.Version, "install.lock" }, Directory.GetFileSystemEntries(Path.Combine(temp.Path, "bin")).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task Second_call_uses_the_installed_copy_without_network()
    {
        using var temp = new TempDirectory();
        (byte[] zip, TectonicRelease release) = MakeRelease("fake tectonic");
        var handler = new FakeHandler(_ => Ok(zip));
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(handler), release);

        await installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken);
        var again = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(new FakeHandler(_ => throw new InvalidOperationException("no network"))), release);
        string exe = await again.EnsureInstalledAsync(null, TestContext.Current.CancellationToken);

        Assert.True(File.Exists(exe));
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task Hash_mismatch_deletes_the_download_and_installs_nothing()
    {
        using var temp = new TempDirectory();
        (byte[] zip, TectonicRelease release) = MakeRelease("fake tectonic");
        byte[] tampered = (byte[])zip.Clone();
        tampered[^10] ^= 0xFF; // same size, different bytes
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(new FakeHandler(_ => Ok(tampered))), release);

        var ex = await Assert.ThrowsAsync<TectonicInstallException>(() => installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken));

        Assert.Contains("SHA-256", ex.Message);
        AssertNothingInstalled(temp.Path, release, installer);
    }

    [Fact]
    public async Task Size_mismatch_is_rejected_before_extracting()
    {
        using var temp = new TempDirectory();
        (byte[] zip, TectonicRelease release) = MakeRelease("fake tectonic");
        TectonicRelease wrongSize = release with { Size = zip.Length + 5 };
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(new FakeHandler(_ => Ok(zip))), wrongSize);

        var ex = await Assert.ThrowsAsync<TectonicInstallException>(() => installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken));

        Assert.Contains("must be exactly", ex.Message);
        AssertNothingInstalled(temp.Path, wrongSize, installer);
    }

    [Fact]
    public async Task Larger_than_expected_download_is_stopped_early()
    {
        using var temp = new TempDirectory();
        (byte[] zip, TectonicRelease release) = MakeRelease("fake tectonic");
        byte[] bigger = [.. zip, .. new byte[1024]];
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(new FakeHandler(_ => Ok(bigger))), release);

        var ex = await Assert.ThrowsAsync<TectonicInstallException>(() => installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken));

        Assert.Contains("larger than", ex.Message);
        AssertNothingInstalled(temp.Path, release, installer);
    }

    [Fact]
    public async Task Partial_download_that_breaks_off_installs_nothing_and_a_retry_succeeds()
    {
        using var temp = new TempDirectory();
        (byte[] zip, TectonicRelease release) = MakeRelease("fake tectonic");
        int call = 0;
        var handler = new FakeHandler(_ => Interlocked.Increment(ref call) == 1
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BreakingStream(zip, zip.Length / 2)) }
            : Ok(zip));
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(handler), release);

        var ex = await Assert.ThrowsAsync<TectonicInstallException>(() => installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken));
        Assert.Contains("could not download", ex.Message);
        AssertNothingInstalled(temp.Path, release, installer);

        string exe = await installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken);
        Assert.True(File.Exists(exe));
    }

    [Fact]
    public async Task Truncated_download_fails_the_size_check()
    {
        using var temp = new TempDirectory();
        (byte[] zip, TectonicRelease release) = MakeRelease("fake tectonic");
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(new FakeHandler(_ => Ok(zip[..^100]))), release);

        var ex = await Assert.ThrowsAsync<TectonicInstallException>(() => installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken));

        Assert.Contains("must be exactly", ex.Message);
        AssertNothingInstalled(temp.Path, release, installer);
    }

    [Fact]
    public async Task Http_error_status_is_reported_clearly()
    {
        using var temp = new TempDirectory();
        (_, TectonicRelease release) = MakeRelease("fake tectonic");
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound))), release);

        var ex = await Assert.ThrowsAsync<TectonicInstallException>(() => installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken));

        Assert.Contains("404", ex.Message);
        AssertNothingInstalled(temp.Path, release, installer);
    }

    [Fact]
    public async Task Cancel_during_the_download_leaves_nothing_behind()
    {
        using var temp = new TempDirectory();
        (byte[] zip, TectonicRelease release) = MakeRelease("fake tectonic");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var gate = new GatedStream(zip, zip.Length / 2);
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(new FakeHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(gate) })), release);

        Task<string> install = installer.EnsureInstalledAsync(null, cts.Token);
        await gate.ReachedGate.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => install);
        AssertNothingInstalled(temp.Path, release, installer);
    }

    [Fact]
    public async Task Stalled_download_fails_with_a_clear_message()
    {
        using var temp = new TempDirectory();
        (byte[] zip, TectonicRelease release) = MakeRelease("fake tectonic");
        var gate = new GatedStream(zip, zip.Length / 2); // never released: the server stops sending
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(new FakeHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(gate) })), release,
            new TectonicInstallerOptions { StallTimeout = TimeSpan.FromMilliseconds(300) });

        var ex = await Assert.ThrowsAsync<TectonicInstallException>(() => installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken));

        Assert.Contains("stalled", ex.Message);
        AssertNothingInstalled(temp.Path, release, installer);
    }

    [Fact]
    public async Task Concurrent_requests_download_once()
    {
        using var temp = new TempDirectory();
        (byte[] zip, TectonicRelease release) = MakeRelease("fake tectonic");
        var gate = new GatedStream(zip, zip.Length / 2);
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(gate) });
        var options = new TectonicInstallerOptions { LockPollInterval = TimeSpan.FromMilliseconds(20) };
        var layout = new TectonicLayout(temp.Path);
        // Two installer instances stand for two windows or two Folio processes sharing the cache folder.
        var first = new TectonicInstaller(layout, new HttpClient(handler), release, options);
        var second = new TectonicInstaller(layout, new HttpClient(handler), release, options);
        var secondReports = new List<TectonicInstallProgress>();

        Task<string> a = first.EnsureInstalledAsync(null, TestContext.Current.CancellationToken);
        await gate.ReachedGate.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Task<string> b = second.EnsureInstalledAsync(new ListProgress<TectonicInstallProgress>(secondReports), TestContext.Current.CancellationToken);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.False(b.IsCompleted);
        gate.Release();

        string[] paths = await Task.WhenAll(a, b);

        Assert.Equal(paths[0], paths[1]);
        Assert.Equal(1, handler.Requests);
        Assert.Contains(secondReports, r => r.Phase == TectonicInstallPhase.WaitingForOtherInstall);
    }

    [Fact]
    public async Task An_unverified_leftover_folder_is_replaced()
    {
        using var temp = new TempDirectory();
        (byte[] zip, TectonicRelease release) = MakeRelease("good tectonic");
        string versionDir = Path.Combine(temp.Path, "bin", release.Version);
        Directory.CreateDirectory(versionDir);
        File.WriteAllText(Path.Combine(versionDir, "tectonic.exe"), "half written"); // no verified marker
        File.WriteAllText(Path.Combine(temp.Path, "bin", "0.0.1.download-abc.zip"), "stale");
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(new FakeHandler(_ => Ok(zip))), release);

        Assert.False(installer.IsInstalled);
        string exe = await installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal("good tectonic", File.ReadAllText(exe));
        Assert.False(File.Exists(Path.Combine(temp.Path, "bin", "0.0.1.download-abc.zip")));
    }

    [Fact]
    public void Plain_http_is_refused()
    {
        using var temp = new TempDirectory();
        (_, TectonicRelease release) = MakeRelease("x");

        Assert.Throws<ArgumentException>(() => new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(), release with { DownloadUri = new Uri("http://example.invalid/t.zip") }));
    }

    [Fact]
    public void Pinned_release_is_the_reviewed_msvc_asset()
    {
        TectonicRelease pinned = TectonicRelease.PinnedFor(mac: false, Architecture.X64);

        Assert.Equal("0.17.0", pinned.Version);
        Assert.Equal("https", pinned.DownloadUri.Scheme);
        Assert.Equal("github.com", pinned.DownloadUri.Host);
        Assert.EndsWith("tectonic-0.17.0-x86_64-pc-windows-msvc.zip", pinned.DownloadUri.AbsolutePath);
        Assert.Equal(21_060_223, pinned.Size);
        Assert.Matches("^[0-9a-f]{64}$", pinned.Sha256);
    }

    [Theory]
    [InlineData(Architecture.Arm64, "tectonic-0.17.0-aarch64-apple-darwin.tar.gz", 21_704_674)]
    [InlineData(Architecture.X64, "tectonic-0.17.0-x86_64-apple-darwin.tar.gz", 21_790_177)]
    public void Pinned_release_for_macOS_is_the_reviewed_asset_of_its_processor(Architecture architecture, string asset, long size)
    {
        TectonicRelease pinned = TectonicRelease.PinnedFor(mac: true, architecture);

        Assert.Equal(TectonicRelease.PinnedFor(mac: false, architecture).Version, pinned.Version);
        Assert.Equal("https", pinned.DownloadUri.Scheme);
        Assert.Equal("github.com", pinned.DownloadUri.Host);
        Assert.EndsWith("/" + asset, pinned.DownloadUri.AbsolutePath);
        Assert.Equal(size, pinned.Size);
        Assert.Matches("^[0-9a-f]{64}$", pinned.Sha256);
        Assert.Equal("tectonic", pinned.ExecutableName);
    }

    [Fact]
    public async Task A_tar_gz_installs_only_the_executable_and_makes_it_runnable()
    {
        using var temp = new TempDirectory();
        (byte[] archive, TectonicRelease release) = MakeTarGz(("LICENSE", "text"), ("sub/tectonic", "not this one"), ("tectonic", "fake tectonic"));
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(new FakeHandler(_ => Ok(archive))), release);

        string exe = await installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken);

        Assert.Equal("fake tectonic", File.ReadAllText(exe));
        Assert.Equal([".folio-verified", "tectonic"], Directory.GetFileSystemEntries(Path.GetDirectoryName(exe)!).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { release.Version, "install.lock" }, Directory.GetFileSystemEntries(Path.Combine(temp.Path, "bin")).Select(Path.GetFileName).Order());
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(exe));
        }
    }

    [Fact]
    public async Task A_tar_gz_without_the_executable_installs_nothing()
    {
        using var temp = new TempDirectory();
        (byte[] archive, TectonicRelease release) = MakeTarGz(("LICENSE", "text"));
        var installer = new TectonicInstaller(new TectonicLayout(temp.Path), new HttpClient(new FakeHandler(_ => Ok(archive))), release);

        var ex = await Assert.ThrowsAsync<TectonicInstallException>(() => installer.EnsureInstalledAsync(null, TestContext.Current.CancellationToken));

        Assert.Contains("does not contain tectonic", ex.Message);
        AssertNothingInstalled(temp.Path, release, installer);
    }

    private static (byte[] Archive, TectonicRelease Release) MakeTarGz(params (string Name, string Content)[] files)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip))
        {
            foreach ((string name, string content) in files)
            {
                // The mode is left at the format's default (not executable): the installer must not depend on it.
                tar.WriteEntry(new UstarTarEntry(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content)) });
            }
        }

        byte[] bytes = buffer.ToArray();
        var uri = new Uri("https://github.com/tectonic-typesetting/tectonic/releases/download/test/tectonic-test.tar.gz");
        return (bytes, new TectonicRelease("9.9.9-test", uri, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)), "tectonic"));
    }

    private static void AssertNothingInstalled(string root, TectonicRelease release, TectonicInstaller installer)
    {
        Assert.False(installer.IsInstalled);
        Assert.False(Directory.Exists(Path.Combine(root, "bin", release.Version)));
        string[] leftovers = Directory.GetFileSystemEntries(Path.Combine(root, "bin")).Select(Path.GetFileName).Where(n => n != "install.lock").OfType<string>().ToArray();
        Assert.Empty(leftovers);
    }

    private static (byte[] Zip, TectonicRelease Release) MakeRelease(string exeContent)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.CreateEntry("tectonic.exe");
            using (var writer = new StreamWriter(entry.Open()))
            {
                writer.Write(exeContent);
            }

            // Incompressible padding in a second entry so the download spans several reads; the installer extracts only the exe.
            byte[] padding = new byte[300_000];
            new Random(42).NextBytes(padding);
            using Stream pad = zip.CreateEntry("LICENSE", CompressionLevel.NoCompression).Open();
            pad.Write(padding);
        }

        byte[] bytes = buffer.ToArray();
        var release = new TectonicRelease("9.9.9-test", AssetUri, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)), "tectonic.exe");
        return (bytes, release);
    }

    private static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    /// <summary>Serves canned responses and counts requests; never opens a socket.</summary>
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        private int _requests;

        public int Requests => _requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            Assert.Equal(Uri.UriSchemeHttps, request.RequestUri!.Scheme);
            return Task.FromResult(respond(request));
        }
    }

    /// <summary>Returns the first bytes, then throws as a dropped connection does.</summary>
    private sealed class BreakingStream(byte[] data, int breakAt) : MemoryStream(data[..breakAt])
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            int n = base.Read(buffer, offset, count);
            return n > 0 ? n : throw new IOException("The connection was reset.");
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            int n = await base.ReadAsync(buffer, cancellationToken);
            return n > 0 ? n : throw new IOException("The connection was reset.");
        }
    }

    /// <summary>Serves bytes up to a gate, then waits (honouring cancellation) until <see cref="Release"/> is called.</summary>
    private sealed class GatedStream(byte[] data, int gateAt) : Stream
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _open = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _position;

        public Task ReachedGate => _reached.Task;

        public void Release() => _open.TrySetResult();

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => data.Length;

        public override long Position { get => _position; set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_position >= gateAt && !_open.Task.IsCompleted)
            {
                _reached.TrySetResult();
                await _open.Task.WaitAsync(cancellationToken);
            }

            int limit = _open.Task.IsCompleted ? data.Length : gateAt;
            int n = Math.Min(buffer.Length, limit - _position);
            data.AsMemory(_position, n).CopyTo(buffer);
            _position += n;
            return n;
        }

        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

/// <summary>Collects progress reports synchronously (no synchronization context).</summary>
internal sealed class ListProgress<T>(List<T> items) : IProgress<T>
{
    public void Report(T value)
    {
        lock (items)
        {
            items.Add(value);
        }
    }
}
