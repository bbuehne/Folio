using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Documents;
using Folio.Core.Paths;
using Folio.Core.Search;
using Folio.ViewModels.Commands;
using Folio.ViewModels.Editor;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Search;

/// <summary>Where Replace in Files is: the panel shows the search results, the preview or the summary.</summary>
public enum ReplaceStage
{
    /// <summary>No replace in progress: the panel shows the search results.</summary>
    Idle = 0,

    /// <summary>The preview is being made (cancellable).</summary>
    Planning,

    /// <summary>The preview is shown; nothing has been written. Replace writes, Cancel goes back.</summary>
    Preview,

    /// <summary>Writing (not cancellable: each file is written atomically, and stopping half-way would help no one).</summary>
    Applying,

    /// <summary>The summary is shown.</summary>
    Summary,
}

/// <summary>
/// Replace in Files (folio-5al, ADR 0825), in the Find in Files panel: a preview of every replacement with a check box per file
/// and per match, then the write after the user confirmed, then a summary, then "Undo Replace in Files". Planning and writing
/// run on the thread pool (Core: <see cref="ReplacePlanner"/>, <see cref="ReplaceInFilesApplier"/>); files open in a tab are
/// changed in their buffer as one undoable edit, never on disk. UI thread only.
/// </summary>
public sealed class ReplaceInFilesViewModel : ObservableObject, IDisposable
{
    private const int ProgressEvery = 25;
    private const int MaxDegreeOfParallelism = 4;

    private readonly IFindInFilesHost _host;
    private readonly IUiDispatcher _dispatcher;
    private readonly FindInFilesLimits? _limits;
    private readonly ObservableCollection<ReplacePreviewFileViewModel> _previewFiles = [];
    private readonly ObservableCollection<ReplaceSummaryItem> _summary = [];
    private CancellationTokenSource? _planning;
    private ReplaceUndoRun? _undo;
    private ReplaceStage _stage;
    private string _progressText = string.Empty;
    private string _totalsText = string.Empty;
    private string _summaryText = string.Empty;
    private string? _errorText;
    private string _note = string.Empty;
    private int _checkedReplacements;
    private int _checkedFiles;
    private bool _undoIsForPrevious;
    private bool _disposed;

    internal ReplaceInFilesViewModel(IFindInFilesHost host, IUiDispatcher dispatcher, FindInFilesLimits? limits = null)
    {
        _host = host;
        _dispatcher = dispatcher;
        _limits = limits;
        PreviewFiles = new ReadOnlyObservableCollection<ReplacePreviewFileViewModel>(_previewFiles);
        Summary = new ReadOnlyObservableCollection<ReplaceSummaryItem>(_summary);
    }

    /// <summary>Raised when the stage changes to <see cref="ReplaceStage.Preview"/> or <see cref="ReplaceStage.Summary"/>, so the shell can move the keyboard there.</summary>
    public event EventHandler? StageShown;

