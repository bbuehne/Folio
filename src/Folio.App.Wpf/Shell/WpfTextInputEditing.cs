using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Folio.Core.Bridge.Protocol;
using Folio.ViewModels.Shell;

namespace Folio.App.Wpf.Shell;

/// <summary>
/// The Edit menu on the shell's own text boxes (folio-tdo, ADR 0851): the palette, the find bars, the Settings page, Find in Files and
/// any dialog's text field. Ctrl+Z, Ctrl+C and the rest keep working in them as WPF's own <c>TextBoxBase</c> bindings, untouched;
/// this only sends a menu click or a palette entry to the text box the keyboard was in, as <see cref="ApplicationCommands"/>.
/// <para>
/// The text box is tracked from its own focus events, not read from the logical focus at click time: when the keyboard moves into a
/// web view (a child window of another thread), WPF keeps the text box as the window's logical focus, and the command would land in
/// the wrong place. The tracked box is kept while focus is in a menu (a click on Edit) and dropped when focus goes anywhere else.
/// </para>
/// </summary>
internal sealed class WpfTextInputEditing : ITextInputEditing
{
    private static bool s_registered;
    private static WeakReference<Control>? s_current;

    /// <summary>Starts tracking (once per process, UI thread). Every <see cref="WpfTextInputEditing"/> reads the same tracked box.</summary>
    public WpfTextInputEditing()
    {
        if (s_registered)
        {
            return;
        }

        s_registered = true;
        foreach (Type type in new[] { typeof(TextBoxBase), typeof(PasswordBox) })
        {
            EventManager.RegisterClassHandler(type, UIElement.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnGotFocus), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, UIElement.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnLostFocus), handledEventsToo: true);
        }
    }

    public bool HasFocusedTextInput => Current() is not null;

    public bool CanExecute(EditCommand command) => Current() is { } target && CanExecute(target, command);

    public void Execute(EditCommand command)
    {
        if (Current() is { } target)
        {
            Execute(target, command);
        }
    }

    /// <summary>The WPF command for <paramref name="command"/>.</summary>
    internal static RoutedUICommand RoutedCommandFor(EditCommand command) => command switch
    {
        EditCommand.Undo => ApplicationCommands.Undo,
        EditCommand.Redo => ApplicationCommands.Redo,
        EditCommand.Cut => ApplicationCommands.Cut,
        EditCommand.Copy => ApplicationCommands.Copy,
        EditCommand.Paste => ApplicationCommands.Paste,
        EditCommand.SelectAll => ApplicationCommands.SelectAll,
        _ => throw new ArgumentOutOfRangeException(nameof(command), command, null),
    };

    /// <summary>Whether the text input can run <paramref name="command"/> (its own <c>CanExecute</c>: no Cut in a read-only box, no Undo with nothing to undo).</summary>
    internal static bool CanExecute(IInputElement target, EditCommand command) => RoutedCommandFor(command).CanExecute(null, target);

    /// <summary>Runs <paramref name="command"/> on the text input when it can.</summary>
    internal static void Execute(IInputElement target, EditCommand command)
    {
        RoutedUICommand routed = RoutedCommandFor(command);
        if (routed.CanExecute(null, target))
        {
            routed.Execute(null, target);
        }
    }

    /// <summary>
    /// The text box tracked after focus moved from <paramref name="current"/> to <paramref name="newFocus"/>: a text input itself, the
    /// same box while focus is in a menu (the Edit menu was opened), else none (a web view, the folder tree, a button).
    /// </summary>
    internal static Control? Track(Control? current, IInputElement? newFocus) => newFocus switch
    {
        TextBoxBase or PasswordBox => (Control)newFocus,
        MenuItem or MenuBase => current,
        _ => null,
    };

    private static void OnGotFocus(object sender, KeyboardFocusChangedEventArgs e) => Note(e.NewFocus);

    private static void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e) => Note(e.NewFocus);

    private static void Note(IInputElement? newFocus)
    {
        Control? current = s_current is { } weak && weak.TryGetTarget(out Control? box) ? box : null;
        Control? next = Track(current, newFocus);
        s_current = next is null ? null : new WeakReference<Control>(next);
    }

    /// <summary>The tracked box while it is still shown and enabled in a window.</summary>
    private static Control? Current() =>
        s_current is { } weak && weak.TryGetTarget(out Control? box) && box.IsVisible && box.IsEnabled && PresentationSource.FromVisual(box) is not null
            ? box
            : null;
}
