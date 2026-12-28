using Folio.Core.Bridge.Protocol;
using Folio.ViewModels.Shell;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Folio.App.Maui.Services;

/// <summary>
/// The Edit menu on Folio's own text boxes (ADR 0851, 0896): while the user types in one, Undo takes back what they typed there and not a
/// change of the document. Cut, Copy, Paste and Select All of the menu bar are the Mac's own and find the box by themselves. Main thread.
/// </summary>
internal sealed class MacTextInputEditing : ITextInputEditing, IDisposable
{
    private readonly NSObject[] _began;
    private WeakReference<UIView>? _last;

    public MacTextInputEditing() => _began =
    [
        UITextField.Notifications.ObserveTextDidBeginEditing((_, e) => Remember(e.Notification.Object)),
        UITextView.Notifications.ObserveTextDidBeginEditing((_, e) => Remember(e.Notification.Object)), // a box of several lines, as for a comment
    ];

    public bool HasFocusedTextInput => Current is not null;

    private UIView? Current => _last?.TryGetTarget(out UIView? box) == true && box.IsFirstResponder ? box : null;

    public bool CanExecute(EditCommand command) => Current is { } box && command switch
    {
        EditCommand.Undo => box.UndoManager?.CanUndo == true,
        EditCommand.Redo => box.UndoManager?.CanRedo == true,
        _ => box.CanPerform(ActionOf(command), null),
    };

    public void Execute(EditCommand command)
    {
        if (!CanExecute(command) || Current is not { } box) return;
        if (command == EditCommand.Undo) box.UndoManager!.Undo();
        else if (command == EditCommand.Redo) box.UndoManager!.Redo();
        else UIApplication.SharedApplication.SendAction(ActionOf(command), box, null, null);
    }

    public void Dispose()
    {
        foreach (NSObject observer in _began) observer.Dispose();
    }

    private void Remember(NSObject? box)
    {
        if (box is UIView view) _last = new WeakReference<UIView>(view);
    }

    private static Selector ActionOf(EditCommand command) => new(command switch
    {
        EditCommand.Undo => "undo:",
        EditCommand.Redo => "redo:",
        EditCommand.Cut => "cut:",
        EditCommand.Copy => "copy:",
        EditCommand.Paste => "paste:",
        EditCommand.SelectAll => "selectAll:",
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, null),
    });
}
