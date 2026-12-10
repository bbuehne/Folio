using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Folio.App.Wpf.Dialogs;
using Folio.ViewModels.Shell;
using Microsoft.Win32;

namespace Folio.App.Wpf.Services;

/// <summary>
/// <see cref="IWorkspaceShell"/> for WPF (folio-y2u.1): the common folder picker (<see cref="OpenFolderDialog"/>), the themed
/// name prompt (<see cref="ShellDialog.ShowTextPrompt"/>) and Explorer with the item selected (SHOpenFolderAndSelectItems).
/// </summary>
internal sealed partial class WorkspaceShellService(Func<Window?> owner) : IWorkspaceShell
{
    public Task<string?> PickFolderAsync(string? initialDirectory)
    {
        var dialog = new OpenFolderDialog { Title = "Open Folder", Multiselect = false };
        if (initialDirectory is { } dir && Directory.Exists(dir))
        {
            dialog.InitialDirectory = dir;
        }

        bool ok = owner() is { IsLoaded: true } window ? dialog.ShowDialog(window) == true : dialog.ShowDialog() == true;
        return Task.FromResult(ok && !string.IsNullOrEmpty(dialog.FolderName) ? dialog.FolderName : null);
    }

    public Task<string?> PromptTextAsync(TextPromptRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        string? text = ShellDialog.ShowTextPrompt(
            owner(),
            request.Title,
            request.Message,
            new DialogTextInput(request.InitialText, request.SelectionLength, request.Validate),
            request.ConfirmText);
        return Task.FromResult(text);
    }

    public bool RevealInExplorer(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return false;
        }

        // ILCreateFromPathW + SHOpenFolderAndSelectItems opens the parent folder with the item selected, reusing an Explorer
        // window that already shows it; no command line is built from the path.
        IntPtr pidl = ILCreateFromPathW(Path.GetFullPath(path));
        if (pidl == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            return SHOpenFolderAndSelectItems(pidl, 0, IntPtr.Zero, 0) >= 0;
        }
        finally
        {
            ILFree(pidl);
        }
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr ILCreateFromPathW(string pszPath);

    [LibraryImport("shell32.dll")]
    private static partial void ILFree(IntPtr pidl);

    [LibraryImport("shell32.dll")]
    private static partial int SHOpenFolderAndSelectItems(IntPtr pidlFolder, uint cidl, IntPtr apidl, uint dwFlags);
}
