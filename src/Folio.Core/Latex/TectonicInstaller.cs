using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using Folio.Core.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Core.Latex;

/// <summary>Gives the path of a Tectonic executable that is ready to run, installing it first when needed.</summary>
public interface ITectonicProvider
{
    /// <summary>The release this provider installs and runs.</summary>
    TectonicRelease Release { get; }

    /// <summary>True when the pinned release is installed and verified, so <see cref="EnsureInstalledAsync"/> needs no network.</summary>
    bool IsInstalled { get; }

    /// <summary>
    /// Returns the full path of the Tectonic executable, downloading and verifying the pinned release first when it is not
    /// installed. One download at a time across windows and Folio processes; a caller that waited for another's download
    /// gets the result without downloading again.
    /// </summary>
    /// <param name="progress">Download progress (may be null).</param>
    /// <param name="cancellationToken">Cancels the wait or the download; a cancelled download leaves nothing installed.</param>
    /// <exception cref="TectonicInstallException">The download failed, or the file is not exactly the pinned release.</exception>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    Task<string> EnsureInstalledAsync(IProgress<TectonicInstallProgress>? progress, CancellationToken cancellationToken);
}

/// <summary>Which step of installing Tectonic is running.</summary>
public enum TectonicInstallPhase
{
    /// <summary>Waiting for another window or Folio process that is installing it.</summary>
    WaitingForOtherInstall = 0,

    /// <summary>Downloading the release asset.</summary>
    Downloading,

    /// <summary>Checking size and SHA-256.</summary>
    Verifying,

    /// <summary>Unpacking the verified archive.</summary>
    Extracting,

    /// <summary>Installed and ready.</summary>
    Completed,
}

/// <summary>Progress of a Tectonic install.</summary>
/// <param name="Phase">The step.</param>
/// <param name="BytesReceived">Bytes downloaded so far.</param>
/// <param name="TotalBytes">The pinned size of the download.</param>
public sealed record TectonicInstallProgress(TectonicInstallPhase Phase, long BytesReceived, long TotalBytes);

/// <summary>Why Tectonic could not be installed. The message is written for the user.</summary>
public sealed class TectonicInstallException : Exception
{
    public TectonicInstallException()
    {
    }

    public TectonicInstallException(string message)
        : base(message)
    {
    }

    public TectonicInstallException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Timing for <see cref="TectonicInstaller"/>.</summary>
public sealed record TectonicInstallerOptions
{
    /// <summary>The download fails when no bytes arrive for this long.</summary>
    public TimeSpan StallTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>How long to wait for another window or process that holds the install lock before failing.</summary>
    public TimeSpan LockWaitTimeout { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>How often a waiting caller retries the install lock.</summary>
    public TimeSpan LockPollInterval { get; init; } = TimeSpan.FromMilliseconds(250);
}

/// <summary>
/// Downloads the pinned Tectonic release on first use (ADR 0013, 0202): HTTPS download into
/// <c>Cache\Tectonic\bin</c>, exact size and SHA-256 check <b>before</b> extracting, extraction into a temp folder that is
/// renamed into place, and deletion with a clear error on any mismatch. The network goes through the given
/// <see cref="HttpClient"/> (tests pass a fake handler).
/// </summary>
public sealed class TectonicInstaller : ITectonicProvider
{
    private const string VerifiedMarkerName = ".folio-verified";
    private const int BufferSize = 81920;

    private readonly TectonicLayout _layout;
    private readonly HttpClient _http;
    private readonly TectonicInstallerOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _log;

    /// <param name="layout">Folio's Tectonic folders.</param>
    /// <param name="http">The client used for the download. Its <see cref="HttpClient.Timeout"/> should be infinite or long: the stall timeout guards the transfer.</param>
    /// <param name="release">The release to install; null for <see cref="TectonicRelease.Pinned"/>.</param>
    /// <param name="options">Timing; null for the defaults.</param>
    /// <param name="timeProvider">Clock; null for the system clock.</param>
    /// <param name="loggerFactory">Logging; null for none.</param>
    public TectonicInstaller(
        TectonicLayout layout,
        HttpClient http,
        TectonicRelease? release = null,
        TectonicInstallerOptions? options = null,
        TimeProvider? timeProvider = null,
        ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(http);
        _layout = layout;
        _http = http;
        Release = release ?? TectonicRelease.Pinned;
        _options = options ?? new TectonicInstallerOptions();
        _time = timeProvider ?? TimeProvider.System;
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<TectonicInstaller>();
        if (Release.DownloadUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("The Tectonic download must use HTTPS.", nameof(release));
        }
    }

    /// <inheritdoc/>
    public TectonicRelease Release { get; }

    /// <inheritdoc/>
    public bool IsInstalled => IsVerifiedInstall(_layout.VersionDirectory(Release));

