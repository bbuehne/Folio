using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// Keeps the keyboard in a list whose focused row goes away in an update (ADR 0861). WPF gives the focus of a removed row to the
/// window, so the arrow keys would stop working in the middle of a list an agent's writes update. The focus goes to the row the
/// view model selected in its place, or to the empty list. It only ever replaces a focus this list had on the removed row: a user
/// who works elsewhere keeps the keyboard there.
/// </summary>
internal sealed class ListFocusKeeper
{
    private readonly ListBox _list;
    private ListBoxItem? _row;
    private bool _pending;

    public ListFocusKeeper(ListBox list)
    {
        _list = list;
        list.AddHandler(Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnGotFocus), handledEventsToo: true);
        ((INotifyCollectionChanged)list.Items).CollectionChanged += OnItemsChanged;
    }

    /// <summary>The element with the keyboard focus. Tests replace it: their windows never take the focus.</summary>
    internal Func<IInputElement?> FocusedElement { get; init; } = () => Keyboard.FocusedElement;

    /// <summary>Gives a row, or the empty list, the keyboard focus. Tests replace it.</summary>
    internal Action<UIElement> Focus { get; init; } = element => element.Focus();

    private void OnGotFocus(object sender, KeyboardFocusChangedEventArgs e) => _row = e.OriginalSource as ListBoxItem;

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // After the whole update and the layout that follows it, but before the input that would find the focus gone.
        if (!_pending && e.Action != NotifyCollectionChangedAction.Add && _row is not null && ReferenceEquals(FocusedElement(), _row))
        {
            _pending = true;
            _list.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Restore);
        }
    }

    private void Restore()
    {
        _pending = false;
        if (_row is null || !ReferenceEquals(FocusedElement(), _row) || !_list.IsVisible
            || (_list.ItemContainerGenerator.IndexFromContainer(_row) >= 0 && _list.IsAncestorOf(_row)))
        {
            return; // the focus is elsewhere, or the row is still there
        }

        UIElement target = _list;
        if (_list.SelectedItem is { } selected)
        {
            _list.ScrollIntoView(selected);
            _list.UpdateLayout();
            target = _list.ItemContainerGenerator.ContainerFromItem(selected) as ListBoxItem ?? target;
        }

        Focus(target);
    }
}
