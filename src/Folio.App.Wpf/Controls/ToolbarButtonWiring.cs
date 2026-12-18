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
        button.ToolTip = command.DefaultGesture is { } gesture ? $"{command.DisplayName} ({gesture})" : command.DisplayName;
        if (command.DefaultGesture is { } accelerator)
        {
            AutomationProperties.SetAcceleratorKey(button, accelerator);
        }
    }
}
