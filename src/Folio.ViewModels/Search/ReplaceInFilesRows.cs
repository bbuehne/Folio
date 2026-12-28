using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Documents;
using Folio.Core.Search;

namespace Folio.ViewModels.Search;

/// <summary>
/// A file row of the Replace in Files preview (folio-5al, ADR 0825): the file, its planned replacements and whether they are
/// ticked. A file that cannot be changed (changed since the search, read-only, not round-trippable...) has no ticked matches,
/// <see cref="CanReplace"/> false and the reason.
/// </summary>
public sealed class ReplacePreviewFileViewModel : ObservableObject
{
    private bool _isExpanded = true;
    private bool _isSelected;
    private bool _updating;
    private int _checkedCount;

    internal ReplacePreviewFileViewModel(
        ReplaceInFilesViewModel owner,
        string fullPath,
        string relativePath,
        IReadOnlyList<ReplaceEdit> edits,
        string? reason,
        FileReplacePlan? diskPlan,
        DocumentTabViewModel? tab,
        TextDocument? plannedDocument,
        string? linkTarget = null)
    {
        Owner = owner;
        FullPath = fullPath;
        RelativePath = relativePath;
        int slash = relativePath.LastIndexOf('/');
        FileName = slash < 0 ? relativePath : relativePath[(slash + 1)..];
        Folder = slash < 0 ? string.Empty : relativePath[..slash];
        Reason = reason;
        DiskPlan = diskPlan;
        Tab = tab;
        PlannedDocument = plannedDocument;
        LinkTarget = linkTarget;
        bool ticked = linkTarget is null;
        var matches = new ReplacePreviewMatchViewModel[edits.Count];
        for (int i = 0; i < matches.Length; i++)
        {
            matches[i] = new ReplacePreviewMatchViewModel(this, edits[i], ticked);
        }

        Matches = matches;
        _checkedCount = ticked ? matches.Length : 0;
    }

    internal ReplaceInFilesViewModel Owner { get; }

    /// <summary>Always <see cref="FindInFilesRowKind.File"/>.</summary>
    public FindInFilesRowKind Kind => FindInFilesRowKind.File;

    /// <summary>Absolute path.</summary>
    public string FullPath { get; }

    /// <summary>Path from the workspace root, '/'-separated.</summary>
    public string RelativePath { get; }

    /// <summary>The file's name.</summary>
    public string FileName { get; }

    /// <summary>The folder part of <see cref="RelativePath"/>, empty in the root.</summary>
    public string Folder { get; }

    /// <summary>Why the file is left alone, or null when it can be changed.</summary>
    public string? Reason { get; }

    /// <summary>True when at least one replacement is planned.</summary>
    public bool CanReplace => Matches.Count > 0;

    /// <summary>True when the file is open in a tab: its buffer is changed, not the file on disk.</summary>
    public bool IsOpenInTab => Tab is not null;

    /// <summary>
    /// Where the file really is, when it is a link to a place outside the open folder; null otherwise. Such a file starts unticked.
    /// Always null for a file open in a tab, which is not written here.
    /// </summary>
    public string? LinkTarget { get; }

    /// <summary>"open in a tab: the tab is changed, not the file", or where a link leads; empty for any other file.</summary>
    public string Note => IsOpenInTab ? "open in a tab: the tab is changed, not the file"
        : LinkTarget is not null ? $"a link to {LinkTarget}, outside this folder"
        : string.Empty;

    /// <summary>The planned replacements, in file order.</summary>
    public IReadOnlyList<ReplacePreviewMatchViewModel> Matches { get; }

    /// <summary>Ticked replacements.</summary>
    public int CheckedCount => _checkedCount;

    /// <summary>
    /// The file's check box: true when every replacement is ticked, false when none is, null when some are. Setting it ticks or
    /// unticks every replacement. Always false for a file that cannot be changed.
    /// </summary>
    public bool? IsChecked
    {
        get => _checkedCount == 0 ? false : _checkedCount == Matches.Count ? true : null;
        set
        {
            if (!CanReplace)
            {
                return;
            }

            bool tick = value ?? false;
            _updating = true;
            try
            {
                foreach (ReplacePreviewMatchViewModel match in Matches)
                {
                    match.IsChecked = tick;
                }
            }
            finally
            {
                _updating = false;
            }

            Recount();
        }
    }

    /// <summary>The accessible name of the row (and its check box).</summary>
    public string Name => CanReplace
        ? $"{RelativePath}, {FindInFilesViewModel.Count(Matches.Count, "replacement", "replacements")}{(IsOpenInTab ? ", open in a tab" : LinkTarget is not null ? ", " + Note : string.Empty)}"
        : $"{RelativePath}, not changed: {Reason}";

    /// <summary>Whether the replacements are shown. Default true.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    /// <summary>Tree selection state.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>The disk plan (null for an open tab or a file that could not be planned).</summary>
    internal FileReplacePlan? DiskPlan { get; }

    /// <summary>The tab whose buffer is changed (null for a file on disk).</summary>
    internal DocumentTabViewModel? Tab { get; }

    /// <summary>The tab's document the preview was made from: the tab must still hold it when the replace is applied.</summary>
    internal TextDocument? PlannedDocument { get; }

    /// <summary>The ticked edits, in file order.</summary>
    internal IReadOnlyList<ReplaceEdit> CheckedEdits() => [.. Matches.Where(m => m.IsChecked).Select(m => m.Edit)];

    internal void OnMatchChecked()
    {
        if (!_updating)
        {
            Recount();
        }
    }

