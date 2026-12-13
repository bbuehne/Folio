using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Folio.ViewModels.TabColors;

namespace Folio.App.Wpf.TabColors;

/// <summary>
/// The Tab Color dialog (folio-7s4, ADR 0823): a thin view over <see cref="TabColorDialogViewModel"/>. Left and Right move along the
/// path levels or the swatches (whichever has the focus; Left from the first shown level opens the "…"); holding Alt shows color set
/// 2 while it is held; Enter applies and closes, Escape closes. The dialog's buttons carry no access keys, so Alt is free for the
/// set peek (ADR 0823).
/// </summary>
public partial class TabColorDialog : Window
{
    internal TabColorDialog(TabColorDialogViewModel model)
    {
        Model = model ?? throw new ArgumentNullException(nameof(model));
        DataContext = model;
        InitializeComponent();
        Folio.App.Wpf.Display.InterfaceScaling.Attach(this, scaleSize: true); // ADR 0734
        model.PropertyChanged += OnModelPropertyChanged;
        UpdateSetCaption();
        Activated += OnFirstActivated;
    }

    internal TabColorDialogViewModel Model { get; }

    private void OnFirstActivated(object? sender, EventArgs e)
    {
        Activated -= OnFirstActivated;
        FocusSelected();
    }

    protected override void OnClosed(EventArgs e)
    {
        Model.PropertyChanged -= OnModelPropertyChanged;
        base.OnClosed(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.System && e.SystemKey is Key.LeftAlt or Key.RightAlt)
        {
            Model.BeginPeek();
            e.Handled = true; // keep Alt from opening the window's system menu on release
            return;
        }

        if (e.Key is not (Key.Left or Key.Right))
        {
            return;
        }

        int delta = e.Key == Key.Left ? -1 : 1;
        if (IsWithin(Breadcrumb))
        {
            Model.MoveSegment(delta);
            e.Handled = true;
            FocusSelected(segment: true);
        }
        else if (IsWithin(SwatchList))
        {
            Model.MoveSwatch(delta);
            e.Handled = true;
            FocusSelected(segment: false);
        }
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        base.OnPreviewKeyUp(e);
        if (e.Key == Key.System && e.SystemKey is Key.LeftAlt or Key.RightAlt)
        {
            Model.EndPeek();
            e.Handled = true;
        }
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        Model.EndPeek(); // Alt released in another window
    }

    private bool IsWithin(DependencyObject panel) =>
        Keyboard.FocusedElement is DependencyObject focused && (ReferenceEquals(focused, panel) || IsDescendant(panel, focused));

    private static bool IsDescendant(DependencyObject ancestor, DependencyObject node)
    {
        for (DependencyObject? current = node; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    // Checked, not Click: a mouse click, the keyboard and UI Automation's SelectionItem.Select all check the radio button. The view
    // model checking it (through the binding) comes back here too; the guard makes that a no-op.
    private void OnSegmentChecked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TabColorSegmentViewModel segment } && !ReferenceEquals(Model.SelectedSegment, segment))
        {
            Model.SelectSegment(segment);
        }
    }

    private void OnSwatchChecked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: TabColorSwatchViewModel swatch } && !ReferenceEquals(Model.SelectedSwatch, swatch))
        {
            Model.SelectSwatch(swatch);
        }
    }

    private void OnExpandClick(object sender, RoutedEventArgs e)
    {
        Model.Expand();
        FocusSelected(segment: true);
    }

    private void OnToggleSetClick(object sender, RoutedEventArgs e) => Model.ToggleSet();

    private void OnApplyClick(object sender, RoutedEventArgs e)
    {
        Model.Apply();
        Close();
    }

    // IsCancel closes only a window shown with ShowDialog; this dialog is modeless, so Cancel (and Escape, which IsCancel
    // maps to this button) must close it here (owner report on 0.9.3, folio-7s4 follow-up).
    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabColorDialogViewModel.ActiveSet))
        {
            UpdateSetCaption();
        }
    }

    private void UpdateSetCaption()
    {
        SetCaption.Text = Model.ActiveSet == 1
            ? "Color set 1. Hold Alt or use 1 | 2 for set 2."
            : "Color set 2. Release Alt or use 1 | 2 for set 1.";
        SetOneText.FontWeight = Model.ActiveSet == 1 ? FontWeights.Bold : FontWeights.Normal;
        SetTwoText.FontWeight = Model.ActiveSet == 2 ? FontWeights.Bold : FontWeights.Normal;
    }

    /// <summary>
    /// Moves the keyboard focus to the selected level (or swatch), so a screen reader reads its name. Only in the active window: focusing
    /// an element of an inactive one could activate it, and automation and the no-activate mode must never take the keyboard (ADR 0114).
    /// </summary>
    private void FocusSelected(bool segment = true)
    {
        if (!IsActive)
        {
            return;
        }

        Dispatcher.BeginInvoke(() =>
        {
            ItemsControl list = segment && Model.HasPath ? SegmentList : SwatchList;
            object? item = segment && Model.HasPath ? Model.SelectedSegment : Model.SelectedSwatch;
            if (item is not null && list.ItemContainerGenerator.ContainerFromItem(item) is DependencyObject container)
            {
                FindRadio(container)?.Focus();
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static RadioButton? FindRadio(DependencyObject node)
    {
        if (node is RadioButton radio)
        {
            return radio;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            if (FindRadio(VisualTreeHelper.GetChild(node, i)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
