using Folio.ViewModels.Search;

namespace Folio.ViewModels.Commands;

/// <summary>
/// The search commands (SPEC 5.7): Find in Files (folio-y2u.6), and Find, Find Next, Find Previous and Replace in the open
/// document (folio-6ov, ADR 0824). Registered by <see cref="WorkspaceCommands.Register"/>.
/// </summary>
internal static class SearchCommands
{
    private const string Category = "Search";

    public static void Register(AppViewModel app, CommandRegistry registry)
    {
        registry.Register(new FolioCommand(CommandIds.SearchFindInFiles, "Find in Files", Category, "Ctrl+Shift+F",
            (arg, _) =>
            {
                WindowViewModel window = app.MostRecentWindow!;
                // A string argument is the text to find (scripts, tests); otherwise the editor's one-line selection, if any.
                window.FindInFiles.Open(arg as string ?? FindInFilesViewModel.SeedFrom(window.ActiveTab));
                return Task.CompletedTask;
            },
            () => app.MostRecentWindow is not null));

        // Replace in Files (folio-5al, ADR 0825): the same panel with its Replace box; nothing is written before the preview.
        registry.Register(new FolioCommand(CommandIds.SearchReplaceInFiles, "Replace in Files", Category, "Ctrl+Shift+H",
            (arg, _) =>
            {
                WindowViewModel window = app.MostRecentWindow!;
                window.FindInFiles.OpenReplace(arg as string ?? FindInFilesViewModel.SeedFrom(window.ActiveTab));
                return Task.CompletedTask;
            },
            () => app.MostRecentWindow is not null));

        DocumentTabViewModel? Active() => app.MostRecentWindow?.ActiveTab;

        // The gestures are forwarded by the editor page (ADR 0123) with the region they were pressed in, and taken by the HTML
        // view (ADR 0406), so the tab knows which view the user meant. Monaco's own Ctrl+F/Ctrl+H/F3 are replaced, not doubled.
        RegisterFind(registry, CommandIds.SearchFind, "Find", "Ctrl+F", FindAction.Find, Active, t => t.CanFind);
        RegisterFind(registry, CommandIds.SearchFindNext, "Find Next", "F3", FindAction.FindNext, Active, t => t.CanFind);
        RegisterFind(registry, CommandIds.SearchFindPrevious, "Find Previous", "Shift+F3", FindAction.FindPrevious, Active, t => t.CanFind);
        RegisterFind(registry, CommandIds.SearchReplace, "Replace", "Ctrl+H", FindAction.Replace, Active, t => t.CanReplace);
    }

    private static void RegisterFind(
        CommandRegistry registry,
        string id,
        string name,
        string gesture,
        FindAction action,
        Func<DocumentTabViewModel?> active,
        Func<DocumentTabViewModel, bool> enabled) =>
        registry.Register(new FolioCommand(id, name, Category, gesture,
            (arg, _) =>
            {
                active()!.RunFind(action, arg);
                return Task.CompletedTask;
            },
            () => active() is { } tab && enabled(tab)));
}
