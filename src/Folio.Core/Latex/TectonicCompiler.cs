using System.Security.Cryptography;
using System.Text;
using Folio.Core.IO;
using Folio.Core.Logging;
using Folio.Core.Paths;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Folio.Core.Latex;

/// <summary>Compiles a LaTeX root document to PDF (SPEC 5.5). A seam: the build service and view models depend on this.</summary>
public interface ILatexCompiler
{
    /// <summary>
    /// Compiles <paramref name="rootPath"/> once. Never writes next to the user's files: all output goes to a Folio-owned
    /// build folder under the cache (SPEC 5.3, ADR 0202). Never throws for build problems; they are in the result.
    /// </summary>
    /// <param name="rootPath">The root document (full path), usually from <see cref="LatexSources.ResolveRoot"/>.</param>
    /// <param name="progress">Progress (engine install, package downloads, TeX run); may be null.</param>
    /// <param name="cancellationToken">Cancels the compile: the Tectonic process tree is killed and the result is <see cref="LatexCompileStatus.Cancelled"/>.</param>
    Task<LatexCompileResult> CompileAsync(string rootPath, IProgress<LatexCompileProgress>? progress, CancellationToken cancellationToken);

    /// <summary>The folder whose <c>out</c> subfolder holds the last good PDF of <paramref name="rootPath"/>.</summary>
    string BuildDirectoryFor(string rootPath);
}

/// <summary>How a compile ended.</summary>
public enum LatexCompileStatus
{
    /// <summary>A PDF was produced (there may still be warnings).</summary>
    Succeeded = 0,

    /// <summary>TeX reported errors or produced no PDF; the previous good PDF, if any, is kept.</summary>
    Failed,

    /// <summary>Cancelled (a newer compile replaced it, or the caller gave up).</summary>
    Cancelled,

    /// <summary>Killed because it ran too long or a package download stalled.</summary>
    TimedOut,

    /// <summary>Tectonic could not be installed or started.</summary>
    EngineUnavailable,
}

/// <summary>What a compile is doing.</summary>
public enum LatexCompilePhase
{
    /// <summary>Downloading or waiting for the Tectonic binary (first use).</summary>
    InstallingEngine = 0,

    /// <summary>Waiting for another compile of the same document (another window or Folio process).</summary>
    WaitingForBuildFolder,

    /// <summary>Tectonic started.</summary>
    Starting,

    /// <summary>Tectonic is downloading TeX support files (first use of a package).</summary>
    DownloadingPackages,

    /// <summary>Tectonic is building its LaTeX format file (first run with an empty cache).</summary>
    GeneratingFormat,

    /// <summary>The TeX engine, BibTeX or xdvipdfmx is running.</summary>
    Compiling,
}

/// <summary>Progress of one compile.</summary>
/// <param name="Phase">The step.</param>
/// <param name="Message">A short line for a status bar.</param>
/// <param name="FilesDownloaded">TeX support files downloaded so far in this compile.</param>
/// <param name="Install">The engine download's progress during <see cref="LatexCompilePhase.InstallingEngine"/>.</param>
public sealed record LatexCompileProgress(LatexCompilePhase Phase, string Message, int FilesDownloaded = 0, TectonicInstallProgress? Install = null);

/// <summary>How long a compile's steps took.</summary>
/// <param name="EngineInstall">Getting the engine ready (zero when it was installed already).</param>
/// <param name="Compile">The Tectonic run.</param>
/// <param name="Total">Everything, including waiting for the build folder.</param>
public sealed record LatexCompileTimings(TimeSpan EngineInstall, TimeSpan Compile, TimeSpan Total);

