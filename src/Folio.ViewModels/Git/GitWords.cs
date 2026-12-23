using Folio.Core.Git;

namespace Folio.ViewModels.Git;

/// <summary>What the window says about a file's Git status (ADR 0873). The words carry the meaning; no colour does.</summary>
internal static class GitWords
{
    /// <summary>The status bar's short text; empty when there is nothing to say.</summary>
    public static string Short(GitFileStatus? status) => status?.State switch
    {
        GitFileState.Clean => "Git: no changes",
        GitFileState.Modified => "Git: modified",
        GitFileState.Staged => "Git: staged",
        GitFileState.Untracked => "Git: untracked",
        GitFileState.Ignored => "Git: ignored",
        GitFileState.Conflict => "Git: conflict",
        GitFileState.Deleted => "Git: deleted",
        _ => string.Empty,
    };

    /// <summary>The whole sentence, for the tooltip and the accessible name; empty when there is nothing to say.</summary>
    public static string Long(GitFileStatus? status) => status switch
    {
        null => string.Empty,
        { State: GitFileState.Clean, OnlyLineEndingsDiffer: true } =>
            "Git: the file on disk is the last commit's with other line endings. Whether Git counts that as a change depends on its settings.",
        { State: GitFileState.Clean } => "Git: the file on disk has not changed since the last commit.",
        { State: GitFileState.Modified, IsNew: true } => "Git: the file on disk is new, and it changed after it was staged for the next commit.",
        { State: GitFileState.Modified, IsStaged: true } => "Git: the file on disk has changes staged for the next commit, and it changed again after that.",
        { State: GitFileState.Modified } => "Git: the file on disk has changed since the last commit, and the changes are not staged.",
        { State: GitFileState.Staged, RenamedFrom: { } from } => $"Git: the file was renamed from {from}; that is staged for the next commit.",
        { State: GitFileState.Staged, IsNew: true } => "Git: the file is new and staged for the next commit.",
        { State: GitFileState.Staged } => "Git: the changes of the file on disk are staged for the next commit.",
        { State: GitFileState.Untracked } => "Git: the file on disk is not tracked.",
        { State: GitFileState.Ignored } => "Git: the file on disk is ignored.",
        { State: GitFileState.Conflict } => "Git: a merge left conflicts in this file.",
        { State: GitFileState.Deleted } => "Git: the file is tracked, but it is not on disk.",
        _ => string.Empty,
    };

    /// <summary>The letter or dot after the name of a tree row; empty for none.</summary>
    public static string Mark(GitFileStatus? status) => status?.State switch
    {
        GitFileState.Modified => "M",
        GitFileState.Staged => "S",
        GitFileState.Untracked => "U",
        GitFileState.Conflict => "!",
        GitFileState.Deleted => "D",
        GitFileState.ContainsChanges => "\u2022",
        _ => string.Empty,
    };

    /// <summary>The words for the mark, for a tree row's accessible name and tooltip; null for none.</summary>
    public static string? Row(GitFileStatus? status) => status?.State switch
    {
        GitFileState.Modified when status.IsStaged => "Git: staged and modified again",
        GitFileState.Modified => "Git: modified",
        GitFileState.Staged => "Git: staged",
        GitFileState.Untracked => "Git: untracked",
        GitFileState.Ignored => "Git: ignored",
        GitFileState.Conflict => "Git: conflict",
        GitFileState.Deleted => "Git: deleted",
        GitFileState.ContainsChanges => "Git: contains changes",
        _ => null,
    };
}
