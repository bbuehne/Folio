using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Folio.ViewModels.Comments;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The Comments panel of a window (ADR 0869, third addendum): a thin view over the active tab's <see cref="CommentsPanelViewModel"/>.
/// Ctrl+Enter in a box saves; Escape closes the panel (what is being written stays in the model); Up and Down go from comment to
/// comment. A refresh keeps the keyboard, the caret and the scroll position where they are. Nothing here activates a window, and the
/// keyboard comes into the panel only when the person asked for it.
/// </summary>
public partial class CommentsPanel : UserControl
{
    /// <summary>Theme brushes the panel uses beyond the window's own (checked at startup, see <see cref="App.ReportMissingThemeResources"/>).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "AccentFillColorDefaultBrush",
        "DividerStrokeColorDefaultBrush",
        "FocusStrokeColorOuterBrush",
        "SolidBackgroundFillColorBaseBrush",
        "SolidBackgroundFillColorSecondaryBrush",
        "SystemFillColorCautionBackgroundBrush",
        "SystemFillColorCautionBrush",
        "SystemFillColorCriticalBrush",
        "TextFillColorSecondaryBrush",
    ];

    private CommentsPanelViewModel? _model;
    private KeyboardPlace? _place;

    public CommentsPanel()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        PreviewKeyDown += OnPreviewKeyDown;
        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>What has the keyboard, and how it is given to an element: replaced in tests, which never take it from the person.</summary>
    internal Func<IInputElement?> FocusedElement { get; init; } = () => Keyboard.FocusedElement;

    internal Func<UIElement, bool> GiveFocus { get; init; } = element => element.Focus();

    private bool HasKeyboard => IsInside(this, FocusedElement() as DependencyObject);

    /// <summary>
    /// Nothing useful has the keyboard: what had it is gone (WPF still names a removed element until it looks again), or the window
    /// itself was left with it.
    /// </summary>
    private bool KeyboardIsNowhere =>
        FocusedElement() is var focused && (focused is null or Window || (focused is Visual visual && PresentationSource.FromVisual(visual) is null));

    /// <summary>The user closed the panel (its Close button or Escape); the window closes it.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>The keyboard goes to the first comment, else the Close button. False while hidden (Focus Next Region, ADR 0821).</summary>
    internal bool FocusPanel()
    {
        if (!IsVisible)
        {
            return false;
        }

        UpdateLayout();
        if (DraftBox.IsVisible)
        {
            return GiveFocus(DraftBox);
        }

        return Rows().FirstOrDefault() is { } first ? FocusRow(first) : GiveFocus(CloseButton);
    }

    /// <summary>Lets go of the model (the window is closing).</summary>
    internal void Detach() => Follow(null);

    /// <summary>The panel is a named Pane in UI Automation (screen readers, UI tests), like the window's other regions.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PanePeer(this);

    private sealed class PanePeer(CommentsPanel owner) : UserControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(CommentsPanel);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Follow(e.NewValue as CommentsPanelViewModel);
        Scroller.ScrollToTop(); // another document's comments
    }

    private void Follow(CommentsPanelViewModel? model)
    {
        if (_model is not null)
        {
            _model.FocusRequested -= OnFocusRequested;
            _model.Refreshing -= OnRefreshing;
            _model.Refreshed -= OnRefreshed;
        }

        _model = model;
        _place = null;
        if (model is not null)
        {
            model.FocusRequested += OnFocusRequested;
            model.Refreshing += OnRefreshing;
            model.Refreshed += OnRefreshed;
        }
    }

    // ---- focus the model asks for ------------------------------------------------------------------------------------

    private void OnFocusRequested(object? sender, CommentFocusEventArgs e)
    {
        // After an action in the panel the keyboard follows only if it is still here, or nowhere because the row it was on is gone.
        if (!e.Enters && !HasKeyboard && !KeyboardIsNowhere)
        {
            return;
        }

        // After the panel became visible and the rows were made.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (ReferenceEquals(sender, _model))
            {
                FocusTarget(e);
            }
        });
    }

    internal bool FocusTarget(CommentFocusEventArgs e)
    {
        if (!IsVisible)
        {
            return false;
        }

        UpdateLayout();
        switch (e.Target)
        {
            case CommentFocusTarget.Draft when DraftBox.IsVisible:
                return GiveFocus(DraftBox);
            case CommentFocusTarget.Reply when Named<TextBox>(e.Item, "ReplyBox") is { } box:
                box.BringIntoView();
                return GiveFocus(box);
            case CommentFocusTarget.Comment or CommentFocusTarget.Reply when RowOf(e.Item) is { } row:
                return FocusRow(row);
            default:
                return FocusPanel();
        }
    }

    private bool FocusRow(Region row)
    {
        row.BringIntoView();
        return GiveFocus(row);
    }

    // ---- a refresh keeps the place -----------------------------------------------------------------------------------

    /// <summary>Where the keyboard is: the element (by comment and name, since a moved row is made again), and the caret in a box.</summary>
    private sealed record KeyboardPlace(CommentItemViewModel? Item, string? Name, string? AutomationId, int SelectionStart, int SelectionLength, double Scroll);

    private void OnRefreshing(object? sender, EventArgs e)
    {
        _place = null;
        if (HasKeyboard && FocusedElement() is FrameworkElement focused)
        {
            var box = focused as TextBox;
            _place = new KeyboardPlace(
                focused.DataContext as CommentItemViewModel, focused.Name, System.Windows.Automation.AutomationProperties.GetAutomationId(focused),
                box?.SelectionStart ?? 0, box?.SelectionLength ?? 0, Scroller.VerticalOffset);
        }
    }

    private void OnRefreshed(object? sender, EventArgs e)
    {
        if (_place is not { } place)
        {
            return;
        }

        _place = null;
        UpdateLayout();
        if (place.Item is null)
        {
            return; // the new comment's box or the Close button: not in the lists, so it was not touched
        }

        if (RowOf(place.Item) is not { } row)
        {
            // The comment is gone. An action of the person says next where to go; when it was somebody else, the panel keeps the keyboard.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (IsVisible && KeyboardIsNowhere)
                {
                    FocusPanel();
                }
            });
            return;
        }

        if (IsInside(row, FocusedElement() as DependencyObject))
        {
            return;
        }

        FrameworkElement target = Descendants(row).OfType<FrameworkElement>()
            .Prepend(row)
            .FirstOrDefault(d => d.Focusable && d.IsVisible && d.IsEnabled && d.Name == place.Name
                && System.Windows.Automation.AutomationProperties.GetAutomationId(d) == place.AutomationId) ?? row;
        GiveFocus(target);
        if (target is TextBox box)
        {
            box.Select(Math.Min(place.SelectionStart, box.Text.Length), Math.Min(place.SelectionLength, Math.Max(0, box.Text.Length - place.SelectionStart)));
        }

        Scroller.ScrollToVerticalOffset(place.Scroll);
    }

    // ---- keys --------------------------------------------------------------------------------------------------------

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled)
        {
            return;
        }

        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
        }
        else if (e.Key is Key.Enter && Keyboard.Modifiers == ModifierKeys.Control && e.OriginalSource is TextBox { IsReadOnly: false } box)
        {
            Save(box);
            e.Handled = true; // Ctrl+Enter belongs to the box even when there is nothing to save yet
        }
        else if (e.Key is Key.Up or Key.Down && Keyboard.Modifiers == ModifierKeys.None && e.OriginalSource is Region { Name: "CommentRow" } row)
        {
            Region[] rows = [.. Rows()];
            int to = Array.IndexOf(rows, row) + (e.Key == Key.Down ? 1 : -1);
            if (to >= 0 && to < rows.Length)
            {
                FocusRow(rows[to]);
            }

            e.Handled = true;
        }
    }

    internal void Save(TextBox box)
    {
        ICommand? command = ReferenceEquals(box, DraftBox) ? _model?.SaveDraftCommand : (box.DataContext as CommentItemViewModel)?.SendReplyCommand;
        if (command?.CanExecute(null) == true)
        {
            command.Execute(null);
        }
    }

    // ---- the rows ----------------------------------------------------------------------------------------------------

    /// <summary>The rows that are shown, in drawn order.</summary>
    private IEnumerable<Region> Rows() => Descendants(Scroller).OfType<Region>().Where(r => r.Name == "CommentRow" && r.IsVisible);

    private Region? RowOf(CommentItemViewModel? item) => item is null ? null : Rows().FirstOrDefault(r => ReferenceEquals(r.DataContext, item));

    private T? Named<T>(CommentItemViewModel? item, string name)
        where T : FrameworkElement =>
        RowOf(item) is { } row ? Descendants(row).OfType<T>().FirstOrDefault(e => e.Name == name && e.IsVisible) : null;

    private static bool IsInside(DependencyObject root, DependencyObject? element)
    {
        for (; element is not null; element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element))
        {
            if (ReferenceEquals(element, root))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (DependencyObject below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}