/// <summary>The outcome of one compile.</summary>
/// <param name="Status">How it ended.</param>
/// <param name="RootPath">The document compiled.</param>
/// <param name="OutputDirectory">The Folio-owned folder the last good PDF is kept in.</param>
/// <param name="PdfPath">The new PDF; null unless <see cref="LatexCompileStatus.Succeeded"/>.</param>
/// <param name="SyncTexPath">The SyncTeX file next to the PDF, when Tectonic wrote one.</param>
/// <param name="Message">One line for the user: what happened, and for failures what to do.</param>
/// <param name="Diagnostics">Errors and warnings with file and line.</param>
/// <param name="LogText">The TeX <c>.log</c>, when one was written.</param>
/// <param name="ConsoleOutput">Tectonic's console lines.</param>
/// <param name="Dependencies">Files on disk the document reads (root, <c>\input</c>/<c>\include</c>d files, <c>.bib</c>), for watching.</param>
/// <param name="ExitCode">Tectonic's exit code; null when it did not run to completion.</param>
/// <param name="FilesDownloaded">TeX support files Tectonic downloaded during this compile.</param>
/// <param name="Timings">Durations.</param>
public sealed record LatexCompileResult(
    LatexCompileStatus Status,
    string RootPath,
    string OutputDirectory,
    string? PdfPath,
    string? SyncTexPath,
    string Message,
    IReadOnlyList<LatexDiagnostic> Diagnostics,
    string? LogText,
    IReadOnlyList<string> ConsoleOutput,
    IReadOnlyList<string> Dependencies,
    int? ExitCode,
    int FilesDownloaded,
    LatexCompileTimings Timings)
{
    /// <summary>
    /// True when a file the document reads changed while this compile ran (set by <see cref="LatexBuildService"/>): the PDF is usable
    /// but not of the newest state, so do not show it as current. Another compile follows without being asked for.
    /// </summary>
    public bool SourcesChanged { get; init; }
}

/// <summary>Limits for <see cref="TectonicCompiler"/> (ADR 0202).</summary>
public sealed record TectonicCompilerOptions
{
    /// <summary>A compile is killed after this long. Generous: the first compile downloads the format's files too.</summary>
    public TimeSpan CompileTimeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>A compile is killed when Tectonic has said it is downloading a file and then nothing more for this long.</summary>
    public TimeSpan DownloadStallTimeout { get; init; } = TimeSpan.FromSeconds(90);

    /// <summary>How often the time limits are checked.</summary>
    public TimeSpan WatchdogInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How often a compile waiting for the same document's build folder retries.</summary>
    public TimeSpan BuildLockPollInterval { get; init; } = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// The longest a compile waits for the same document's build folder. Longer than <see cref="CompileTimeout"/>, so a holder that
    /// works has ended by then; one that does not (a suspended process, a folder that may not be written) is given up on.
    /// </summary>
    public TimeSpan BuildLockTimeout { get; init; } = TimeSpan.FromMinutes(6);

    /// <summary>The most console lines kept in a result.</summary>
    public int MaxConsoleLines { get; init; } = 5000;

    /// <summary>The most of a <c>.log</c> read for parsing.</summary>
    public int MaxLogBytes { get; init; } = 16 * 1024 * 1024;
}

/// <summary>
/// Runs Tectonic as an external process (ADR 0013, 0202): <c>--untrusted</c> (no shell escape, no extra search paths),
/// SyncTeX on, logs kept, output into <c>Cache\Tectonic\builds\&lt;name&gt;-&lt;hash&gt;\staging</c>, then the PDF,
/// SyncTeX and log are moved into <c>...\out</c> only when the compile succeeded, so a failed compile keeps the last good PDF.
/// <c>TECTONIC_CACHE_DIR</c> points into Folio's cache. One compile per root document at a time across processes.
/// </summary>
public sealed class TectonicCompiler : ILatexCompiler
{
    private const string DownloadingNote = "note: downloading ";

    private readonly ITectonicProvider _engine;
    private readonly IExternalProcessRunner _runner;
    private readonly TectonicLayout _layout;
    private readonly TectonicCompilerOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _log;

    public TectonicCompiler(
        ITectonicProvider engine,
        TectonicLayout layout,
        IExternalProcessRunner? runner = null,
        TectonicCompilerOptions? options = null,
        TimeProvider? timeProvider = null,
        ILoggerFactory? loggerFactory = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(layout);
        _engine = engine;
        _layout = layout;
        _runner = runner ?? ExternalProcessRunner.Instance;
        _options = options ?? new TectonicCompilerOptions();
        _time = timeProvider ?? TimeProvider.System;
        _log = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<TectonicCompiler>();
    }

