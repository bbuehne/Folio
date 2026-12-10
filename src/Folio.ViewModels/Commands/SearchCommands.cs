using Folio.ViewModels.Search;

namespace Folio.ViewModels.Commands;

/// <summary>The search commands (SPEC 5.7): Find in Files (folio-y2u.6). Registered by <see cref="WorkspaceCommands.Register"/>.</summary>
internal static class SearchCommands
{
    public static void Register(AppViewModel app, CommandRegistry registry) =>
        registry.Register(new FolioCommand(CommandIds.SearchFindInFiles, "Find in Files", "Search", "Ctrl+Shift+F",
            (arg, _) =>
            {
                WindowViewModel window = app.MostRecentWindow!;
                // A string argument is the text to find (scripts, tests); otherwise the editor's one-line selection, if any.
                window.FindInFiles.Open(arg as string ?? FindInFilesViewModel.SeedFrom(window.ActiveTab));
                return Task.CompletedTask;
            },
            () => app.MostRecentWindow is not null));
}
