using Folio.Core.Workspace;
using Folio.ViewModels.Shell;
using Foundation;

namespace Folio.App.Maui.Services;

/// <summary>What the folder sidebar asks of the Mac: the folder panel, a name, and Finder. Main thread.</summary>
internal sealed class MacWorkspaceShell(MacDialogs dialogs) : IWorkspaceShell
{
    public Task<string?> PickFolderAsync(string? initialDirectory) => MacAppKit.PickFolderAsync(initialDirectory);

    public Task<string?> PromptTextAsync(TextPromptRequest request) => dialogs.PromptTextAsync(request);

    public bool RevealInExplorer(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return false;
        MacAppKit.RevealInFinder(path);
        return true;
    }
}

/// <summary>The Trash. macOS moves the item there or reports an error; it never deletes one instead (ADR 0522).</summary>
internal sealed class MacTrash : IRecycleBin
{
    public Task<string?> RecycleAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Task.Run(() => Move(path), cancellationToken);
    }

    private static string? Move(string path)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        bool folder = Directory.Exists(path);
        if (!folder && !File.Exists(path)) throw new RecycleBinException($"\"{name}\" no longer exists.");
        using NSUrl url = NSUrl.CreateFileUrl(path, folder, null);
        if (!NSFileManager.DefaultManager.TrashItem(url, out NSUrl? moved, out NSError? error))
        {
            throw new RecycleBinException($"\"{name}\" could not be moved to the Trash, so nothing was deleted: {error?.LocalizedDescription ?? "macOS gave no reason"}");
        }

        return moved?.Path;
    }
}
