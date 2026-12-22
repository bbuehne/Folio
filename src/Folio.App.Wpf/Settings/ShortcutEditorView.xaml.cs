using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Folio.App.Wpf.Input;
using Folio.ViewModels.Settings;

namespace Folio.App.Wpf.Settings;

/// <summary>The Keyboard page's list and buttons (ADR 0866): a thin view over <see cref="ShortcutEditorViewModel"/> that turns key presses into gestures.</summary>
public partial class ShortcutEditorView : UserControl
{
    public ShortcutEditorView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is ShortcutEditorViewModel old)
            {
                old.PropertyChanged -= OnModelPropertyChanged;
            }

            if (e.NewValue is ShortcutEditorViewModel model)
            {
                model.PropertyChanged += OnModelPropertyChanged;
            }
        };
    }

    private ShortcutEditorViewModel? Model => DataContext as ShortcutEditorViewModel;

    /// <summary>
    /// The settings window's first look at a key press. True when it was taken: any key while recording (also Tab, Enter, Alt+F4 and the
    /// window's own keys), and Escape while a question is open.
    /// </summary>
    internal bool HandleKey(KeyEventArgs e)
    {
        if (Model is not { IsBusy: true } model)
        {
            return false;
        }

        Key key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            _ => e.Key,
        };
        if (!model.IsRecording)
        {
            if (key != Key.Escape)
            {
                return false;
            }

            model.CancelCommand.Execute(null);
            return e.Handled = true;
        }

        e.Handled = true;
        bool modifier = key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;
        if (!modifier && !e.IsRepeat) // a repeat can be the Enter that pressed Change
        {
            // Keyboard.Modifiers does not report the Windows key.
            ModifierKeys windows = e.KeyboardDevice.IsKeyDown(Key.LWin) || e.KeyboardDevice.IsKeyDown(Key.RWin) ? ModifierKeys.Windows : ModifierKeys.None;
            model.Record(KeyGestures.FromKey(key, e.KeyboardDevice.Modifiers | windows));
        }

        return true;
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ShortcutEditorViewModel.IsBusy))
        {
            return;
        }

        // The buttons swap when recording starts and ends. The keyboard goes with them, once the new ones are visible, and only if it
        // was in this view: a click elsewhere keeps what was clicked.
        bool busy = Model is { IsBusy: true };
        if (busy == CancelButton.IsKeyboardFocused || !IsKeyboardFocusWithin)
        {
            return;
        }

        Dispatcher.InvokeAsync(
            () =>
            {
                if (Model is { } model && model.IsBusy == busy)
                {
                    (busy ? CancelButton : ChangeButton).Focus();
                }
            },
            DispatcherPriority.Loaded);
    }

    private void OnCancelLostFocus(object sender, KeyboardFocusChangedEventArgs e) => Model?.StopRecording();

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.KeyboardDevice.Modifiers != ModifierKeys.None || Model is not { } model)
        {
            return;
        }

        ICommand? command = e.Key switch
        {
            Key.Enter => model.ChangeCommand,
            Key.Delete => model.RemoveCommand,
            _ => null,
        };
        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
            e.Handled = true;
        }
    }

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Model?.ChangeCommand is { } change && change.CanExecute(null))
        {
            change.Execute(null);
        }
    }

    /// <summary>At the end of the list the wheel scrolls the page, which a list inside a scrolling page otherwise stops.</summary>
    private void OnListMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (FindScrollViewer(CommandList) is not { } scroll || (e.Delta > 0 ? scroll.VerticalOffset > 0 : scroll.VerticalOffset < scroll.ScrollableHeight))
        {
            return;
        }

        e.Handled = true;
        RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = this });
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if ((child as ScrollViewer ?? FindScrollViewer(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
