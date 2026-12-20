using Folio.Core.Bridge.Protocol;

namespace Folio.ViewModels.Shell;

/// <summary>
/// The shell's text boxes for the Edit menu (folio-tdo, ADR 0851). When the keyboard of the window in front is in one of the
/// shell's own text inputs (the palette, a find bar, the Settings page, the Find in Files boxes), Undo, Redo, Cut, Copy, Paste and
/// Select All are that text box's, as in any Windows program; otherwise they go to the active document. WPF implements it with
/// <c>ApplicationCommands</c> on the focused <c>TextBoxBase</c> or <c>PasswordBox</c>; a macOS shell sends the same commands
/// down the responder chain.
/// </summary>
public interface ITextInputEditing
{
    /// <summary>True when the keyboard (the logical focus of the window in front) is in a text input. UI thread.</summary>
    bool HasFocusedTextInput { get; }

    /// <summary>Whether the focused text input can run <paramref name="command"/> now; false without one. UI thread.</summary>
    bool CanExecute(EditCommand command);

    /// <summary>Runs <paramref name="command"/> on the focused text input; does nothing without one. UI thread.</summary>
    void Execute(EditCommand command);
}

/// <summary>No text inputs (tests, a shell that has none): the Edit menu always goes to the active document.</summary>
public sealed class NoTextInputEditing : ITextInputEditing
{
    public static NoTextInputEditing Instance { get; } = new();

    private NoTextInputEditing()
    {
    }

    public bool HasFocusedTextInput => false;

    public bool CanExecute(EditCommand command) => false;

    public void Execute(EditCommand command)
    {
    }
}
