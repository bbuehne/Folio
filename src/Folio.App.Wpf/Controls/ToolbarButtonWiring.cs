using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using Folio.ViewModels.Commands;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// Binds a toolbar button to a registry command the way the shell does for every button whose Tag is a command id: the command,
/// the automation id ("Toolbar_" + id), the accessible name (the command's name), the accelerator key and a tooltip naming the
/// gesture. A <see cref="ModeToggleButton"/> runs its command from its toggle, not through <see cref="ButtonBase.Command"/>
/// (UI Automation's Toggle pattern never raises a click).
/// </summary>
internal static class ToolbarButtonWiring
{
    public static void Apply(ButtonBase button, FolioCommand command)
    {
        if (button is ModeToggleButton mode)
        {
            mode.ModeCommand = command;
        }
        else
        {
            button.Command = command;
        }

        AutomationProperties.SetAutomationId(button, "Toolbar_" + command.Id);
        AutomationProperties.SetName(button, command.DisplayName);
        ShowShortcut(button, command);
    }

    /// <summary>Names the command's current shortcut in the tooltip and to UI Automation; again after every change of the shortcuts (ADR 0866).</summary>
    public static void ShowShortcut(ButtonBase button, FolioCommand command)
    {
        button.ToolTip = ToolTipText(command.DisplayName, command);
        AutomationProperties.SetAcceleratorKey(button, command.Shortcut ?? string.Empty);
    }

    /// <summary>"Close tab (Ctrl+W, middle click)": the text, then the command's shortcut if it has one, then other ways to do the same.</summary>
    public static string ToolTipText(string text, FolioCommand command, params string[] others)
    {
        string[] keys = [.. command.Shortcut is { } shortcut ? [Gesture.ToDisplayText(shortcut)] : Array.Empty<string>(), .. others];
        return keys.Length == 0 ? text : $"{text} ({string.Join(", ", keys)})";
    }
}
