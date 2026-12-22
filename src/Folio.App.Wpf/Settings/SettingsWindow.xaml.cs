using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Folio.ViewModels.Settings;

namespace Folio.App.Wpf.Settings;

/// <summary>
/// The settings window (ADR 0161, redesigned in ADR 0808): a thin view over <see cref="SettingsViewModel"/>. Changes apply
/// as they are made. Closing the window disposes the model.
/// <para>Keyboard: Ctrl+F (or Ctrl+E) goes to the search box; Esc clears a search or the Changed filter, and closes the
/// window when there is nothing to clear; Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+Page Down and Ctrl+Page Up change page; in the
/// page list the arrow keys move between pages. Below <see cref="SettingsLayout.NarrowWidth"/> effective pixels the page
/// list becomes a picker above the content (this is what 175% and 200% interface size give in a small window).</para>
/// </summary>
public partial class SettingsWindow : Window
{
    internal SettingsWindow(SettingsViewModel model)
    {
        Model = model;
        DataContext = model;
        InitializeComponent();
        Folio.App.Wpf.Display.InterfaceScaling.Attach(this, scaleSize: true); // ADR 0734
        SizeChanged += (_, _) => UpdateLayoutMode();
        Loaded += OnLoaded;
        Model.PropertyChanged += OnModelPropertyChanged;
    }

    internal SettingsViewModel Model { get; }

    /// <summary>True while the narrow layout (page picker above the content) is in use.</summary>
    internal bool IsNarrowLayout { get; private set; }

    /// <summary>The search box in use: the one in the page list, or the narrow layout's.</summary>
    internal TextBox ActiveSearchBox => IsNarrowLayout ? NarrowSearchBox : SearchBox;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        ModifierKeys modifiers = Keyboard.Modifiers;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (ShortcutEditor.HandleKey(e))
        {
            return; // recording a shortcut: no key does anything else (ADR 0866)
        }

        if (modifiers == ModifierKeys.Control && key is Key.F or Key.E)
        {
            FocusSearch();
            e.Handled = true;
        }
        else if (modifiers == ModifierKeys.None && key == Key.Escape && !IsDropDownOpen(e.OriginalSource))
        {
            if (!Model.ClearFilter())
            {
                Close();
            }

            e.Handled = true;
        }
        else if ((modifiers == ModifierKeys.Control && key is Key.Tab or Key.PageDown)
                 || (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.Tab)
                 || (modifiers == ModifierKeys.Control && key == Key.PageUp))
        {
            bool back = key == Key.PageUp || modifiers.HasFlag(ModifierKeys.Shift);
            Model.ShowAdjacentPage(back ? -1 : +1);
            e.Handled = true;
        }

        if (!e.Handled)
        {
            base.OnPreviewKeyDown(e);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        Model.PropertyChanged -= OnModelPropertyChanged;
        base.OnClosed(e);
        Model.CommitHistoryLimitsCommand.Execute(null); // a limit typed just before closing
        Model.Dispose();
    }

    /// <summary>Applies the wide or narrow layout for content <paramref name="effectiveWidth"/> DIPs wide (after the interface scale).</summary>
    internal void ApplyLayoutMode(double effectiveWidth)
    {
        bool narrow = SettingsLayout.IsNarrow(effectiveWidth);
        if (narrow == IsNarrowLayout)
        {
            return;
        }

        bool searchHadFocus = SearchBox.IsKeyboardFocusWithin || NarrowSearchBox.IsKeyboardFocusWithin;
        IsNarrowLayout = narrow;
        NavPane.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        NavColumn.Width = narrow ? new GridLength(0) : new GridLength(280);
        TopBar.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        SettingCard.SetIsNarrow(Root, narrow);
        if (searchHadFocus)
        {
            FocusSearch();
        }
    }

    private static bool IsDropDownOpen(object source) =>
        source is DependencyObject element && FindAncestor<ComboBox>(element) is { IsDropDownOpen: true };

    private static T? FindAncestor<T>(DependencyObject element)
        where T : DependencyObject
    {
        DependencyObject? current = element;
        while (current is not null and not T)
        {
            current = current is System.Windows.Media.Visual
                ? System.Windows.Media.VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return current as T;
    }

    private void UpdateLayoutMode() =>
        ApplyLayoutMode(SettingsLayout.EffectiveWidth(ActualWidth, Folio.App.Wpf.Display.InterfaceScaling.ScaleOf(this)));

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateLayoutMode();
        FocusSearch();
    }

    private void FocusSearch()
    {
        TextBox box = ActiveSearchBox;
        box.Focus();
        box.SelectAll();
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsViewModel.CurrentPage) or nameof(SettingsViewModel.IsFiltering))
        {
            ContentScroll.ScrollToTop();
        }
    }

    private void OnGoToPrivacyClick(object sender, RoutedEventArgs e) => Model.ShowPage("privacy");
}
