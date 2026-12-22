using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Folio.App.Wpf.Controls;
using Folio.App.Wpf.Input;
using Folio.ViewModels.Commands;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf;

/// <summary>
/// Everything in this window that depends on the keyboard shortcuts (ADR 0866): its key bindings, the keys shown in menus and
/// tooltips, and the keys taken from the editor pages. Built once and again whenever the registry says the shortcuts changed.
/// </summary>
public partial class MainWindow
{
    private readonly List<(MenuItem Item, FolioCommand Command)> _shortcutMenuItems = [];
    private readonly List<(ButtonBase Button, FolioCommand Command)> _shortcutButtons = [];
    private IReadOnlyList<KeyBinding> _shortcutBindings = [];

    private void WireShortcuts()
    {
        UpdateShortcuts();
        Model.App.Commands.ShortcutsChanged += OnShortcutsChanged;
    }

    private void UnwireShortcuts() => Model.App.Commands.ShortcutsChanged -= OnShortcutsChanged;

    private void OnShortcutsChanged(object? sender, EventArgs e)
    {
        UpdateShortcuts();
        ConfigureEditorKeyboard();
    }

    private void UpdateShortcuts()
    {
        foreach (KeyBinding old in _shortcutBindings)
        {
            InputBindings.Remove(old); // only the ones made here: the window has others of its own
        }

        _shortcutBindings = KeyGestures.CreateKeyBindings(
            Model.App.Commands.Commands,
            c => _log.LogWarning("Shortcut {Gesture} of {Command} cannot be a WPF key binding", c.Shortcut, c.Id));
        foreach (KeyBinding binding in _shortcutBindings)
        {
            InputBindings.Add(binding);
        }

        foreach ((MenuItem item, FolioCommand command) in _shortcutMenuItems)
        {
            // A shortcut the editor page takes itself (F8, ADR 0834), or the editor, the views and every text box take themselves
            // (Ctrl+Z, Ctrl+C and the rest, ADR 0851), is shown, never bound: the shell must not also act on it.
            string? shown = command.Shortcut
                ?? (command.GestureScope is FolioCommand.DocumentScope or FolioCommand.EditingScope ? command.ScopedGesture : null);
            item.InputGestureText = shown is null ? string.Empty : Gesture.ToDisplayText(shown);
            // Screen readers announce the shortcut from the UIA AcceleratorKey property.
            AutomationProperties.SetAcceleratorKey(item, shown ?? string.Empty);
        }

        foreach ((ButtonBase button, FolioCommand command) in _shortcutButtons)
        {
            ToolbarButtonWiring.ShowShortcut(button, command);
        }

        // Texts elsewhere in the window (templates, panels, the find bars of the isolated views) take these with DynamicResource.
        Resources["CloseTabToolTip"] = ToolbarButtonWiring.ToolTipText("Close tab", CommandOf(CommandIds.FileClose), "middle click");
        Resources["ResetZoomToolTip"] = ToolbarButtonWiring.ToolTipText("Reset zoom", CommandOf(CommandIds.ViewZoomReset));
        Resources["ShowReplaceToolTip"] = ToolbarButtonWiring.ToolTipText("Show Replace", CommandOf(CommandIds.SearchReplaceInFiles));
        Resources["FindPreviousToolTip"] = ToolbarButtonWiring.ToolTipText("Previous match", CommandOf(CommandIds.SearchFindPrevious), "Shift+Enter");
        Resources["FindNextToolTip"] = ToolbarButtonWiring.ToolTipText("Next match", CommandOf(CommandIds.SearchFindNext), "Enter");
        Resources["EmptyWindowHint"] = string.Join("     ",
            Hint("New file", CommandIds.FileNew, "File > New"),
            Hint("Open file", CommandIds.FileOpen, "File > Open"),
            "Open folder: File > Open Folder");

        string Hint(string text, string id, string menu) =>
            $"{text}: {(CommandOf(id).Shortcut is { } shortcut ? Gesture.ToDisplayText(shortcut) : menu)}";
    }

    private FolioCommand CommandOf(string id) =>
        Model.App.Commands.TryGet(id, out FolioCommand? command) ? command! : throw new InvalidOperationException($"Unknown command '{id}'.");

    /// <summary>The editors' share: the menu keys that a shortcut took over, and F6 (ADR 0136, 0821).</summary>
    private void ConfigureEditorKeyboard() =>
        _editorHost?.Keyboard.Configure(
            MainMenu,
            Model.App.Commands.Commands.Select(c => c.Shortcut).OfType<string>(),
            WebHost.ShellKeyMap.PaneCommandsOf(Model.App.Commands.Commands.Select(c => (c.Id, c.Shortcut))));
}