    /// <summary>Where Replace in Files is.</summary>
    public ReplaceStage Stage
    {
        get => _stage;
        private set
        {
            if (SetProperty(ref _stage, value))
            {
                OnPropertyChanged(nameof(IsActive));
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsPlanning));
                OnPropertyChanged(nameof(IsPreviewShown));
                OnPropertyChanged(nameof(IsSummaryShown));
                OnPropertyChanged(nameof(CanApply));
                OnPropertyChanged(nameof(CanUndo));
                if (value is ReplaceStage.Preview or ReplaceStage.Summary)
                {
                    StageShown?.Invoke(this, EventArgs.Empty);
                }
            }
        }
    }

    /// <summary>True from the start of a preview until the summary is dismissed: the panel shows the replace, not the results.</summary>
    public bool IsActive => _stage != ReplaceStage.Idle;

    /// <summary>True while planning or writing.</summary>
    public bool IsBusy => _stage is ReplaceStage.Planning or ReplaceStage.Applying;

    /// <summary>True while the preview is being made (it can be cancelled).</summary>
    public bool IsPlanning => _stage == ReplaceStage.Planning;

    /// <summary>True while the preview is shown.</summary>
    public bool IsPreviewShown => _stage == ReplaceStage.Preview;

    /// <summary>True while the summary is shown.</summary>
    public bool IsSummaryShown => _stage == ReplaceStage.Summary;

    /// <summary>"Preparing the preview... 40 of 120 files", "Replacing... 3 of 12 files".</summary>
    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    /// <summary>The preview's files: those with replacements first, then those left alone (with the reason), each in path order.</summary>
    public ReadOnlyObservableCollection<ReplacePreviewFileViewModel> PreviewFiles { get; }

    /// <summary>"12 replacements in 4 files" (ticked only).</summary>
    public string TotalsText
    {
        get => _totalsText;
        private set => SetProperty(ref _totalsText, value);
    }

    /// <summary>What the preview's lines mean: tabs are changed in their buffer, files on disk keep their encoding and line endings.</summary>
    public string Note
    {
        get => _note;
        private set => SetProperty(ref _note, value);
    }

    /// <summary>Ticked replacements.</summary>
    public int CheckedReplacements => _checkedReplacements;

    /// <summary>Files with at least one ticked replacement.</summary>
    public int CheckedFiles => _checkedFiles;

    /// <summary>True when the preview is shown and something is ticked.</summary>
    public bool CanApply => _stage == ReplaceStage.Preview && _checkedReplacements > 0;

    /// <summary>The summary's files: changed, skipped (with the reason) and failed.</summary>
    public ReadOnlyObservableCollection<ReplaceSummaryItem> Summary { get; }

    /// <summary>"Replaced 12 matches in 4 files. 1 file skipped." Read out by screen readers (a live region).</summary>
    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    /// <summary>Why the preview could not be made (an invalid query), or null.</summary>
    public string? ErrorText
    {
        get => _errorText;
        private set => SetProperty(ref _errorText, value);
    }

    /// <summary>
    /// True when the latest replace that changed something wrote files on disk that Undo Replace in Files can restore (until
    /// Folio closes). False after a replace that changed only open tabs: Ctrl+Z in each tab undoes that one, and an older
    /// replace is not offered in its place (folio-927.3).
    /// </summary>
    public bool CanUndo => _undo is { CanUndo: true } && !IsBusy;

    /// <summary>
    /// The undo button's text. It says "previous" when the replace whose summary is shown changed nothing, so the undo belongs
    /// to the one before it.
    /// </summary>
    public string UndoText => _undoIsForPrevious ? "Undo previous Replace in Files" : "Undo Replace in Files";

    /// <summary>The undo button's tooltip: which files it restores.</summary>
    public string UndoToolTip => _undoIsForPrevious
        ? $"This replace changed nothing. Restores the files on disk the replace before it changed, unless they changed since. Open tabs: use {UndoKey} in the tab."
        : $"Restores the files on disk this replace changed, unless they changed since. Open tabs: use {UndoKey} in the tab.";

    private string UndoKey => Gesture.ToDisplayText("Ctrl+Z", _host.ShortcutPlatform);

    /// <summary>Completes when no planning or writing runs (tests).</summary>
    internal Task WhenIdle => _idle.Task;

    private TaskCompletionSource _idle = Done();

    /// <summary>
    /// Makes the preview of replacing the matches of <paramref name="query"/> with <paramref name="replacement"/> in
    /// <paramref name="files"/> (the search's results). Files are read again; a file whose bytes differ from what the search
    /// read is shown as "changed since the search". A file open in a tab is planned on the tab's text. Nothing is written.
    /// </summary>
    public async Task PreviewAsync(FindInFilesQuery query, string replacement, IReadOnlyList<FindInFilesFileViewModel> files)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(files);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsBusy)
        {
            return;
        }

        Reset();
        ErrorText = null;
        if (!ReplacePlanner.TryCreate(query, replacement ?? string.Empty, _limits, out ReplacePlanner? planner, out string? error))
        {
            ErrorText = error;
            return;
        }

        // UI thread: which files are open in a tab, and the exact snapshot each tab holds now.
        var work = new PlanItem[files.Count];
        for (int i = 0; i < files.Count; i++)
        {
            FindInFilesFileViewModel file = files[i];
            DocumentTabViewModel? tab = _host.FindOpenTab(file.FullPath);
            work[i] = new PlanItem(file.FullPath, file.RelativePath, file.ContentSha256, tab, tab?.Document, tab?.IsReadOnly ?? false);
        }

        string? root = _host.Root;
        using var cts = new CancellationTokenSource();
        _planning = cts;
        _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Stage = ReplaceStage.Planning;
        ProgressText = $"Preparing the preview... 0 of {FindInFilesViewModel.Count(work.Length, "file", "files")}";
        int done = 0;
        PlanResult[] results;
        try
        {
            results = await Task.Run(
                () =>
                {
                    var planned = new PlanResult[work.Length];
                    Parallel.For(0, work.Length, new ParallelOptions { MaxDegreeOfParallelism = MaxDegreeOfParallelism, CancellationToken = cts.Token }, i =>
                    {
                        planned[i] = PlanOne(planner!, work[i], root, cts.Token);
                        int count = Interlocked.Increment(ref done);
                        if (count % ProgressEvery == 0)
                        {
                            _dispatcher.Post(() =>
                            {
                                if (_stage == ReplaceStage.Planning && ReferenceEquals(_planning, cts))
                                {
                                    ProgressText = $"Preparing the preview... {count:N0} of {FindInFilesViewModel.Count(work.Length, "file", "files")}";
                                }
                            });
                        }
                    });
                    return planned;
                },
                cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            if (ReferenceEquals(_planning, cts))
            {
                _planning = null;
                Stage = ReplaceStage.Idle;
                ProgressText = string.Empty;
            }

            _idle.TrySetResult();
            return;
        }

        _planning = null;
        if (_disposed)
        {
            _idle.TrySetResult();
            return;
        }

        var rows = new List<ReplacePreviewFileViewModel>(results.Length);
        foreach (PlanResult result in results)
        {
            PlanItem item = result.Item;
            rows.Add(new ReplacePreviewFileViewModel(this, item.FullPath, item.RelativePath, result.Edits, result.Reason, result.DiskPlan, item.Tab, item.Document, result.LinkTarget));
        }

        // Files with replacements first, then the ones left alone; each group in the results' path order.
        foreach (ReplacePreviewFileViewModel row in rows.Where(r => r.CanReplace).Concat(rows.Where(r => !r.CanReplace)))
        {
            _previewFiles.Add(row);
        }

        int tabs = rows.Count(r => r.CanReplace && r.IsOpenInTab);
        Note = tabs == 0
            ? "Nothing is written until you choose Replace. Files keep their encoding and line endings."
            : $"Nothing is written until you choose Replace. {FindInFilesViewModel.Count(tabs, "file is", "files are")} open in a tab: the tab is changed ({UndoKey} undoes it), not the file.";
        int links = rows.Count(r => r.CanReplace && r.LinkTarget is not null);
        if (links > 0)
        {
            Note += $" {FindInFilesViewModel.Count(links, "file is a link", "files are links")} to a place outside this folder, and not ticked.";
        }

        ProgressText = string.Empty;
        OnCheckedChanged();
        Stage = ReplaceStage.Preview;
        _idle.TrySetResult();
    }

    /// <summary>Cancel in the preview (or while it is being made): back to the search results; nothing was written.</summary>
    public void Cancel()
    {
        if (_stage == ReplaceStage.Planning)
        {
            _planning?.Cancel();
            return;
        }

        if (_stage is ReplaceStage.Preview or ReplaceStage.Summary)
        {
            Reset();
            Stage = ReplaceStage.Idle;
        }
    }

    /// <summary>
    /// Writes the ticked replacements: files on disk through Core's exact-preservation writer (each checked again right before
    /// its write and refused when it changed since the search), open tabs in their buffers. Then shows the summary.
    /// The first change it makes, on disk or in a tab, ends the undo of the replace before it; a replace that changed nothing
    /// leaves that undo as it was (folio-927.3).
    /// </summary>
    public async Task ApplyAsync()
    {
        if (!CanApply)
        {
            return;
        }

        ReplacePreviewFileViewModel[] chosen = [.. _previewFiles.Where(f => f.CheckedCount > 0)];
        ReplacePreviewFileViewModel[] untouched = [.. _previewFiles.Where(f => !f.CanReplace)];
        _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Stage = ReplaceStage.Applying;
        var outcomes = new List<ReplaceSummaryItem>();

        // Files on disk: one run of the undo store, then each file on the thread pool. A file opened in a tab since the
        // preview (from the preview itself, say) is still written when the tab is clean and shows exactly the planned bytes:
        // the change monitor then reloads the clean tab as for any other program's write (SPEC 5.4). A tab with edits is left
        // alone: writing under it would raise a conflict the user did not ask for.
        var disk = new List<(ReplacePreviewFileViewModel Row, IReadOnlyList<ReplaceEdit> Edits)>();
        foreach (ReplacePreviewFileViewModel row in chosen.Where(r => !r.IsOpenInTab))
        {
            if (_host.FindOpenTab(row.FullPath) is { } opened
                && (opened.IsDirty || !string.Equals(opened.Document.Disk?.Sha256, row.DiskPlan?.Fingerprint?.Sha256, StringComparison.Ordinal)))
            {
                outcomes.Add(new ReplaceSummaryItem(row.FullPath, row.RelativePath, FileReplaceResult.Skipped, 0, "Opened in a tab and edited after the preview: search again.", false));
            }
            else
            {
                disk.Add((row, row.CheckedEdits()));
            }
        }

        bool changed = false;
        if (disk.Count > 0)
        {
            ReplaceUndoRun? undo = _host.UndoStore?.BeginRun();
            int total = disk.Count;
            ProgressText = $"Replacing... 0 of {FindInFilesViewModel.Count(total, "file", "files")}";
            FileReplaceOutcome[] written = await Task.Run(() =>
            {
                var results = new FileReplaceOutcome[disk.Count];
                for (int i = 0; i < disk.Count; i++)
                {
                    results[i] = ReplaceInFilesApplier.Apply(disk[i].Row.DiskPlan!, disk[i].Edits, undo);
                    int count = i + 1;
                    if (count % ProgressEvery == 0)
                    {
                        _dispatcher.Post(() =>
                        {
                            if (_stage == ReplaceStage.Applying)
                            {
                                ProgressText = $"Replacing... {count:N0} of {FindInFilesViewModel.Count(total, "file", "files")}";
                            }
                        });
                    }
                }

                return results;
            }).ConfigureAwait(true);

            foreach (FileReplaceOutcome outcome in written)
            {
                outcomes.Add(new ReplaceSummaryItem(outcome.FullPath, outcome.RelativePath, outcome.Result, outcome.Replacements, outcome.Reason, false));
            }

            if (written.Any(o => o.Result == FileReplaceResult.Replaced))
            {
                changed = true;
                SetUndo(undo);
            }
            else
            {
                undo?.Release();
            }
        }

        // Open tabs: one undoable edit each, on the UI thread.
        foreach (ReplacePreviewFileViewModel row in chosen.Where(r => r.IsOpenInTab))
        {
            ReplaceSummaryItem outcome = await ApplyToTabAsync(row).ConfigureAwait(true);
            outcomes.Add(outcome);
            if (outcome.Result == FileReplaceResult.Replaced && !changed)
            {
                // Only tabs changed so far: this is the latest replace now, and it has nothing on disk to restore.
                changed = true;
                SetUndo(null);
            }
        }

        foreach (ReplacePreviewFileViewModel row in untouched)
        {
            outcomes.Add(new ReplaceSummaryItem(row.FullPath, row.RelativePath, FileReplaceResult.Skipped, 0, row.Reason, row.IsOpenInTab));
        }

        SetUndoIsForPrevious(!changed && _undo is not null);
        int skippedUnticked = _previewFiles.Count(f => f.CanReplace && f.CheckedCount == 0);
        ShowSummary(outcomes, skippedUnticked);
        _idle.TrySetResult();
    }

    /// <summary>
    /// Undo Replace in Files: restores the files on disk the last replace wrote, each only if it still holds exactly what was
    /// written (a file changed since is left alone and named). Tabs are not touched: Ctrl+Z in a tab undoes its change.
    /// </summary>
    public async Task UndoAsync()
    {
        if (!CanUndo)
        {
            return;
        }

        ReplaceUndoRun run = _undo!;
        _undo = null;
        SetUndoIsForPrevious(false);
        _idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Stage = ReplaceStage.Applying;
        ProgressText = "Undoing Replace in Files...";
        IReadOnlyList<UndoFileOutcome> outcomes = await Task.Run(run.Undo).ConfigureAwait(true);

        _summary.Clear();
        foreach (UndoFileOutcome outcome in outcomes)
        {
            string relative = RelativeOf(outcome.FullPath);
            _summary.Add(outcome.Result switch
            {
                UndoFileResult.Restored => new ReplaceSummaryItem(outcome.FullPath, relative, FileReplaceResult.Replaced, 0, outcome.Reason, false) { Restored = true },
                UndoFileResult.ChangedSince => new ReplaceSummaryItem(outcome.FullPath, relative, FileReplaceResult.Skipped, 0, outcome.Reason, false),
                _ => new ReplaceSummaryItem(outcome.FullPath, relative, FileReplaceResult.Failed, 0, outcome.Reason, false),
            });
        }

        int restored = outcomes.Count(o => o.Result == UndoFileResult.Restored);
        int changed = outcomes.Count(o => o.Result == UndoFileResult.ChangedSince);
        int failed = outcomes.Count(o => o.Result == UndoFileResult.Failed);
        var parts = new List<string> { $"Undo Replace in Files restored {FindInFilesViewModel.Count(restored, "file", "files")}." };
        if (changed > 0)
        {
            parts.Add($"{FindInFilesViewModel.Count(changed, "file", "files")} changed after the replace and {(changed == 1 ? "was" : "were")} left as {(changed == 1 ? "it is" : "they are")}.");
        }

        if (failed > 0)
        {
            parts.Add($"{FindInFilesViewModel.Count(failed, "file", "files")} could not be restored.");
        }

        SummaryText = string.Join(" ", parts);
        ProgressText = string.Empty;
        Stage = ReplaceStage.Summary;
        OnPropertyChanged(nameof(CanUndo));
        _idle.TrySetResult();
    }

    /// <summary>Done in the summary: back to the search results. The undo copies stay until Folio closes or the next replace that changes something.</summary>
    public void Close()
    {
        if (_stage == ReplaceStage.Summary)
        {
            Reset();
            Stage = ReplaceStage.Idle;
        }
    }

    /// <summary>
    /// Enter or double click in the preview: a replacement opens its file at the match (read only: nothing is replaced); a file
    /// row does nothing (the tree folds it).
    /// </summary>
    public async Task OpenPreviewItemAsync(object? item)
    {
        if (item is ReplacePreviewMatchViewModel match && await _host.OpenFileAsync(match.File.FullPath).ConfigureAwait(true) is { } tab)
        {
            tab.ShowEditorForReveal();
            tab.RequestReveal(match.Edit.Line, match.Edit.Column, match.Edit.EndLine, match.Edit.EndColumn);
        }
    }

    /// <summary>Space in the preview: ticks or unticks the selected file or replacement.</summary>
    public static void Toggle(object? item)
    {
        switch (item)
        {
            case ReplacePreviewMatchViewModel match:
                match.IsChecked = !match.IsChecked;
                break;
            case ReplacePreviewFileViewModel file when file.CanReplace:
                file.IsChecked = file.IsChecked != true;
                break;
        }
    }

    /// <summary>Opens a summary file (or activates its tab).</summary>
    public Task<DocumentTabViewModel?> OpenAsync(ReplaceSummaryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return _host.OpenFileAsync(item.FullPath);
    }

    /// <summary>Releases the planning and the undo copies of this panel.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _planning?.Cancel();
        _undo?.Release();
        _undo = null;
        _idle.TrySetResult();
    }

    /// <summary>
    /// Makes <paramref name="run"/> (null when nothing on disk can be restored) what Undo Replace in Files undoes, and deletes
    /// the copies of the replace before it. A panel closed while files were written keeps nothing.
    /// </summary>
    private void SetUndo(ReplaceUndoRun? run)
    {
        _undo?.Release();
        _undo = null;
        if (!_disposed && run is { CanUndo: true })
        {
            _undo = run;
        }
        else
        {
            run?.Release();
        }

        OnPropertyChanged(nameof(CanUndo));
    }

    private void SetUndoIsForPrevious(bool value)
    {
        if (SetProperty(ref _undoIsForPrevious, value, nameof(UndoText)))
        {
            OnPropertyChanged(nameof(UndoToolTip));
        }
    }

    /// <summary>A tick changed: recount the totals.</summary>
    internal void OnCheckedChanged()
    {
        int replacements = 0;
        int files = 0;
        foreach (ReplacePreviewFileViewModel file in _previewFiles)
        {
            replacements += file.CheckedCount;
            files += file.CheckedCount > 0 ? 1 : 0;
        }

        _checkedReplacements = replacements;
        _checkedFiles = files;
        OnPropertyChanged(nameof(CheckedReplacements));
        OnPropertyChanged(nameof(CheckedFiles));
        OnPropertyChanged(nameof(CanApply));
        TotalsText = $"{FindInFilesViewModel.Count(replacements, "replacement", "replacements")} in {FindInFilesViewModel.Count(files, "file", "files")}";
    }

    private static TaskCompletionSource Done()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
        return done;
    }

    private static PlanResult PlanOne(ReplacePlanner planner, PlanItem item, string? root, CancellationToken cancellationToken)
    {
        if (item.Tab is not null)
        {
            if (item.TabReadOnly)
            {
                return new PlanResult(item, [], "The tab is read-only, so it is not changed.", null);
            }

            IReadOnlyList<ReplaceEdit> edits = planner.PlanText(item.Document!.Text, out ReplaceFileStatus status, cancellationToken);
            string? reason = status switch
            {
                ReplaceFileStatus.Ready => null,
                ReplaceFileStatus.NoMatches => "The open tab has no match: search again.",
                ReplaceFileStatus.TooManyMatches => $"More than {ReplacePlanner.MaxEditsPerFile:N0} matches: narrow the search.",
                _ => ReplacePlanner.TimedOutReason,
            };
            return new PlanResult(item, edits, reason, null);
        }

        FileReplacePlan plan = planner.PlanFile(item.FullPath, item.RelativePath, item.SearchedSha256, cancellationToken);
        return new PlanResult(item, plan.Edits, plan.Status == ReplaceFileStatus.Ready ? null : plan.Reason, plan, root is null ? null : LinkOut.TargetOutside(item.FullPath, root));
    }

    private async Task<ReplaceSummaryItem> ApplyToTabAsync(ReplacePreviewFileViewModel row)
    {
        ReplaceSummaryItem Skip(string reason) => new(row.FullPath, row.RelativePath, FileReplaceResult.Skipped, 0, reason, true);
        DocumentTabViewModel tab = row.Tab!;
        TextDocument planned = row.PlannedDocument!;
        if (!ReferenceEquals(tab.Document, planned))
        {
            return Skip("The tab changed after the preview: search again.");
        }

        if (tab.IsReadOnly)
        {
            return Skip("The tab is read-only, so it was not changed.");
        }

        IReadOnlyList<ReplaceEdit> edits = row.CheckedEdits();
        if (!ReplacePlanner.TryApplyToDocument(planned, edits, out TextDocument? target, out string? reason))
        {
            return Skip(reason!);
        }

        PageEditOutcome outcome = await tab.ApplyReplaceInFilesAsync(planned, target!).ConfigureAwait(true);
        return outcome switch
        {
            PageEditOutcome.Applied => new ReplaceSummaryItem(row.FullPath, row.RelativePath, FileReplaceResult.Replaced, edits.Count, null, true) { UndoKey = UndoKey },
            PageEditOutcome.Overtaken => Skip("The tab changed while replacing (your edit was kept): search again."),
            _ => new ReplaceSummaryItem(row.FullPath, row.RelativePath, FileReplaceResult.Failed, 0, "The editor did not take the change; nothing was changed.", true),
        };
    }

    private void ShowSummary(List<ReplaceSummaryItem> outcomes, int unticked)
    {
        _summary.Clear();
        foreach (ReplaceSummaryItem item in outcomes
            .OrderBy(o => o.Result switch { FileReplaceResult.Failed => 0, FileReplaceResult.Skipped => 2, _ => 1 })
            .ThenBy(o => o.RelativePath, StringComparer.OrdinalIgnoreCase))
        {
            _summary.Add(item);
        }

        int replaced = outcomes.Where(o => o.Result == FileReplaceResult.Replaced).Sum(o => o.Replacements);
        int changedFiles = outcomes.Count(o => o.Result == FileReplaceResult.Replaced);
        int tabs = outcomes.Count(o => o.Result == FileReplaceResult.Replaced && o.InTab);
        int skipped = outcomes.Count(o => o.Result == FileReplaceResult.Skipped);
        int failed = outcomes.Count(o => o.Result == FileReplaceResult.Failed);
        var parts = new List<string>
        {
            $"Replaced {FindInFilesViewModel.Count(replaced, "match", "matches")} in {FindInFilesViewModel.Count(changedFiles, "file", "files")}"
            + (tabs > 0 ? $" ({FindInFilesViewModel.Count(tabs, "open tab", "open tabs")}, not saved yet)." : "."),
        };
        if (skipped > 0)
        {
            parts.Add($"{FindInFilesViewModel.Count(skipped, "file", "files")} skipped.");
        }

        if (failed > 0)
        {
            parts.Add($"{FindInFilesViewModel.Count(failed, "file", "files")} failed.");
        }

        if (unticked > 0)
        {
            parts.Add($"{FindInFilesViewModel.Count(unticked, "file was", "files were")} unticked and left alone.");
        }

        SummaryText = string.Join(" ", parts);
        ProgressText = string.Empty;
        Stage = ReplaceStage.Summary;
        OnPropertyChanged(nameof(CanUndo));
    }

    private string RelativeOf(string fullPath)
    {
        string? root = _host.Root;
        return root is not null && PathIdentity.Below(fullPath, root) is { } relative ? relative.Replace('\\', '/') : fullPath;
    }

    private void Reset()
    {
        _previewFiles.Clear();
        _summary.Clear();
        TotalsText = string.Empty;
        SummaryText = string.Empty;
        ProgressText = string.Empty;
        Note = string.Empty;
        _checkedReplacements = 0;
        _checkedFiles = 0;
        OnPropertyChanged(nameof(CheckedReplacements));
        OnPropertyChanged(nameof(CheckedFiles));
        OnPropertyChanged(nameof(CanApply));
    }

    private sealed record PlanItem(string FullPath, string RelativePath, string? SearchedSha256, DocumentTabViewModel? Tab, TextDocument? Document, bool TabReadOnly);

    private sealed record PlanResult(PlanItem Item, IReadOnlyList<ReplaceEdit> Edits, string? Reason, FileReplacePlan? DiskPlan, string? LinkTarget = null);
}