    /// <inheritdoc/>
    public string BuildDirectoryFor(string rootPath)
    {
        string full = Path.GetFullPath(rootPath);
        string normalized = PathIdentity.CaseKey(full.Replace('/', '\\'));
        string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))[..16];
        string name = new(Path.GetFileNameWithoutExtension(full).Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_').Take(40).ToArray());
        return Path.Combine(_layout.BuildsDirectory, name.Length == 0 ? hash : $"{name}-{hash}");
    }

    /// <inheritdoc/>
    public async Task<LatexCompileResult> CompileAsync(string rootPath, IProgress<LatexCompileProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(rootPath);
        string root = Path.GetFullPath(rootPath);
        string rootDirectory = Path.GetDirectoryName(root)!;
        string buildDirectory = BuildDirectoryFor(root);
        string outDirectory = Path.Combine(buildDirectory, "out");
        long started = _time.GetTimestamp();
        string tag = LogPrivacy.HashPath(root);

        LatexCompileResult Early(LatexCompileStatus status, string message, TimeSpan install) =>
            new(status, root, outDirectory, null, null, message, [], null, [], LatexSources.FindDependencies(root), null, 0,
                new LatexCompileTimings(install, TimeSpan.Zero, _time.GetElapsedTime(started)));

        // 0. The engine would open the network files the document names; `--untrusted` is not documented to stop that (ADR 0202).
        if (LatexSources.FindNetworkInputs(root) is { Count: > 0 } network)
        {
            _log.LogInformation("LaTeX compile of {Root} not started: it names {Count} files on the network", tag, network.Count);
            string names = string.Join(", ", network.Take(3)) + (network.Count > 3 ? $" and {network.Count - 3} more" : string.Empty);
            return Early(LatexCompileStatus.Failed, $"Not compiled: this document reads from the network: {names}. {LatexSources.NetworkAdvice}", TimeSpan.Zero);
        }

        // 1. The engine (first use downloads it).
        string executable;
        TimeSpan installTime = TimeSpan.Zero;
        try
        {
            if (!_engine.IsInstalled)
            {
                progress?.Report(new LatexCompileProgress(LatexCompilePhase.InstallingEngine, $"Downloading the LaTeX engine (Tectonic {_engine.Release.Version})..."));
            }

            var installProgress = progress is null ? null : new SyncProgress<TectonicInstallProgress>(p =>
                progress.Report(new LatexCompileProgress(LatexCompilePhase.InstallingEngine, DescribeInstall(p), 0, p)));
            long installStart = _time.GetTimestamp();
            executable = await _engine.EnsureInstalledAsync(installProgress, cancellationToken).ConfigureAwait(false);
            installTime = _time.GetElapsedTime(installStart);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Early(LatexCompileStatus.Cancelled, "The LaTeX build was cancelled.", installTime);
        }
        catch (TectonicInstallException ex)
        {
            return Early(LatexCompileStatus.EngineUnavailable, ex.Message, installTime);
        }

        // 2. One compile of this document at a time, across windows and processes.
        CacheFileLock buildLock;
        try
        {
            Directory.CreateDirectory(buildDirectory);
            string lockPath = Path.Combine(buildDirectory, "build.lock");
            CacheFileLock? immediate = CacheFileLock.TryAcquire(lockPath);
            if (immediate is null)
            {
                progress?.Report(new LatexCompileProgress(LatexCompilePhase.WaitingForBuildFolder, "Waiting for another build of this document..."));
            }

            using var limit = new CancellationTokenSource(_options.BuildLockTimeout, _time);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
            buildLock = immediate ?? await CacheFileLock.AcquireAsync(lockPath, _options.BuildLockPollInterval, _time, wait.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Early(LatexCompileStatus.Cancelled, "The LaTeX build was cancelled.", installTime);
        }
        catch (OperationCanceledException)
        {
            _log.LogWarning("LaTeX compile of {Root} not started: its build folder stayed in use for {Minutes} minutes", tag, _options.BuildLockTimeout.TotalMinutes);
            return Early(LatexCompileStatus.TimedOut,
                $"Not compiled: another build of this document has been using its build folder for more than {_options.BuildLockTimeout.TotalMinutes:0} minutes. "
                + "Close other Folio windows that show this document, then compile again.",
                installTime);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Early(LatexCompileStatus.Failed, $"Folio could not create its build folder for this document: {ex.Message}", installTime);
        }

        using (buildLock)
        {
            try
            {
                // The "used" signal for pruning old build folders (ADR 0829): NTFS does not update the folder's own time when
                // files below it change, so the compiler stamps it on every compile.
                LatexBuildFolderPruner.TouchLastUsed(buildDirectory, _time.GetUtcNow());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.LogDebug(ex, "LaTeX build folder for {Root} could not be stamped as used", tag);
            }

            return await RunAsync(executable, root, rootDirectory, buildDirectory, outDirectory, installTime, started, tag, progress, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<LatexCompileResult> RunAsync(
        string executable,
        string root,
        string rootDirectory,
        string buildDirectory,
        string outDirectory,
        TimeSpan installTime,
        long started,
        string tag,
        IProgress<LatexCompileProgress>? progress,
        CancellationToken cancellationToken)
    {
        string staging = Path.Combine(buildDirectory, "staging");
        string makefile = Path.Combine(buildDirectory, "deps.mk");
        string stem = Path.GetFileNameWithoutExtension(root);
        try
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }

            Directory.CreateDirectory(staging);
            Directory.CreateDirectory(_layout.PackageCacheDirectory);
            File.Delete(makefile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new LatexCompileResult(LatexCompileStatus.Failed, root, outDirectory, null, null,
                $"Folio could not prepare its build folder for this document: {ex.Message}", [], null, [], LatexSources.FindDependencies(root), null, 0,
                new LatexCompileTimings(installTime, TimeSpan.Zero, _time.GetElapsedTime(started)));
        }

        var start = new ExternalProcessStart(
            executable,
            [
                "--untrusted",
                "--synctex",
                "--keep-logs",
                "--color", "never",
                "--outdir", staging,
                "--makefile-rules", makefile,
                root,
            ],
            staging,
            new Dictionary<string, string> { ["TECTONIC_CACHE_DIR"] = _layout.PackageCacheDirectory });

        var console = new List<string>();
        var gate = new object();
        int downloaded = 0;
        long lastOutput = _time.GetTimestamp();
        bool downloading = false;
        int timedOutReason = 0; // 1 = overall, 2 = download stall

        using var kill = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        long compileStart = _time.GetTimestamp();
        using ITimer watchdog = _time.CreateTimer(_ =>
        {
            lock (gate)
            {
                if (timedOutReason != 0)
                {
                    return;
                }

                if (_time.GetElapsedTime(compileStart) >= _options.CompileTimeout)
                {
                    timedOutReason = 1;
                }
                else if (downloading && _time.GetElapsedTime(lastOutput) >= _options.DownloadStallTimeout)
                {
                    timedOutReason = 2;
                }
                else
                {
                    return;
                }
            }

            try
            {
                kill.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }, null, _options.WatchdogInterval, _options.WatchdogInterval);

        progress?.Report(new LatexCompileProgress(LatexCompilePhase.Starting, "Building PDF..."));
        _log.LogInformation("LaTeX compile started for {Root}", tag);

        void OnLine(string line, bool isError)
        {
            LatexCompileProgress? report = null;
            lock (gate)
            {
                lastOutput = _time.GetTimestamp();
                if (console.Count < _options.MaxConsoleLines)
                {
                    console.Add(line);
                }

                if (line.StartsWith(DownloadingNote, StringComparison.Ordinal))
                {
                    downloading = true;
                    downloaded++;
                    report = new LatexCompileProgress(LatexCompilePhase.DownloadingPackages,
                        $"Downloading TeX files ({downloaded}): {line[DownloadingNote.Length..].Trim()}", downloaded);
                }
                else if (line.StartsWith("note: generating format", StringComparison.Ordinal))
                {
                    downloading = false;
                    report = new LatexCompileProgress(LatexCompilePhase.GeneratingFormat, "Preparing LaTeX for first use...", downloaded);
                }
                else if (line.StartsWith("note: Running ", StringComparison.Ordinal) || line.StartsWith("note: Rerunning ", StringComparison.Ordinal))
                {
                    downloading = false;
                    report = new LatexCompileProgress(LatexCompilePhase.Compiling, line["note: ".Length..].TrimEnd('.', ' '), downloaded);
                }
                else if (!isError && line.StartsWith("note: ", StringComparison.Ordinal))
                {
                    downloading = false;
                }
            }

            if (report is not null)
            {
                progress?.Report(report);
            }
        }

        ExternalProcessExit exit;
        try
        {
            exit = await _runner.RunAsync(start, OnLine, kill.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _log.LogWarning(ex, "LaTeX compile could not start Tectonic");
            return new LatexCompileResult(LatexCompileStatus.EngineUnavailable, root, outDirectory, null, null,
                $"Folio could not start the LaTeX engine: {ex.Message}", [], null, [], LatexSources.FindDependencies(root), null, 0,
                new LatexCompileTimings(installTime, _time.GetElapsedTime(compileStart), _time.GetElapsedTime(started)));
        }

        TimeSpan compileTime = _time.GetElapsedTime(compileStart);
        string[] lines;
        int reason;
        lock (gate)
        {
            lines = [.. console];
            reason = timedOutReason;
        }

        string? logText = ReadText(Path.Combine(staging, stem + ".log"));
        IReadOnlyList<LatexDiagnostic> diagnostics = TectonicLogParser.Parse(lines, logText, rootDirectory);
        IReadOnlyList<string> dependencies = FindDependencies(root, makefile, staging);
        LatexCompileTimings timings() => new(installTime, compileTime, _time.GetElapsedTime(started));

        if (exit.Killed)
        {
            LatexCompileStatus status = reason == 0 ? LatexCompileStatus.Cancelled : LatexCompileStatus.TimedOut;
            string message = reason switch
            {
                1 => $"The LaTeX build was stopped after {_options.CompileTimeout.TotalMinutes:0.#} minutes. The previous PDF is kept.",
                2 => $"Downloading TeX files stalled (nothing for {_options.DownloadStallTimeout.TotalSeconds:0} seconds after "
                    + $"{Last(lines, DownloadingNote)}). The first build of a document needs the network; check the connection and build again.",
                _ => "The LaTeX build was cancelled.",
            };
            _log.LogInformation("LaTeX compile for {Root}: {Status} after {Ms} ms", tag, status, (long)compileTime.TotalMilliseconds);
            return new LatexCompileResult(status, root, outDirectory, null, null, message, diagnostics, logText, lines, dependencies, null, downloaded, timings());
        }

        string stagedPdf = Path.Combine(staging, stem + ".pdf");
        int errors = diagnostics.Count(d => d.Severity == LatexDiagnosticSeverity.Error);
        if (exit.ExitCode != 0 || !File.Exists(stagedPdf))
        {
            string message = errors > 0
                ? $"LaTeX build failed with {errors} error{(errors == 1 ? string.Empty : "s")}: {Describe(diagnostics.First(d => d.Severity == LatexDiagnosticSeverity.Error))}"
                : $"LaTeX build failed (Tectonic exit code {exit.ExitCode}). {LastErrorLine(lines)}".TrimEnd();
            _log.LogInformation("LaTeX compile for {Root}: failed, exit {Exit}, {Errors} errors, {Ms} ms", tag, exit.ExitCode, errors, (long)compileTime.TotalMilliseconds);
            return new LatexCompileResult(LatexCompileStatus.Failed, root, outDirectory, null, null, message, diagnostics, logText, lines, dependencies, exit.ExitCode, downloaded, timings());
        }

        // Success: publish into out\ (the last good PDF stays there when a later compile fails).
        string? pdf;
        string? synctex;
        try
        {
            Directory.CreateDirectory(outDirectory);
            pdf = await PublishAsync(stagedPdf, outDirectory, cancellationToken).ConfigureAwait(false);
            synctex = File.Exists(Path.Combine(staging, stem + ".synctex.gz"))
                ? await PublishAsync(Path.Combine(staging, stem + ".synctex.gz"), outDirectory, cancellationToken).ConfigureAwait(false)
                : null;
            if (File.Exists(Path.Combine(staging, stem + ".log")))
            {
                await PublishAsync(Path.Combine(staging, stem + ".log"), outDirectory, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            return new LatexCompileResult(LatexCompileStatus.Cancelled, root, outDirectory, null, null, "The LaTeX build was cancelled.",
                diagnostics, logText, lines, dependencies, exit.ExitCode, downloaded, timings());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new LatexCompileResult(LatexCompileStatus.Failed, root, outDirectory, null, null,
                $"The PDF was built but Folio could not replace the previous one (is it open in another program?): {ex.Message}",
                diagnostics, logText, lines, dependencies, exit.ExitCode, downloaded, timings());
        }

        int warnings = diagnostics.Count(d => d.Severity == LatexDiagnosticSeverity.Warning);
        _log.LogInformation("LaTeX compile for {Root}: succeeded, {Warnings} warnings, {Downloaded} files downloaded, {Ms} ms",
            tag, warnings, downloaded, (long)compileTime.TotalMilliseconds);
        return new LatexCompileResult(LatexCompileStatus.Succeeded, root, outDirectory, pdf, synctex,
            warnings == 0 ? "PDF built." : $"PDF built with {warnings} warning{(warnings == 1 ? string.Empty : "s")}.",
            diagnostics, logText, lines, dependencies, exit.ExitCode, downloaded, timings());
    }

    private static string DescribeInstall(TectonicInstallProgress p) => p.Phase switch
    {
        TectonicInstallPhase.WaitingForOtherInstall => "Waiting for another Folio window that is downloading the LaTeX engine...",
        TectonicInstallPhase.Downloading => $"Downloading the LaTeX engine: {p.BytesReceived / (1024 * 1024)} of {p.TotalBytes / (1024 * 1024)} MB",
        TectonicInstallPhase.Verifying => "Checking the LaTeX engine download...",
        TectonicInstallPhase.Extracting => "Installing the LaTeX engine...",
        _ => "LaTeX engine ready.",
    };

    private static string Describe(LatexDiagnostic d)
    {
        string where = d.File is null ? string.Empty : d.Line is null ? $"{d.File}: " : $"{d.File}:{d.Line}: ";
        return where + d.Message;
    }

    private static string Last(string[] lines, string prefix)
    {
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            if (lines[i].StartsWith(prefix, StringComparison.Ordinal))
            {
                return lines[i][prefix.Length..].Trim();
            }
        }

        return "the last file";
    }

    private static string LastErrorLine(string[] lines)
    {
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            if (lines[i].StartsWith("error: ", StringComparison.Ordinal))
            {
                return lines[i]["error: ".Length..].Trim();
            }
        }

        return string.Empty;
    }

    private static IReadOnlyList<string> FindDependencies(string root, string makefile, string staging)
    {
        var all = new List<string>(LatexSources.FindDependencies(root));
        string? rules = ReadText(makefile);
        if (rules is not null)
        {
            foreach (string path in LatexSources.ParseMakefileDependencies(rules, root, staging))
            {
                if (!all.Contains(path, PathIdentity.Comparer))
                {
                    all.Add(path);
                }
            }
        }

        return all;
    }

    private static string? ReadText(string path)
    {
        try
        {
            return File.Exists(path) ? Encoding.UTF8.GetString(SharedFile.ReadUpTo(path, 16 * 1024 * 1024)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Moves a staged file into <paramref name="outDirectory"/>, retrying briefly while a reader has the old one open.</summary>
    private async Task<string> PublishAsync(string staged, string outDirectory, CancellationToken cancellationToken)
    {
        string target = Path.Combine(outDirectory, Path.GetFileName(staged));
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(staged, target, overwrite: true);
                return target;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < 5)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), _time, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>An <see cref="IProgress{T}"/> that calls back on the reporting thread (no synchronization context capture).</summary>
    private sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
