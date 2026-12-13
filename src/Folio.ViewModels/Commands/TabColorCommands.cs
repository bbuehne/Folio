namespace Folio.ViewModels.Commands;

/// <summary>
/// "Tab Color..." in the Command Palette (folio-7s4, ADR 0823): opens the Tab Color dialog for the active tab. The tab's context
/// menu opens the same dialog for the tab that was right-clicked. No default shortcut.
/// </summary>
internal static class TabColorCommands
{
    public static void Register(CommandRegistry registry, AppViewModel app, Func<DocumentTabViewModel?> active)
    {
        registry.Register(new FolioCommand(CommandIds.TabColor, "Tab Color...", "Tab", null,
            (_, _) =>
            {
                app.ShowTabColorDialog(active() ?? throw new InvalidOperationException("Tab Color needs an active tab."));
                return Task.CompletedTask;
            },
            () => active() is not null && app.CanShowTabColorDialog));
    }
}
