using System.Diagnostics;
using Folio.Core.CommandLine;
using Folio.Core.Ipc;
using Folio.Core.Paths;
using Folio.Core.SessionBridge;

namespace Folio.Snap;

/// <summary>Timeouts of one run. Every wait in Folio.Snap is event-driven and bounded by one of these.</summary>
internal sealed record SnapTimeouts(TimeSpan Startup, TimeSpan Step, TimeSpan Render, TimeSpan Exit)
{
    public static SnapTimeouts Default { get; } =
        new(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(30));
}

/// <summary>What to run.</summary>
internal sealed record SnapOptions(string FolioExe, string OutputDirectory, SnapManifest Manifest, SnapTimeouts Timeouts, bool AllowUnstable, bool KeepTemp);

/// <summary>
/// One Folio.Snap run (ADR 0113): a private temp folder holds the data directory and copies of every input; Folio is
/// started with <c>--automation --data-dir</c>; each shot is opened in its own window, rendered and captured per theme,
/// then closed; finally Folio is told to quit and must exit with 0.
/// </summary>
internal sealed class SnapRunner(SnapOptions options, TextWriter output)
{
    private readonly SnapTimeouts _timeouts = options.Timeouts;
    private Process? _folio;
    private AutomationClient? _client;

    /// <summary>Runs every shot. Returns the written files.</summary>
    /// <exception cref="SnapException">Any failure, with a message naming the step.</exception>
    public async Task<IReadOnlyList<string>> RunAsync(CancellationToken cancellationToken)
    {
        // The run folder is unique (and under the user's temp); Folio only ever sees it as a drive root such as S:\ (ADR 0817).
        string realRoot = Path.Combine(Path.GetTempPath(), "folio-snap", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(realRoot);
        Directory.CreateDirectory(options.OutputDirectory);
        bool succeeded = false;
        var written = new List<string>();
        SnapDrive? drive = null;
        EventHandler? onExit = null;
        try
        {
            drive = SnapDrive.Create(realRoot);
            SnapDrive mapped = drive;
            // Backstops for paths where the finally cannot run (Ctrl+C is turned into a cancellation by Program; this covers a kill of the host's console and process exit).
            onExit = (_, _) => mapped.Dispose();
            AppDomain.CurrentDomain.ProcessExit += onExit;
            string root = drive.Root;
            output.WriteLine($"Folio.Snap: temporary drive {drive.Letter}: -> {realRoot}");
            string dataDir = Path.Combine(root, "data");
            string inputsDir = Path.Combine(root, "inputs");
            Directory.CreateDirectory(dataDir);
            _guard.Register(root, dataDir, inputsDir);
            SnapShot[] windowShots = [.. options.Manifest.Shots.Where(s => s.RestoreNotice is null && !s.NeedsOwnProcess)];
            Dictionary<SnapShot, IReadOnlyList<string>> inputs = PrepareInputs(inputsDir, windowShots);
            _guard.Register(inputs.Values.SelectMany(p => p));
            _currentDataDir = dataDir;
            if (windowShots.Length > 0)
            {
                Start(dataDir);
                AutomationClient client = _client!;

                // The first command also proves the shell is up: commands wait inside Folio until it is ready.
                await StepAsync("waiting for Folio to start", ct => client.SetThemeAsync(AutomationTheme.Light, ct), _timeouts.Startup, cancellationToken)
                    .ConfigureAwait(false);

                foreach (SnapShot shot in windowShots)
                {
                    written.AddRange(await RunShotAsync(client, shot, inputs[shot], cancellationToken).ConfigureAwait(false));
                }

                await QuitAndWaitAsync(client, cancellationToken).ConfigureAwait(false);
            }

            // A shot with settings or afterLoad steps gets a process per theme (see RunOwnProcessShotAsync).
            foreach (SnapShot shot in options.Manifest.Shots.Where(s => s.RestoreNotice is null && s.NeedsOwnProcess))
            {
                foreach (AutomationTheme theme in shot.Themes)
                {
                    written.Add(await RunOwnProcessShotAsync(shot, theme, root, cancellationToken).ConfigureAwait(false));
                }
            }

            // A restore-notice shot is a process of its own: the dialog appears while Folio restores the seeded session.
            foreach (SnapShot shot in options.Manifest.Shots.Where(s => s.RestoreNotice is not null))
            {
                string shotData = Path.Combine(root, "data-" + shot.Name);
                Directory.CreateDirectory(shotData);
                _currentDataDir = shotData;
                await RestoreNoticeSeeder.SeedAsync(shot, shotData, Path.Combine(inputsDir, shot.Name), cancellationToken).ConfigureAwait(false);
                written.AddRange(await RunRestoreNoticeShotAsync(shot, shotData, cancellationToken).ConfigureAwait(false));
            }

            succeeded = true;
            return written;
        }
        finally
        {
            if (!succeeded)
            {
                await StopAfterFailureAsync().ConfigureAwait(false);
                output.WriteLine($"Folio.Snap: Folio's logs and data are kept in {drive?.ToReal(_currentDataDir ?? realRoot) ?? realRoot}");
            }

            _folio?.Dispose();
            if (_bundledNotesCopy is { } bundledNotes)
            {
                try
                {
                    File.Delete(bundledNotes);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    output.WriteLine($"Folio.Snap: could not remove {bundledNotes}: {ex.Message}");
                }
            }

            if (onExit is not null)
            {
                AppDomain.CurrentDomain.ProcessExit -= onExit;
            }

            // The mapping goes first, always (success, failure, cancellation): the letter must not outlive the run.
            drive?.Dispose();
            if (succeeded && !options.KeepTemp)
            {
                TryDelete(realRoot);
            }
            else if (succeeded)
            {
                output.WriteLine($"Folio.Snap: temp folder kept: {realRoot}");
            }
        }
    }

    /// <summary>
    /// The first start after an update (ADR 0822): the previous run's version is recorded as 0.0.1 and the shot's notes become the
    /// bundled <c>release-notes.md</c> beside the Folio.exe under test (removed again in <see cref="RunAsync"/>'s cleanup).
    /// </summary>
    private void SeedWhatsNew(string notesPath, string shotData)
    {
        AppPaths paths = AppPaths.Resolve(shotData, _ => null, _ => shotData);
        Directory.CreateDirectory(paths.StateDirectory);
        File.WriteAllText(paths.LastRunVersionFile, "0.0.1");
        string bundled = Path.Combine(Path.GetDirectoryName(options.FolioExe)!, "release-notes.md");
        if (File.Exists(bundled) && _bundledNotesCopy is null)
        {
            throw new SnapException($"{bundled} already exists; Folio.Snap will not overwrite a build's own release notes.");
        }

        File.Copy(notesPath, bundled, overwrite: true);
        _bundledNotesCopy = bundled;
    }

    private string? _bundledNotesCopy;

    private async Task QuitAndWaitAsync(AutomationClient client, CancellationToken cancellationToken)
    {
        await StepAsync("quit", ct => client.QuitAsync(ct), _timeouts.Step, cancellationToken).ConfigureAwait(false);
        await WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        _folio?.Dispose();
        _folio = null;
        _client = null;
    }

    /// <summary>Starts Folio on a data directory holding a seeded session, captures the restore-notice dialog it shows in
    /// each theme, dismisses it and quits.</summary>
    private async Task<IReadOnlyList<string>> RunRestoreNoticeShotAsync(SnapShot shot, string dataDir, CancellationToken cancellationToken)
    {
        string label = $"shot '{shot.Name}'";
        Start(dataDir);
        AutomationClient client = _client!;
        await StepAsync($"{label}: waiting for Folio to start", ct => client.SetThemeAsync(AutomationTheme.Light, ct), _timeouts.Startup, cancellationToken)
            .ConfigureAwait(false);

        var written = new List<string>();
        foreach (AutomationTheme theme in shot.Themes)
        {
            string themeLabel = $"{label} ({theme.ToString().ToLowerInvariant()})";
            await StepAsync($"{themeLabel}: set theme", ct => client.SetThemeAsync(theme, ct), _timeouts.Step, cancellationToken)
                .ConfigureAwait(false);
            AutomationCaptured captured = await TakeContentCheckedAsync(
                themeLabel,
                shot.Name,
                () => StepAsync(
                    $"{themeLabel}: capture the restore notice",
                    ct => client.CaptureDialogAsync(_timeouts.Render, ct),
                    _timeouts.Render + TimeSpan.FromSeconds(30),
                    cancellationToken),
                () => Task.CompletedTask).ConfigureAwait(false); // CaptureDialog itself waits for the dialog to render
            _guard.Verify(themeLabel);

            string target = Path.Combine(options.OutputDirectory, SnapManifest.OutputFileName(shot.Name, theme));
            File.Move(captured.Path, target, overwrite: true);
            written.Add(target);
            output.WriteLine($"Folio.Snap: {Path.GetFileName(target)} {captured.PixelWidth}x{captured.PixelHeight} (dialog{(captured.Stable ? string.Empty : ", NOT STABLE")})");
            if (!captured.Stable && !options.AllowUnstable)
            {
                throw new SnapException(
                    $"{themeLabel}: consecutive captures never matched (something keeps changing on screen). " +
                    "The image was written anyway; pass --allow-unstable to accept it.");
            }
        }

        await StepAsync($"{label}: dismiss the dialog", ct => client.DismissDialogAsync(ct), _timeouts.Step, cancellationToken).ConfigureAwait(false);
        await QuitAndWaitAsync(client, cancellationToken).ConfigureAwait(false);
        return written;
    }

    internal static Dictionary<SnapShot, IReadOnlyList<string>> PrepareInputs(string inputsDir, IEnumerable<SnapShot> shots)
    {
        var result = new Dictionary<SnapShot, IReadOnlyList<string>>();
        foreach (SnapShot shot in shots)
        {
            // One folder per shot: two shots may use the same file without sharing (or re-activating) a tab.
            string folder = Path.Combine(inputsDir, shot.Name);
            Directory.CreateDirectory(folder);
            var paths = new List<string>();
            foreach (SnapInput input in shot.Inputs)
            {
                string target = Path.Combine(folder, input.FileName);
                if (input.SourcePath is { } source)
                {
                    // Copy only: originals (fixtures/) are opened for reading and never touched again.
                    File.Copy(source, target);
                    File.SetAttributes(target, FileAttributes.Normal);
                }
                else
                {
                    File.WriteAllBytes(target, input.Bytes!);
                }

                paths.Add(target);
            }

            foreach (SnapInput support in shot.SupportFiles)
            {
                // Data the document reads by relative path (a chart's data/cars.csv): copied, never opened.
                string target = Path.Combine(folder, support.FileName);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(support.SourcePath!, target);
                File.SetAttributes(target, FileAttributes.Normal);
            }

            if (shot.Workspace)
            {
                paths.Insert(0, folder); // opened first, so it becomes the new window's workspace
            }

            result[shot] = paths;
        }

        return result;
    }

    private void Start(string dataDir)
    {
        _guard.Register(dataDir);
        if (!File.Exists(options.FolioExe))
        {
            throw new SnapException($"Folio.exe was not found at '{options.FolioExe}'. Build it first: dotnet build Folio.slnx -c Debug");
        }

        var info = new ProcessStartInfo(options.FolioExe)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(options.FolioExe)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        info.ArgumentList.Add("--automation");
        info.ArgumentList.Add("--data-dir");
        info.ArgumentList.Add(dataDir);
        // The command line wins over the variable anyway; removing it keeps the child's environment unambiguous.
        info.Environment.Remove(AppPaths.DataDirEnvironmentVariable);
        // --automation already implies no-activate (ADR 0114); stated explicitly so a Snap run never takes the foreground.
        info.Environment[AutomationLaunchPolicy.NoActivateEnvironmentVariable] = "1";
        info.Environment[TestMonitor.EnvironmentVariable] = Environment.GetEnvironmentVariable(TestMonitor.EnvironmentVariable) ?? TestMonitor.HarnessDefault;
        // A simulated install (ADR 0731), honoured by Folio only with the overridden data folder used here.
        if (options.Manifest.SimulatedInstallRoot is { } simulatedRoot)
        {
            info.Environment[Folio.Core.Integration.FirstRunWelcome.TestInstallRootVariable] = simulatedRoot;
            if (options.Manifest.SimulatedFirstRun)
            {
                // The first run after Setup (ADR 0731 amendment): the first-run notice and Getting Started.
                info.Environment[Folio.Core.Integration.FirstRunWelcome.TestFirstRunVariable] = "1";
            }
        }

        // Simulated default apps (ADR 0735): a fake instead of AssocQueryString, and no Windows Settings launch.
        if (options.Manifest.SimulatedDefaultApps is { } simulatedDefaults)
        {
            info.Environment[Folio.Core.Integration.DefaultApps.TestVariable] = simulatedDefaults;
        }

        // A simulated updater (ADR 0826), likewise honoured only with the overridden data folder: no network, nothing installed.
        if (options.Manifest.SimulatedUpdate is { } update)
        {
            info.Environment[Folio.Core.Updates.SimulatedUpdate.OfferVariable] = update.Version;
            if (update.HoldAt is { } holdAt)
            {
                info.Environment[Folio.Core.Updates.SimulatedUpdate.HoldAtVariable] = holdAt.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        Process folio = Process.Start(info) ?? throw new SnapException("Folio.exe did not start.");
        folio.EnableRaisingEvents = true;
        _folio = folio;
        _ = folio.StandardOutput.ReadToEndAsync();
        _stderr = folio.StandardError.ReadToEndAsync();

        // Same user, session and elevation as this process (Folio inherits them), so the identity matches Folio's.
        InstanceIdentity identity = InstanceIdentity.ForCurrentProcess(AppPaths.FromEnvironment(dataDir));
        _client = new AutomationClient(identity.PipeName, _timeouts.Startup, _timeouts.Step);
        output.WriteLine($"Folio.Snap: started Folio (pid {folio.Id}) with data directory {dataDir}");
    }

    private Task<string>? _stderr;

    private async Task<IReadOnlyList<string>> RunShotAsync(
        AutomationClient client, SnapShot shot, IReadOnlyList<string> inputs, CancellationToken cancellationToken)
    {
        string label = $"shot '{shot.Name}'";
        AutomationWindowOpened window = await StepAsync(
            $"{label}: open window",
            ct => client.OpenWindowAsync(new AutomationOpenWindow(inputs, shot.ViewMode, shot.Width, shot.Height), ct),
            _timeouts.Step,
            cancellationToken).ConfigureAwait(false);

        var written = new List<string>();
        foreach (AutomationTheme theme in shot.Themes)
        {
            string themeLabel = $"{label} ({theme.ToString().ToLowerInvariant()})";
            await StepAsync($"{themeLabel}: set theme", ct => client.SetThemeAsync(theme, ct), _timeouts.Step, cancellationToken)
                .ConfigureAwait(false);
            AutomationRendered rendered = await StepAsync(
                $"{themeLabel}: wait for render-complete",
                ct => client.WaitRenderedAsync(window.WindowId, _timeouts.Render, ct),
                _timeouts.Render + TimeSpan.FromSeconds(30),
                cancellationToken).ConfigureAwait(false);
            written.Add(await CaptureAsync(client, shot, theme, themeLabel, window, rendered, cancellationToken).ConfigureAwait(false));
        }

        await StepAsync($"{label}: close window", ct => client.CloseWindowAsync(window.WindowId, ct), _timeouts.Step, cancellationToken)
            .ConfigureAwait(false);
        return written;
    }

    /// <summary>Captures the window, moves the PNG to the output folder and reports it. Returns the PNG's path.</summary>
    private async Task<string> CaptureAsync(
        AutomationClient client,
        SnapShot shot,
        AutomationTheme theme,
        string themeLabel,
        AutomationWindowOpened window,
        AutomationRendered rendered,
        CancellationToken cancellationToken)
    {
        AutomationCaptured captured = await CaptureCheckedAsync(client, shot, themeLabel, window, cancellationToken).ConfigureAwait(false);
        _guard.Verify(themeLabel);

        string target = Path.Combine(options.OutputDirectory, SnapManifest.OutputFileName(shot.Name, theme));
        File.Move(captured.Path, target, overwrite: true);
        output.WriteLine(
            $"Folio.Snap: {Path.GetFileName(target)} {captured.PixelWidth}x{captured.PixelHeight} " +
            $"(tabs {window.TabCount}, view {window.ActiveViewMode?.ToString().ToLowerInvariant() ?? "none"}, web surfaces {rendered.SurfaceCount}" +
            $"{(captured.Stable ? string.Empty : ", NOT STABLE")})");
        if (!captured.Stable && !options.AllowUnstable)
        {
            throw new SnapException(
                $"{themeLabel}: consecutive captures never matched (something keeps changing on screen). " +
                "The image was written anyway; pass --allow-unstable to accept it.");
        }

        return target;
    }

    /// <summary>Takes a capture of a window without a menu bar (an owned window or a dialog) and rejects an image that is blank or
    /// uniform below the title bar (<see cref="ChromeCheck.InspectBelowTitleBar"/>, folio-77u, folio-fwz): one retry, then a
    /// <see cref="SnapException"/>. The window's scale is read from Folio's windows (<see cref="FolioWindowScale"/>).</summary>
    private Task<AutomationCaptured> TakeContentCheckedAsync(
        string label, string shotName, Func<Task<AutomationCaptured>> capture, Func<Task> beforeRetry) =>
        TakeOwnedWindowCheckedAsync(
            label,
            shotName,
            capture,
            () => _folio is { } folio ? FolioWindowScale.Of(folio.Id) : null,
            beforeRetry,
            output.WriteLine);

    /// <summary>
    /// The rule of <see cref="TakeContentCheckedAsync"/> without a Folio process, so it can be tested: each capture is judged below
    /// its title bar at the scale <paramref name="scale"/> returns (null: unknown), a blank one is renamed to
    /// <c>rejected-&lt;shot&gt;-&lt;attempt&gt;.png</c> next to it (never left where the caller would save it from), one retry, then a
    /// <see cref="SnapException"/>.
    /// </summary>
    internal static Task<AutomationCaptured> TakeOwnedWindowCheckedAsync(
        string label,
        string shotName,
        Func<Task<AutomationCaptured>> capture,
        Func<double?> scale,
        Func<Task> beforeRetry,
        Action<string> log) =>
        ChromeGuard.TakeAsync(
            label,
            capture,
            captured => ChromeCheck.InspectBelowTitleBarFile(captured.Path, scale()),
            (captured, attempt) =>
            {
                string rejected = Path.Combine(Path.GetDirectoryName(captured.Path)!, $"rejected-{shotName}-{attempt}.png");
                File.Move(captured.Path, rejected, overwrite: true);
                return rejected;
            },
            beforeRetry,
            log,
            "content");

    /// <summary>
    /// Takes the capture of a shot: the owned window the shot names (<c>captureWindow</c>), else the main window. A main-window
    /// capture whose WPF chrome band is flat (folio-b21, <see cref="ChromeCheck"/>) is not used: it is kept in the temporary folder,
    /// the window is captured once more, and a second blank capture fails the shot with a message that names both files.
    /// </summary>
    private async Task<AutomationCaptured> CaptureCheckedAsync(
        AutomationClient client, SnapShot shot, string themeLabel, AutomationWindowOpened window, CancellationToken cancellationToken)
    {
        if (shot.CaptureWindow is { } automationId)
        {
            // An owned window (Quick Open, Settings) has no menu bar or toolbar, so the chrome band does not apply to it; the
            // image below its title bar is checked instead (folio-77u, folio-fwz): a flat capture is retried once and then fails,
            // never saved.
            return await TakeContentCheckedAsync(
                themeLabel,
                shot.Name,
                () => StepAsync(
                    $"{themeLabel}: capture the window '{automationId}'",
                    ct => client.CaptureOwnedWindowAsync(window.WindowId, automationId, _timeouts.Step, ct),
                    _timeouts.Step + TimeSpan.FromSeconds(30),
                    cancellationToken),
                () => WaitRenderedAsync(client, window, $"{themeLabel}: wait before the capture retry", _timeouts.Render, cancellationToken)).ConfigureAwait(false);
        }

        return await ChromeGuard.TakeAsync(
            themeLabel,
            () => StepAsync($"{themeLabel}: capture", ct => client.CaptureAsync(window.WindowId, ct), _timeouts.Step, cancellationToken),
            captured => ChromeCheck.InspectFile(captured.Path, (double)captured.PixelWidth / shot.Width),
            (captured, attempt) =>
            {
                string rejected = Path.Combine(Path.GetDirectoryName(captured.Path)!, $"rejected-{shot.Name}-{attempt}.png");
                File.Move(captured.Path, rejected, overwrite: true);
                return rejected;
            },
            // Let the shell finish whatever it is drawing before the one retry.
            () => WaitRenderedAsync(client, window, $"{themeLabel}: wait before the capture retry", _timeouts.Render, cancellationToken),
            output.WriteLine).ConfigureAwait(false);
    }

    /// <summary>
    /// A shot with settings or afterLoad steps: one Folio process per theme (its own data directory with the shot's settings file,
    /// its own copy of the inputs), because the steps change files and state that the next theme must find pristine, and because
    /// Folio reads its settings at startup. Per theme: start, set the theme, open the window, wait for the first render, run the
    /// steps, wait for the render again, capture, quit. Quitting (not closing the window) keeps a tab with unsaved text from
    /// asking whether to save: Folio's hot exit keeps it in the temporary data directory.
    /// </summary>
    private async Task<string> RunOwnProcessShotAsync(SnapShot shot, AutomationTheme theme, string root, CancellationToken cancellationToken)
    {
        string themeName = theme.ToString().ToLowerInvariant();
        string themeLabel = $"shot '{shot.Name}' ({themeName})";
        string tag = $"{shot.Name}-{themeName}";
        string shotData = Path.Combine(root, "data-" + tag);
        string shotInputs = Path.Combine(root, "inputs-" + tag);
        Directory.CreateDirectory(shotData);
        _currentDataDir = shotData;
        SnapFiles.WriteSettings(shot.Settings, shotData, $"shot '{shot.Name}'");
        if (shot.CrashedRunUnsaved is not null)
        {
            // The previous run crashed (ADR 0800): its session, marker and report are in place before Folio starts.
            await RestoreNoticeSeeder.SeedCrashedRunAsync(shot, shotData, Path.Combine(shotInputs, "previous-run"), cancellationToken).ConfigureAwait(false);
        }

        if (shot.WhatsNewNotesPath is { } notesPath)
        {
            SeedWhatsNew(notesPath, shotData);
        }

        if (shot.LatexEngine)
        {
            SeedLatexEngine(shotData, $"shot '{shot.Name}'");
        }

        string folder = Path.Combine(shotInputs, shot.Name);
        IReadOnlyList<string> paths = PrepareInputs(shotInputs, [shot])[shot];
        _guard.Register(paths);
        _guard.Register(shotInputs, shotData);
        if (shot.Comments.Count > 0)
        {
            await CommentSeeder.SeedAsync(shot.Comments, paths, shotData, $"shot '{shot.Name}'", cancellationToken).ConfigureAwait(false);
        }


        Start(shotData);
        AutomationClient client = _client!;
        await StepAsync($"{themeLabel}: waiting for Folio to start", ct => client.SetThemeAsync(theme, ct), _timeouts.Startup, cancellationToken)
            .ConfigureAwait(false);
        AutomationWindowOpened window = await StepAsync(
            $"{themeLabel}: open window",
            ct => client.OpenWindowAsync(new AutomationOpenWindow(paths, shot.ViewMode, shot.Width, shot.Height), ct),
            _timeouts.Step,
            cancellationToken).ConfigureAwait(false);
        AutomationRendered rendered = await WaitRenderedAsync(client, window, $"{themeLabel}: wait for the first render", _timeouts.Render, cancellationToken)
            .ConfigureAwait(false);

        // A fake Claude session (Inbox shots): connected after the first render, kept until the capture, then it says goodbye.
        await using InboxClient? inboxSession = shot.InboxItems.Count > 0
            ? await ConnectInboxSessionAsync(shot, shotData, themeLabel, cancellationToken).ConfigureAwait(false)
            : null;

        using (var uia = new UiaDriver(_folio!.Id))
        {
            foreach (SnapStep step in shot.AfterLoad)
            {
                string label = $"{themeLabel}: afterLoad step {step.Number} ({step.Describe()})";
                try
                {
                    switch (step)
                    {
                    case WriteFileStep or EditFileStep or DeleteFileStep:
                        SnapFiles.Apply(step, folder);
                        break;
                    case WaitElementStep wait:
                        await StepAsync(label, ct => uia.WaitForElementAsync(wait.Element, wait.Timeout ?? _timeouts.Step, ct), Bound(wait.Timeout), cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case SetValueStep set:
                        await StepAsync(label, ct => uia.SetValueAsync(set.Element, set.Value, set.Timeout ?? _timeouts.Step, ct), Bound(set.Timeout), cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case InvokeStep invoke:
                        await StepAsync(label, ct => uia.InvokeAsync(invoke.Element, invoke.Timeout ?? _timeouts.Step, ct), Bound(invoke.Timeout), cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case ScrollIntoViewStep scroll:
                        await StepAsync(label, ct => uia.ScrollIntoViewAsync(scroll.Element, scroll.Timeout ?? _timeouts.Step, ct), Bound(scroll.Timeout), cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case SelectStep select:
                        await StepAsync(label, ct => uia.SelectAsync(select.Element, select.Timeout ?? _timeouts.Step, ct), Bound(select.Timeout), cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case ToggleStep toggle:
                        await StepAsync(label, ct => uia.ToggleAsync(toggle.Element, toggle.Timeout ?? _timeouts.Step, ct), Bound(toggle.Timeout), cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case CommandStep command:
                        await StepAsync(label, ct => client.RunCommandAsync(window.WindowId, command.CommandId, ct), _timeouts.Step, cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case ResizeWindowStep resize:
                        await StepAsync(label, ct => uia.ResizeWindowAsync(resize.WindowId, resize.Width, resize.Height, resize.Timeout ?? _timeouts.Step, ct), Bound(resize.Timeout), cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case ShowToolTipStep tip:
                        await StepAsync(label, ct => client.ShowToolTipAsync(window.WindowId, tip.ElementId, tip.ElementName, ct), _timeouts.Step, cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case SelectTabStep select:
                        await StepAsync(label, ct => uia.SelectTabAsync(select.TabName, select.Timeout ?? _timeouts.Step, ct), Bound(select.Timeout), cancellationToken)
                            .ConfigureAwait(false);
                        break;
                    case WaitRenderedStep waitRendered:
                        rendered = await WaitRenderedAsync(client, window, label, waitRendered.Timeout ?? _timeouts.Render, cancellationToken).ConfigureAwait(false);
                        break;
                    default:
                        throw new SnapException("unsupported step.");
                    }
                }
                catch (SnapException ex) when (!ex.Message.StartsWith(themeLabel, StringComparison.Ordinal))
                {
                    throw new SnapException($"{label}: {ex.Message}", ex);
                }
            }
        }

        // The state the steps left must be on screen, with every web surface done, before the capture.
        rendered = await WaitRenderedAsync(client, window, $"{themeLabel}: wait for the final render", _timeouts.Render, cancellationToken)
            .ConfigureAwait(false);
        string target = await CaptureAsync(client, shot, theme, themeLabel, window, rendered, cancellationToken).ConfigureAwait(false);
        await QuitAndWaitAsync(client, cancellationToken).ConfigureAwait(false);
        return target;

        // The step's own wait ends first and says what was missing; the outer bound only catches a hung UI Automation call.
        TimeSpan Bound(TimeSpan? timeout) => (timeout ?? _timeouts.Step) + TimeSpan.FromSeconds(30);
    }

    private async Task<InboxClient> ConnectInboxSessionAsync(SnapShot shot, string dataDir, string themeLabel, CancellationToken cancellationToken)
    {
        string pipeName = InstanceIdentity.ForCurrentProcess(AppPaths.FromEnvironment(dataDir)).PipeName;
        var hello = new SessionHello("snap-session", "Docs build", @"C:\work\docs-site", "folio-snap/1");
        InboxClient client = await StepAsync(
            $"{themeLabel}: connect the fake Claude session",
            ct => InboxClient.ConnectAsync(pipeName, hello, _timeouts.Step, _timeouts.Step, ct),
            _timeouts.Step + TimeSpan.FromSeconds(30),
            cancellationToken).ConfigureAwait(false);
        foreach (SnapInboxItem item in shot.InboxItems)
        {
            var add = new SessionItemAdd(hello.Session, item.Id, item.Kind, item.Title, item.Body, item.Options, item.Recommend, item.Because, item.Priority, MultiSelect: false);
            await StepAsync($"{themeLabel}: add inbox item '{item.Id}'", ct => client.SendAsync(add, ct), _timeouts.Step, cancellationToken).ConfigureAwait(false);
        }

        return client;
    }

    private Task<AutomationRendered> WaitRenderedAsync(
        AutomationClient client, AutomationWindowOpened window, string step, TimeSpan timeout, CancellationToken cancellationToken) =>
        StepAsync(
            step,
            ct => client.WaitRenderedAsync(window.WindowId, timeout, ct),
            timeout + TimeSpan.FromSeconds(30),
            cancellationToken);

    /// <summary>
    /// Copies the pinned Tectonic and its TeX package cache from <c>FOLIO_LATEX_TEST_DATA_DIR</c> (a Folio data dir, as Core's
    /// real-compile tests use) into <paramref name="dataDir"/>, so the PDF view compiles without a download (folio-7kw.4).
    /// </summary>
    private static void SeedLatexEngine(string dataDir, string where)
    {
        string? source = Environment.GetEnvironmentVariable("FOLIO_LATEX_TEST_DATA_DIR");
        string from = source is { Length: > 0 } ? Path.Combine(source, "local", "Cache", "Tectonic") : string.Empty;
        if (from.Length == 0 || !Directory.Exists(Path.Combine(from, "bin")))
        {
            throw new SnapException(
                $"{where}: latexEngine needs FOLIO_LATEX_TEST_DATA_DIR set to a Folio data dir with the pinned Tectonic installed " +
                "(run Core's LaTeX real-compile tests with FOLIO_LATEX_REAL_TESTS=1 and that variable once).");
        }

        string to = Path.Combine(dataDir, "local", "Cache", "Tectonic");
        foreach (string folder in new[] { "bin", "cache" })
        {
            string root = Path.Combine(from, folder);
            if (!Directory.Exists(root)) continue;
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)) continue;
                string target = Path.Combine(to, folder, Path.GetRelativePath(root, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }
        }
    }

    private string? _currentDataDir;
    private readonly PathGuard _guard = PathGuard.ForCurrentUser();

    private async Task StepAsync(string step, Func<CancellationToken, Task> action, TimeSpan timeout, CancellationToken cancellationToken) =>
        await StepAsync(
            step,
            async ct =>
            {
                await action(ct).ConfigureAwait(false);
                return true;
            },
            timeout,
            cancellationToken).ConfigureAwait(false);

    /// <summary>Runs one automation call bounded by <paramref name="timeout"/> and by Folio staying alive, and turns
    /// every failure into a <see cref="SnapException"/> that names the step.</summary>
    private async Task<T> StepAsync<T>(string step, Func<CancellationToken, Task<T>> action, TimeSpan timeout, CancellationToken cancellationToken)
    {
        Process folio = _folio!;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        Task<T> work = action(limit.Token);
        Task exited = folio.WaitForExitAsync(limit.Token);
        try
        {
            if (await Task.WhenAny(work, exited).ConfigureAwait(false) == exited && !work.IsCompleted && !limit.IsCancellationRequested)
            {
                await limit.CancelAsync().ConfigureAwait(false);
                throw new SnapException($"{step}: Folio exited with code {SafeExitCode(folio)} before answering.{StdErrSuffix()}");
            }

            return await work.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SnapException($"{step}: no answer within {timeout.TotalSeconds:0} s.");
        }
        catch (TimeoutException ex)
        {
            throw new SnapException($"{step}: {ex.Message}");
        }
        catch (IpcRemoteErrorException ex)
        {
            throw new SnapException($"{step}: Folio refused ({ex.Code}): {ex.RemoteMessage}");
        }
        catch (AutomationUnavailableException ex)
        {
            throw new SnapException($"{step}: {ex.Message}");
        }
        catch (IpcException ex)
        {
            throw new SnapException($"{step}: {ex.Message}{(folio.HasExited ? $" (Folio exited with code {SafeExitCode(folio)})" : string.Empty)}");
        }
        finally
        {
            await limit.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(work, exited).ContinueWith(static _ => { }, TaskScheduler.Default).ConfigureAwait(false);
        }
    }

    private async Task WaitForExitAsync(CancellationToken cancellationToken)
    {
        Process folio = _folio!;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_timeouts.Exit);
        try
        {
            await folio.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SnapException($"Folio did not exit within {_timeouts.Exit.TotalSeconds:0} s after quit.");
        }

        if (folio.ExitCode != 0)
        {
            throw new SnapException($"Folio exited with code {folio.ExitCode} after quit.{StdErrSuffix()}");
        }
    }

    private async Task StopAfterFailureAsync()
    {
        if (_folio is not { HasExited: false } folio)
        {
            return;
        }

        try
        {
            if (_client is not null)
            {
                using var quit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await _client.QuitAsync(quit.Token).ConfigureAwait(false);
                using var exit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await folio.WaitForExitAsync(exit.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IpcException or TimeoutException or OperationCanceledException)
        {
            // Fall through to Kill.
        }

        if (!folio.HasExited)
        {
            output.WriteLine("Folio.Snap: Folio did not quit; killing it.");
            folio.Kill(entireProcessTree: true);
        }
    }

    private string StdErrSuffix()
    {
        if (_stderr is { IsCompletedSuccessfully: true } task && !string.IsNullOrWhiteSpace(task.Result))
        {
            return " Folio said: " + task.Result.Trim();
        }

        return string.Empty;
    }

    private static string SafeExitCode(Process process)
    {
        try
        {
            return process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (InvalidOperationException)
        {
            return "unknown";
        }
    }

    /// <summary>Deletes the temp folder. Folio's WebView2 child processes may still hold a lock file for a moment after Folio
    /// exited, so a failure is retried (bounded: about 10 s) before it is reported.</summary>
    private void TryDelete(string root)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                // Folio keeps some of its own files read-only (the release notes it shows, ADR 0822).
                foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    FileAttributes attributes = File.GetAttributes(file);
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
                    }
                }

                Directory.Delete(root, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 20)
                {
                    output.WriteLine($"Folio.Snap: could not delete the temp folder {root}: {ex.Message}");
                    return;
                }

                Thread.Sleep(500);
            }
        }
    }
}
