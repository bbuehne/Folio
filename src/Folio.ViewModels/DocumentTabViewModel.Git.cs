using Folio.Core.Documents;
using Folio.Core.Git;
using Folio.ViewModels.Git;
using Folio.ViewModels.History;

namespace Folio.ViewModels;

/// <summary>The tab's Git status and its changes since the last commit (ADR 0873).</summary>
public sealed partial class DocumentTabViewModel
{
    private GitFileStatus? _gitStatus;

    /// <summary>Reads repositories for the tab. Set by <see cref="AppViewModel"/> while the tab is in a window; null for a lone tab.</summary>
    internal GitStatusService? Git { get; set; }

    /// <summary>How the file on disk stands against Git, as last read while the tab was shown; null when there is nothing to say.</summary>
    public GitFileStatus? GitStatus
    {
        get => _gitStatus;
        internal set
        {
            if (SetProperty(ref _gitStatus, value))
            {
                OnPropertyChanged(nameof(GitStatusText));
                OnPropertyChanged(nameof(GitStatusDescription));
            }
        }
    }

    /// <summary>The status in a word or two for the status bar, for example "Git: modified"; empty when there is nothing to say.</summary>
    public string GitStatusText => GitWords.Short(_gitStatus);

    /// <summary>The status as a sentence, for its tooltip and accessible name.</summary>
    public string GitStatusDescription => GitWords.Long(_gitStatus);

    /// <summary>
    /// Changes, Show Changes Since Last Commit: the file in the last commit against the buffer, in the comparison of Show What Changed.
    /// Never a dialog: <see cref="WhatChangedText"/> says why when there is nothing to show.
    /// </summary>
    internal async Task ShowChangesSinceCommitAsync()
    {
        int generation = ++_whatChangedGeneration;
        ClearWhatChangedText();
        string text = await OpenChangesSinceCommitAsync(() => generation == _whatChangedGeneration).ConfigureAwait(true);
        if (generation == _whatChangedGeneration)
        {
            WhatChangedText = text;
        }
    }

    private async Task<string> OpenChangesSinceCommitAsync(Func<bool> isWanted)
    {
        if (FilePath is not { } path)
        {
            return "Save this document first: only a saved file can be in a Git repository.";
        }

        if (Git is not { } git)
        {
            return "Git status is not available for this tab.";
        }

        if (!git.IsEnabled)
        {
            return "Git status is off (Settings, Files), so Folio does not read the last commit.";
        }

        GitAnswer<GitHeadVersion> answer = await git.ReadHeadAsync(path, (int)DocumentLoadOptions.DefaultMaxBytes).ConfigureAwait(true);
        if (!isWanted())
        {
            return string.Empty;
        }

        switch (answer.Value)
        {
            case null when answer.StateFolders is null:
                return "This file is not in a Git repository Folio can read.";
            case null or { Status: GitHeadVersionStatus.Unreadable }:
                return "Folio could not read this file's Git repository.";
            case { Status: GitHeadVersionStatus.NoCommit }:
                return "This Git repository has no commit yet.";
            case { Status: GitHeadVersionStatus.NotInCommit }:
                return "The last commit does not have this file.";
            case { Status: GitHeadVersionStatus.TooLarge }:
                return "The file in the last commit is too large to compare.";
            case { Status: GitHeadVersionStatus.NotOnThisComputer }:
                return "This repository does not hold the last commit's version on this computer, and Folio does not download it.";
            case { IsLfsPointer: true }:
                return "The last commit holds only a Git LFS pointer for this file, so there is no text to compare.";
        }

        GitHeadVersion head = answer.Value;
        string label = $"Last commit ({head.Commit})" + (head.RenamedFrom is { } from ? $", as {from}" : string.Empty);
        BufferComparisonResult result = await BufferComparison.OpenAsync(this, head.Bytes, label, isWanted, onlyIfLinesDiffer: true).ConfigureAwait(true);
        return result.Status switch
        {
            BufferComparisonStatus.Shown => result.Note,
            BufferComparisonStatus.SameLines => $"No changes since the last commit ({head.Commit}).{result.Note}",
            BufferComparisonStatus.NotText => "The file in the last commit is not text, so there is nothing to compare.",
            BufferComparisonStatus.Superseded => string.Empty,
            _ => "The editor could not show the changes. Try again once the document has loaded.",
        };
    }
}
