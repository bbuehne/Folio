using Folio.Core.Bridge.Protocol;

namespace Folio.ViewModels.Commands;

/// <summary>
/// Edit > Undo, Redo, Cut, Copy, Paste and Select All (folio-tdo, owner q66, ADR 0851). Registered by
/// <see cref="WorkspaceCommands.Register"/>. A focused shell text box takes them (<see cref="Shell.ITextInputEditing"/>); otherwise the
/// active tab runs them on the view the keyboard is in (<see cref="DocumentTabViewModel.CanRunEdit"/>). Their shortcuts are scoped
/// gestures: the editor page, the HTML view and the text boxes handle Ctrl+Z, Ctrl+C and the rest themselves, so the shell binds no key
/// and a key is never handled twice.
/// </summary>
internal static class EditCommands
{
    private const string Category = "Edit";

    /// <summary>The ids in menu order.</summary>
    public static IReadOnlyList<string> Ids { get; } =
        [CommandIds.EditUndo, CommandIds.EditRedo, CommandIds.EditCut, CommandIds.EditCopy, CommandIds.EditPaste, CommandIds.EditSelectAll];

    public static void Register(AppViewModel app, CommandRegistry registry)
    {
        Add(registry, app, CommandIds.EditUndo, "Undo", "Ctrl+Z", EditCommand.Undo);
        Add(registry, app, CommandIds.EditRedo, "Redo", "Ctrl+Y", EditCommand.Redo);
        Add(registry, app, CommandIds.EditCut, "Cut", "Ctrl+X", EditCommand.Cut);
        Add(registry, app, CommandIds.EditCopy, "Copy", "Ctrl+C", EditCommand.Copy);
        Add(registry, app, CommandIds.EditPaste, "Paste", "Ctrl+V", EditCommand.Paste);
        Add(registry, app, CommandIds.EditSelectAll, "Select All", "Ctrl+A", EditCommand.SelectAll);
    }

    /// <summary>Whether <paramref name="command"/> can run: on the focused text box when there is one, else on the active tab.</summary>
    internal static bool CanRun(AppViewModel app, EditCommand command) =>
        app.TextInputEditing.HasFocusedTextInput
            ? app.TextInputEditing.CanExecute(command)
            : app.MostRecentWindow?.ActiveTab is { } tab && tab.CanRunEdit(command);

    /// <summary>Runs <paramref name="command"/> where <see cref="CanRun"/> looked.</summary>
    internal static Task RunAsync(AppViewModel app, EditCommand command, CancellationToken cancellationToken)
    {
        if (app.TextInputEditing.HasFocusedTextInput)
        {
            app.TextInputEditing.Execute(command);
            return Task.CompletedTask;
        }

        return app.MostRecentWindow?.ActiveTab is { } tab ? tab.RunEditAsync(command, cancellationToken) : Task.CompletedTask;
    }

    private static void Add(CommandRegistry registry, AppViewModel app, string id, string name, string gesture, EditCommand command) =>
        registry.Register(new FolioCommand(id, name, Category, null,
            (_, ct) => RunAsync(app, command, ct),
            () => CanRun(app, command))
        { ScopedGesture = gesture, GestureScope = FolioCommand.EditingScope });
}
