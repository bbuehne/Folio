namespace Folio.ViewModels.Commands;

/// <summary>
/// The commands of review comments (ADR 0869, third addendum). Registered by <see cref="WorkspaceCommands.Register"/>. Add Comment and
/// Copy Open Comments stay enabled for a document that takes no comments: they then say why in the status bar, which a grey menu item
/// cannot.
/// </summary>
internal static class CommentCommands
{
    /// <summary>
    /// The default shortcut of Add Comment. Checked to be free when it was chosen: no command or scoped gesture has it, Monaco 0.58 binds
    /// nothing to it (its Ctrl+Shift letters are A, G, I, K, L, O, R and Z), the page has no key of its own there, and there is no AltGr
    /// character involved. Show Comments has none: the menu, the palette and Add Comment reach the panel.
    /// </summary>
    public const string AddGesture = "Ctrl+Shift+Y";

    public static void Register(AppViewModel app, CommandRegistry registry)
    {
        WindowViewModel? Window() => app.MostRecentWindow;

        registry.Register(new FolioCommand(CommandIds.EditAddComment, "Add Comment", "Edit", AddGesture,
            (_, _) => Window()!.AddCommentAsync(),
            () => Window()?.ActiveTab is { IsText: true }));

        registry.Register(new FolioCommand(CommandIds.EditCopyOpenComments, "Copy Open Comments", "Edit", null,
            async (_, _) =>
            {
                DocumentTabViewModel tab = Window()!.ActiveTab!;
                tab.SetCommentNotice(await tab.Comments.CopyOpenAsync(app.Clipboard).ConfigureAwait(true));
            },
            () => Window()?.ActiveTab is { IsText: true }));

        registry.Register(new FolioCommand(CommandIds.ViewComments, "Comments", "View", null,
            (_, _) =>
            {
                Window()!.ToggleCommentsPanel();
                return Task.CompletedTask;
            },
            () => Window() is not null));
    }
}
