using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// A toggle button for one view mode (ADR 0170). Its checked state is only ever set by its binding (the active tab's
/// view mode), never by the click itself: <see cref="OnToggle"/> runs <see cref="ModeCommand"/> and leaves
/// <see cref="ToggleButton.IsChecked"/> alone, so the one-way binding stays in charge. A stock
/// <see cref="ToggleButton"/> flips itself on click, which replaces a one-way binding's value locally and leaves the
/// button out of step with the mode (the command disabled, or the mode unchanged).
/// <para>
/// The command is run from <see cref="OnToggle"/> rather than through <see cref="ButtonBase.Command"/> because
/// UI Automation's Toggle pattern (screen readers, UI tests) calls <see cref="OnToggle"/> directly and never raises a
/// click; a mouse or keyboard click reaches <see cref="OnToggle"/> as well, so the command runs once either way.
/// The button is disabled while the command cannot run (a mode the format does not offer).
/// </para>
/// </summary>
public sealed class ModeToggleButton : ToggleButton
{
    private ICommand? _modeCommand;

    /// <summary>
    /// Takes the theme's <see cref="ToggleButton"/> style. An implicit style applies to its exact type only, so this
    /// subclass would otherwise get the classic (always light) look in the Fluent dark and high-contrast themes. The
    /// reference is dynamic: the style follows a theme change (ADR 0071).
    /// </summary>
    public ModeToggleButton() => SetResourceReference(StyleProperty, typeof(ToggleButton));

    /// <summary>The command that selects this mode.</summary>
    public ICommand? ModeCommand
    {
        get => _modeCommand;
        set
        {
            if (_modeCommand is not null)
            {
                _modeCommand.CanExecuteChanged -= OnCanExecuteChanged;
            }

            _modeCommand = value;
            if (_modeCommand is not null)
            {
                _modeCommand.CanExecuteChanged += OnCanExecuteChanged;
            }

            UpdateEnabled();
        }
    }

    protected override void OnToggle()
    {
        if (_modeCommand?.CanExecute(null) == true)
        {
            _modeCommand.Execute(null);
        }
    }

    private void OnCanExecuteChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.CheckAccess())
        {
            UpdateEnabled();
        }
        else
        {
            Dispatcher.BeginInvoke(UpdateEnabled);
        }
    }

    private void UpdateEnabled() => IsEnabled = _modeCommand?.CanExecute(null) ?? false;
}