    /// <inheritdoc/>
    public async Task<string> EnsureInstalledAsync(IProgress<TectonicInstallProgress>? progress, CancellationToken cancellationToken)
    {
        string executable = _layout.Executable(Release);
        if (IsInstalled)
        {
            return executable;
        }

        CacheFileLock installLock;
        using (var lockWait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            lockWait.CancelAfter(_options.LockWaitTimeout);
            CacheFileLock? immediate = CacheFileLock.TryAcquire(EnsureBinDirectory());
            if (immediate is null)
            {
                progress?.Report(new TectonicInstallProgress(TectonicInstallPhase.WaitingForOtherInstall, 0, Release.Size));
                _log.LogInformation("Tectonic {Version}: waiting for another install to finish", Release.Version);
            }

            try
            {
                installLock = immediate ?? await CacheFileLock.AcquireAsync(_layout.InstallLockFile, _options.LockPollInterval, _time, lockWait.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TectonicInstallException(
                    $"Another Folio window has been installing the LaTeX engine (Tectonic {Release.Version}) for more than "
                    + $"{_options.LockWaitTimeout.TotalMinutes:0} minutes. Close other Folio windows and try again.");
            }
        }

        using (installLock)
        {
            // Whoever held the lock before us may have finished the install.
            if (IsInstalled)
            {
                progress?.Report(new TectonicInstallProgress(TectonicInstallPhase.Completed, Release.Size, Release.Size));
                return executable;
            }

            RemoveLeftovers();
            await InstallAsync(progress, cancellationToken).ConfigureAwait(false);
            progress?.Report(new TectonicInstallProgress(TectonicInstallPhase.Completed, Release.Size, Release.Size));
            return executable;
        }
    }

    private string EnsureBinDirectory()
    {
        Directory.CreateDirectory(_layout.BinDirectory);
        return _layout.InstallLockFile;
    }

    private bool IsVerifiedInstall(string versionDirectory)
    {
        try
        {
            string marker = Path.Combine(versionDirectory, VerifiedMarkerName);
            return File.Exists(Path.Combine(versionDirectory, Release.ExecutableName)) && File.Exists(marker)
                && string.Equals(System.Text.Encoding.UTF8.GetString(IO.SharedFile.ReadUpTo(marker, 256)).Trim(), Release.Sha256, StringComparison.Ordinal);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task InstallAsync(IProgress<TectonicInstallProgress>? progress, CancellationToken cancellationToken)
    {
        string token = Guid.NewGuid().ToString("N")[..12];
        string download = Path.Combine(_layout.BinDirectory, $"{Release.Version}.download-{token}{(Release.IsTarGz ? ".tar.gz" : ".zip")}");
        string extract = Path.Combine(_layout.BinDirectory, $"{Release.Version}.extract-{token}");
        string target = _layout.VersionDirectory(Release);
        long started = _time.GetTimestamp();
        _log.LogInformation("Tectonic {Version}: downloading {Size} bytes", Release.Version, Release.Size);
        try
        {
            string actualSha = await DownloadAsync(download, progress, cancellationToken).ConfigureAwait(false);
            progress?.Report(new TectonicInstallProgress(TectonicInstallPhase.Verifying, Release.Size, Release.Size));
            long actualSize = new FileInfo(download).Length;
            if (actualSize != Release.Size)
            {
                throw new TectonicInstallException(
                    $"The LaTeX engine download (Tectonic {Release.Version}) is {actualSize:N0} bytes, but it must be exactly "
                    + $"{Release.Size:N0} bytes. The download was deleted and nothing was installed. Try again; if this keeps "
                    + "happening, something between this computer and github.com is changing the file.");
            }

            if (!string.Equals(actualSha, Release.Sha256, StringComparison.Ordinal))
            {
                throw new TectonicInstallException(
                    $"The LaTeX engine download (Tectonic {Release.Version}) failed its SHA-256 check (expected {Release.Sha256}, "
                    + $"got {actualSha}). The download was deleted and nothing was installed.");
            }

            progress?.Report(new TectonicInstallProgress(TectonicInstallPhase.Extracting, Release.Size, Release.Size));
            Extract(download, extract);
            await File.WriteAllTextAsync(Path.Combine(extract, VerifiedMarkerName), Release.Sha256, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(target))
            {
                // An unverified folder (no marker or a different hash): an interrupted older install. Replace it.
                Directory.Delete(target, recursive: true);
            }

            Directory.Move(extract, target);
            _log.LogInformation("Tectonic {Version}: installed in {Ms} ms", Release.Version, (long)_time.GetElapsedTime(started).TotalMilliseconds);
        }
        catch (Exception ex) when (ex is not TectonicInstallException and not OperationCanceledException)
        {
            _log.LogWarning(ex, "Tectonic {Version}: install failed", Release.Version);
            throw new TectonicInstallException(
                $"Folio could not download the LaTeX engine (Tectonic {Release.Version}) from github.com: {ex.Message} "
                + "LaTeX documents need it once; check the network connection and try again.", ex);
        }
        catch (TectonicInstallException ex)
        {
            _log.LogWarning("Tectonic {Version}: install rejected: {Message}", Release.Version, ex.Message);
            throw;
        }
        finally
        {
            TryDeleteFile(download);
            TryDeleteDirectory(extract);
        }
    }

    /// <summary>Streams the asset to <paramref name="path"/>, hashing as it goes; returns the lowercase hex SHA-256.</summary>
    private async Task<string> DownloadAsync(string path, IProgress<TectonicInstallProgress>? progress, CancellationToken cancellationToken)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stall.CancelAfter(_options.StallTimeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Release.DownloadUri);
            using HttpResponseMessage response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new TectonicInstallException(
                    $"github.com answered {(int)response.StatusCode} {response.ReasonPhrase} for the LaTeX engine download "
                    + $"(Tectonic {Release.Version}). Nothing was installed; try again later.");
            }

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using Stream body = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Delete, BufferSize, FileOptions.Asynchronous);
            byte[] buffer = new byte[BufferSize];
            long received = 0;
            long lastReported = -1;
            progress?.Report(new TectonicInstallProgress(TectonicInstallPhase.Downloading, 0, Release.Size));
            while (true)
            {
                stall.CancelAfter(_options.StallTimeout);
                int read = await body.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                received += read;
                if (received > Release.Size)
                {
                    throw new TectonicInstallException(
                        $"The LaTeX engine download (Tectonic {Release.Version}) is larger than the expected {Release.Size:N0} bytes. "
                        + "The download was deleted and nothing was installed.");
                }

                hash.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), stall.Token).ConfigureAwait(false);
                if (received - lastReported >= 256 * 1024 || received == Release.Size)
                {
                    lastReported = received;
                    progress?.Report(new TectonicInstallProgress(TectonicInstallPhase.Downloading, received, Release.Size));
                }
            }

