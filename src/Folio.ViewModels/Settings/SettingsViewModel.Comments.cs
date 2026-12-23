using CommunityToolkit.Mvvm.Input;
using Folio.Core.Comments;
using Folio.ViewModels.Shell;

namespace Folio.ViewModels.Settings;

/// <summary>Settings, Files, Comments: Delete all comments (ADR 0869, third addendum).</summary>
public sealed partial class SettingsViewModel
{
    private AsyncRelayCommand? _deleteAllCommentsCommand;
    private string _commentsStatusText = string.Empty;

    /// <summary>True in the running app, which has comments to delete.</summary>
    public bool HasCommentsService => _services.DeleteAllComments is not null;

    /// <summary>"Delete all comments...": asks, then deletes every comment of every file.</summary>
    public IAsyncRelayCommand DeleteAllCommentsCommand =>
        _deleteAllCommentsCommand ??= new AsyncRelayCommand(DeleteAllCommentsAsync, () => !_disposed && HasCommentsService);

    /// <summary>How the last deletion ended; empty before one.</summary>
    public string CommentsStatusText
    {
        get => _commentsStatusText;
        private set => SetProperty(ref _commentsStatusText, value);
    }

    private async Task DeleteAllCommentsAsync()
    {
        if (_services.DeleteAllComments is not { } deleteAll)
        {
            return;
        }

        bool confirmed = await _dialogs.ConfirmAsync(new ConfirmRequest(
            "Delete all comments?",
            "Deletes every comment and every reply on every file, open and resolved. Documents that are open now lose their comments and marks too. Your files are not changed. This cannot be undone.",
            "Delete all comments")).ConfigureAwait(true);
        if (!confirmed)
        {
            return;
        }

        CommentsStatusText = string.Empty;
        CommentDeleteAllResult result = await deleteAll().ConfigureAwait(true);
        CommentsStatusText = result switch
        {
            { Status: CommentStatus.Done, FilesDeleted: 0 } => "There were no comments.",
            { Status: CommentStatus.Done, FilesDeleted: 1 } => "The comments of 1 file were deleted.",
            { Status: CommentStatus.Done } => $"The comments of {result.FilesDeleted} files were deleted.",
            _ => result.Reason ?? "The comments could not be deleted.",
        };
    }
}
