using CommunityToolkit.Mvvm.ComponentModel;
using Folio.Core.Search;

namespace Folio.ViewModels.Search;

/// <summary>What a row of the Find in Files results tree is (the shell picks its template and icon from it).</summary>
public enum FindInFilesRowKind
{
    /// <summary>A file with matches; its children are the matches.</summary>
    File = 0,

    /// <summary>One match in a file.</summary>
    Match,
}

/// <summary>
/// A file row of the Find in Files results (folio-y2u.6): the file's path and its matches in file order. Built on the UI thread
/// from one <see cref="FileSearchResult"/>; immutable apart from the tree state (expanded, selected).
/// </summary>
public sealed class FindInFilesFileViewModel : ObservableObject
{
    private bool _isExpanded = true;
    private bool _isSelected;

    internal FindInFilesFileViewModel(FileSearchResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        FullPath = result.FullPath;
        RelativePath = result.RelativePath;
        TimedOut = result.TimedOut;
        ContentSha256 = result.ContentSha256;
        int slash = result.RelativePath.LastIndexOf('/');
        FileName = slash < 0 ? result.RelativePath : result.RelativePath[(slash + 1)..];
        Folder = slash < 0 ? string.Empty : result.RelativePath[..slash];
        var matches = new FindInFilesMatchViewModel[result.Matches.Count];
        for (int i = 0; i < matches.Length; i++)
        {
            matches[i] = new FindInFilesMatchViewModel(this, result.Matches[i]);
        }

        Matches = matches;
    }

    /// <summary>Always <see cref="FindInFilesRowKind.File"/>.</summary>
    public FindInFilesRowKind Kind => FindInFilesRowKind.File;

    /// <summary>Absolute path, to open the file.</summary>
    public string FullPath { get; }

    /// <summary>Path from the workspace root, '/'-separated; the sort key of the results.</summary>
    public string RelativePath { get; }

    /// <summary>The file's name.</summary>
    public string FileName { get; }

    /// <summary>The folder part of <see cref="RelativePath"/> ('/'-separated), empty for a file in the root.</summary>
    public string Folder { get; }

    /// <summary>The accessible name of the row: the relative path and the number of matches.</summary>
    public string Name => $"{RelativePath}, {FindInFilesViewModel.Count(Matches.Count, "match", "matches")}";

    /// <summary>True when the regex timed out in this file: <see cref="Matches"/> holds the matches found before.</summary>
    public bool TimedOut { get; }

    /// <summary>Hash of the bytes the search read (Replace in Files refuses the file if it changed since, ADR 0825).</summary>
    internal string? ContentSha256 { get; }

    /// <summary>The matches in file order.</summary>
    public IReadOnlyList<FindInFilesMatchViewModel> Matches { get; }

    /// <summary>Number of matches, for the count badge.</summary>
    public int MatchCount => Matches.Count;

    /// <summary>Whether the matches are shown. Default true.</summary>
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
}

/// <summary>
/// A match row of the Find in Files results: the position (1-based line and UTF-16 column, exclusive end, a Monaco range,
/// ADR 0502) and the preview split around the highlighted part.
/// </summary>
public sealed class FindInFilesMatchViewModel : ObservableObject
{
    private bool _isSelected;
    private bool _isExpanded;
    private readonly string _fullPreview;

    internal FindInFilesMatchViewModel(FindInFilesFileViewModel file, SearchMatch match)
    {
        File = file;
        Line = match.Line;
        Column = match.Column;
        EndLine = match.EndLine;
        EndColumn = match.EndColumn;

        string preview = match.Preview;
        int start = Math.Clamp(match.PreviewMatchStart, 0, preview.Length);
        int length = Math.Clamp(match.PreviewMatchLength, 0, preview.Length - start);

        // Indentation says nothing in a result list: drop leading white space before the match (never inside it).
        int skip = 0;
        while (skip < start && char.IsWhiteSpace(preview[skip]))
        {
            skip++;
        }

        // A narrow pane shows only the start of a row, so keep the match near it: when more than MaxContextBefore
        // characters come before the match, keep only the last KeptContextBefore, from the next word start if there is one
        // (never inside a surrogate pair), with an ellipsis where text was dropped.
        bool cut = match.PreviewOffset > 0;
        _fullPreview = (cut ? "…" : string.Empty) + preview[skip..];
        if (start - skip > MaxContextBefore)
        {
            skip = start - KeptContextBefore;
            int space = preview.IndexOf(' ', skip, start - skip);
            if (space >= 0 && space < start - 1)
            {
                skip = space + 1;
            }
            else if (char.IsLowSurrogate(preview[skip]))
            {
                skip++;
            }

            cut = true;
        }

        PreviewBefore = (cut ? "…" : string.Empty) + preview[skip..start];
        PreviewMatch = preview.Substring(start, length);
        PreviewAfter = preview[(start + length)..];
    }

    /// <summary>Most characters of a match's line shown before it uncut (ADR 0507); the full line is the row's tooltip.</summary>
    public const int MaxContextBefore = 24;

    /// <summary>Characters kept before a match when the text before it is cut (at most; less when it starts a word).</summary>
    public const int KeptContextBefore = 14;

    /// <summary>Always <see cref="FindInFilesRowKind.Match"/>.</summary>
    public FindInFilesRowKind Kind => FindInFilesRowKind.Match;

    /// <summary>The file row this match belongs to.</summary>
    public FindInFilesFileViewModel File { get; }

    /// <summary>1-based line of the first character.</summary>
    public int Line { get; }

    /// <summary>1-based UTF-16 column of the first character.</summary>
    public int Column { get; }

    /// <summary>1-based line just after the last character.</summary>
    public int EndLine { get; }

    /// <summary>1-based UTF-16 column just after the last character (exclusive).</summary>
    public int EndColumn { get; }

    /// <summary>Preview text before the match (leading white space removed; an ellipsis when the line was cut).</summary>
    public string PreviewBefore { get; }

    /// <summary>The highlighted part of the preview.</summary>
    public string PreviewMatch { get; }

    /// <summary>Preview text after the match.</summary>
    public string PreviewAfter { get; }

    /// <summary>The accessible name of the row: "Line N: preview".</summary>
    public string Name => $"Line {Line}: {_fullPreview}";

    /// <summary>Tree selection state.</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>A match has no children; kept so the shared tree row can bind it.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }
}
