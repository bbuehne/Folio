using Folio.Core;
using Folio.ViewModels.Workspace;

namespace Folio.ViewModels.Commands;

/// <summary>
/// The workspace commands (SPEC 5.7, folio-y2u.1): Open/Close Folder, the sidebar, and the tree's file operations, which act on
/// the selected row of the most recent window's tree. Registered by <see cref="WorkspaceCommands.Register"/>.
/// </summary>
internal static class WorkspaceTreeCommands
{
    private const string Category = "Workspace";

    public static void Register(AppViewModel app, CommandRegistry registry)
    {
        WindowViewModel? Window() => app.MostRecentWindow;
        WorkspaceViewModel? Workspace() => app.MostRecentWindow?.Workspace;
        WorkspaceItemViewModel? Selected() => Workspace()?.SelectedItem is { IsEntry: true } item ? item : null;
        bool HasShell() => app.WorkspaceShell is not null;

        registry.Register(new FolioCommand(CommandIds.WorkspaceOpenFolder, "Open Folder...", "File", null,
            async (arg, _) =>
            {
                WindowViewModel window = Window() ?? app.NewWindow();
                string? folder = arg as string;
                if (folder is null)
                {
                    string? initial = window.WorkspaceRoot
                        ?? (window.ActiveTab?.FilePath is { } file ? Path.GetDirectoryName(file) : null);
                    RequireShell();
                    folder = await app.WorkspaceShell!.PickFolderAsync(initial).ConfigureAwait(true);
                }

                if (folder is not null)
                {
                    // Through the open path, so a window that already shows another folder leaves it alone (ADR 0525).
                    await window.OpenDocumentAsync(folder).ConfigureAwait(true);
                }
            }));

        registry.Register(new FolioCommand(CommandIds.WorkspaceOpenRecentFolder, "Open Recent Folder", "File", null,
            async (arg, ct) =>
            {
                if (arg is not string path)
                {
                    throw new ArgumentException($"{CommandIds.WorkspaceOpenRecentFolder} needs the folder path as its argument.", nameof(arg));
                }

                if (!Directory.Exists(path))
                {
                    // A moved or deleted folder is reported, and the user may drop it from the list (a missing recent file is
                    // pruned at start; this one was clicked, so it is asked).
                    bool remove = await app.Dialogs.ConfirmAsync(new Shell.ConfirmRequest(
                        "Folder not found",
                        $"The folder \"{path}\" no longer exists.\n\nRemove it from the recent folders?",
                        "Remove")).ConfigureAwait(true);
                    if (remove)
                    {
                        app.RemoveRecentFolder(path);
                    }

                    return;
                }

                // Through the open path, so ADR 0525 applies: a window that already shows another folder gets a new window.
                await app.OpenPathsAsync([path], newWindow: false, ct).ConfigureAwait(true);
            }));

        void RequireShell()
        {
            if (!HasShell())
            {
                throw new InvalidOperationException("No folder picker is attached; pass the folder path as the argument.");
            }
        }

        registry.Register(new FolioCommand(CommandIds.WorkspaceCloseFolder, "Close Folder", "File", null,
            (_, _) =>
            {
                Window()!.CloseFolder();
                return Task.CompletedTask;
            },
            () => Workspace() is not null));

        registry.Register(new FolioCommand(CommandIds.WorkspaceToggleSidebar, "Toggle Sidebar", "View", null,
            (_, _) =>
            {
                WindowViewModel window = Window()!;
                window.IsSidebarVisible = !window.IsSidebarVisible;
                return Task.CompletedTask;
            },
            () => Workspace() is not null));

        registry.Register(new FolioCommand(CommandIds.WorkspaceNewFile, "New File in Folder...", Category, null,
            async (_, _) => await Workspace()!.NewFileAsync(Selected()).ConfigureAwait(true),
            () => Workspace() is not null && HasShell()));

        registry.Register(new FolioCommand(CommandIds.WorkspaceNewFolder, "New Folder...", Category, null,
            async (_, _) => await Workspace()!.NewFolderAsync(Selected()).ConfigureAwait(true),
            () => Workspace() is not null && HasShell()));

        // F2 and Delete belong to the editor everywhere else, so they are bound on the tree only (MainWindow.AddTreeKeyBindings).
        registry.Register(new FolioCommand(CommandIds.WorkspaceRename, "Rename...", Category, null,
            async (_, _) => await Workspace()!.RenameAsync(Selected()!).ConfigureAwait(true),
            () => Selected() is not null && HasShell())
        { ScopedGesture = "F2", GestureScope = FolioCommand.FolderTreeScope });

        registry.Register(new FolioCommand(CommandIds.WorkspaceDelete, $"Delete (Move to {SystemWords.RecycleBin})", Category, null,
            async (_, _) => await Workspace()!.DeleteAsync(Selected()!).ConfigureAwait(true),
            () => Selected() is not null && app.RecycleBin is not null)
        { ScopedGesture = "Delete", GestureScope = FolioCommand.FolderTreeScope });

        registry.Register(new FolioCommand(CommandIds.WorkspaceRevealInExplorer, $"Reveal in {SystemWords.FileManager}", Category, null,
            (_, _) =>
            {
                Workspace()!.RevealInExplorer(Selected());
                return Task.CompletedTask;
            },
            () => Workspace() is not null && HasShell()));

        registry.Register(new FolioCommand(CommandIds.WorkspaceCopyPath, "Copy Path of Selected Item", Category, null,
            async (_, _) => await Workspace()!.CopyPathAsync(Selected()).ConfigureAwait(true),
            () => Workspace() is not null));

        registry.Register(new FolioCommand(CommandIds.WorkspaceRefresh, "Refresh Folder", Category, null,
            async (_, _) => await Workspace()!.RefreshAsync().ConfigureAwait(true),
            () => Workspace() is not null));

        registry.Register(new FolioCommand(CommandIds.WorkspaceCollapseAll, "Collapse Folders", Category, null,
            (_, _) =>
            {
                Workspace()!.CollapseAll();
                return Task.CompletedTask;
            },
            () => Workspace() is not null));

        registry.Register(new FolioCommand(CommandIds.WorkspaceToggleHidden, "Show Hidden Files", Category, null,
            (_, _) =>
            {
                WorkspaceViewModel workspace = Workspace()!;
                workspace.ShowHidden = !workspace.ShowHidden;
                return Task.CompletedTask;
            },
            () => Workspace() is not null));

        registry.Register(new FolioCommand(CommandIds.WorkspaceToggleSupportedOnly, "Show Only Supported Files", Category, null,
            (_, _) =>
            {
                WorkspaceViewModel workspace = Workspace()!;
                workspace.ShowSupportedOnly = !workspace.ShowSupportedOnly;
                return Task.CompletedTask;
            },
            () => Workspace() is not null));

        registry.Register(new FolioCommand(CommandIds.WorkspaceToggleIgnored, "Show Ignored Files", Category, null,
            (_, _) =>
            {
                WorkspaceViewModel workspace = Workspace()!;
                workspace.ShowIgnored = !workspace.ShowIgnored;
                return Task.CompletedTask;
            },
            () => Workspace() is not null));
    }
}