    private void Recount()
    {
        int count = Matches.Count(m => m.IsChecked);
        if (count != _checkedCount)
        {
            _checkedCount = count;
            OnPropertyChanged(nameof(CheckedCount));
        }

        OnPropertyChanged(nameof(IsChecked));
        Owner.OnCheckedChanged();
    }
}

/// <summary>One planned replacement in the preview: its line before and after, and its check box.</summary>
public sealed class ReplacePreviewMatchViewModel : ObservableObject
{
    private bool _isChecked;
    private bool _isSelected;
    private bool _isExpanded;
    private ReplacePreviewWindow? _window;

    internal ReplacePreviewMatchViewModel(ReplacePreviewFileViewModel file, ReplaceEdit edit, bool ticked)
    {
        _isChecked = ticked;
        File = file;
        Edit = edit;
    }

    /// <summary>The file row.</summary>
    public ReplacePreviewFileViewModel File { get; }

    /// <summary>Always <see cref="FindInFilesRowKind.Match"/>.</summary>
    public FindInFilesRowKind Kind => FindInFilesRowKind.Match;

    internal ReplaceEdit Edit { get; }

    /// <summary>1-based line.</summary>
    public int Line => Edit.Line;

    /// <summary>Text of the line before the match (cut with an ellipsis when long).</summary>
    public string Prefix => Edit.Preview.Prefix;

    /// <summary>The matched text.</summary>
    public string Removed => Edit.Preview.Removed;

    /// <summary>The replacement.</summary>
    public string Inserted => Edit.Preview.Inserted;

    /// <summary>Text of the line after the match.</summary>
    public string Suffix => Edit.Preview.Suffix;

    /// <summary>
    /// What the narrow panel shows of the line (folio-0ih): a window centred on the change, so the matched text and its
    /// replacement are always visible. <see cref="Tooltip"/> and <see cref="Name"/> keep the whole preview line.
    /// </summary>
    public ReplacePreviewWindow Window => _window ??= ReplacePreviewWindow.Create(Prefix, Removed, Inserted, Suffix);

    /// <summary>Text before the change as the row shows it.</summary>
    public string ShownPrefix => Window.Prefix;

    /// <summary>The matched text as the row shows it (struck out).</summary>
    public string ShownRemoved => Window.Removed;

    /// <summary>The replacement as the row shows it (highlighted).</summary>
    public string ShownInserted => Window.Inserted;

    /// <summary>Text after the change as the row shows it.</summary>
    public string ShownSuffix => Window.Suffix;

    /// <summary>The tooltip and help text: the line before and after on two lines, whole (as far as the preview holds it).</summary>
    public string Tooltip => $"{File.RelativePath}, line {Line}\nBefore: {Edit.Preview.Before}\nAfter:  {Edit.Preview.After}";

    /// <summary>Whether this replacement is made. True at first, unless the file is a link to a place outside the folder.</summary>
    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (SetProperty(ref _isChecked, value))
            {
                File.OnMatchChecked();
            }
        }
    }

    /// <summary>The accessible name of the row (and its check box): file, line, the line before and after.</summary>
    public string Name => $"{File.RelativePath}, line {Line}: {Edit.Preview.Before} becomes {Edit.Preview.After}";

    /// <summary>Tree selection state.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>No children; kept so the shared tree row can bind it.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }
}

/// <summary>One file of the Replace in Files summary: what happened and why. Activating it opens the file.</summary>
/// <param name="FullPath">Absolute path.</param>
/// <param name="RelativePath">Path from the workspace root.</param>
/// <param name="Result">Replaced, skipped or failed.</param>
/// <param name="Replacements">Replacements made.</param>
/// <param name="Reason">Why it was skipped or failed; null when replaced.</param>
/// <param name="InTab">True when the change went to an open tab's buffer (not yet saved).</param>
public sealed record ReplaceSummaryItem(string FullPath, string RelativePath, FileReplaceResult Result, int Replacements, string? Reason, bool InTab)
{
    /// <summary>The key that undoes in a tab, as it is shown.</summary>
    public string UndoKey { get; init; } = "Ctrl+Z";

    /// <summary>"Replaced", "Skipped" or "Failed", with the count or the reason: the row's text.</summary>
    public string Detail => Result switch
    {
        FileReplaceResult.Replaced when Restored => "Restored to its content before Replace in Files" + Note,
        FileReplaceResult.Replaced => FindInFilesViewModel.Count(Replacements, "replacement", "replacements")
            + (InTab ? $" in the open tab (not saved yet; {UndoKey} in the tab undoes it)" : string.Empty) + Note,
        FileReplaceResult.Skipped => "Skipped: " + Reason,
        _ => "Failed: " + Reason,
    };

    /// <summary>For a changed file: where a version another program wrote at the same moment was kept (ADR 0853), or nothing.</summary>
    private string Note => Reason is null ? string.Empty : ". " + Reason;

    /// <summary>A short word for the result's badge.</summary>
    public string ResultText => Result switch
    {
        FileReplaceResult.Replaced when Restored => "Restored",
        FileReplaceResult.Replaced => "Changed",
        FileReplaceResult.Skipped => "Skipped",
        _ => "Failed",
    };

    /// <summary>The accessible name of the row.</summary>
    public string Name => $"{RelativePath}: {ResultText}. {Detail}";

    /// <summary>True in the summary of Undo Replace in Files: <see cref="FileReplaceResult.Replaced"/> means restored.</summary>
    public bool Restored { get; init; }
}