            await file.FlushAsync(stall.Token).ConfigureAwait(false);
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TectonicInstallException(
                $"The LaTeX engine download (Tectonic {Release.Version}) stalled: no data arrived for "
                + $"{_options.StallTimeout.TotalSeconds:0} seconds. Nothing was installed; check the network connection and try again.");
        }
    }

    /// <summary>Extracts only the executable from the verified archive into a new folder.</summary>
    private void Extract(string archivePath, string folder)
    {
        Directory.CreateDirectory(folder);
        using var stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Delete);
        string executable = Path.Combine(folder, Release.ExecutableName);
        if (Release.IsTarGz)
        {
            ExtractFromTarGz(stream, executable);
            return;
        }

        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        ZipArchiveEntry? entry = zip.Entries.FirstOrDefault(e => string.Equals(e.FullName, Release.ExecutableName, StringComparison.OrdinalIgnoreCase))
            ?? throw ExecutableMissing();
        entry.ExtractToFile(executable, overwrite: false);
    }

    private void ExtractFromTarGz(Stream archive, string executable)
    {
        using var gzip = new GZipStream(archive, CompressionMode.Decompress);
        using var tar = new TarReader(gzip);
        while (tar.GetNextEntry() is { } entry)
        {
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)
                || entry.DataStream is not { } content
                || !string.Equals(entry.Name, Release.ExecutableName, StringComparison.Ordinal))
            {
                continue;
            }

            using (var file = new FileStream(executable, FileMode.CreateNew, FileAccess.Write, IO.SharedFile.Sharing))
            {
                content.CopyTo(file);
            }

            if (!OperatingSystem.IsWindows())
            {
                // Not the mode in the archive: it must be runnable, and only the user may change it.
                File.SetUnixFileMode(executable, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            return;
        }

        throw ExecutableMissing();
    }

    private TectonicInstallException ExecutableMissing() =>
        new($"The LaTeX engine download (Tectonic {Release.Version}) passed its checks but does not contain {Release.ExecutableName}.");

    /// <summary>Removes downloads and extractions left by an install that was killed (we hold the lock, so none is live).</summary>
    private void RemoveLeftovers()
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(_layout.BinDirectory, "*.download-*"))
            {
                TryDeleteFile(file);
            }

            foreach (string dir in Directory.EnumerateDirectories(_layout.BinDirectory, "*.extract-*"))
            {
                TryDeleteDirectory(dir);
            }
        }
        catch (IOException ex)
        {
            _log.LogDebug(ex, "Tectonic: could not list leftovers in {Folder}", LogPrivacy.HashPath(_layout.BinDirectory));
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
