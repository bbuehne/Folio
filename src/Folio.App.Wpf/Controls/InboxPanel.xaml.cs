using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Folio.ViewModels.Inbox;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The Inbox panel of a window (folio-ltg.9, ADR 0844): a thin view over the app's <see cref="InboxViewModel"/>. Ctrl+Enter in an
/// answer box sends that item's answer; Escape closes the panel (a typed draft stays in the model). Nothing here activates a window
/// or opens a path: session text sits in read-only text boxes. A web address in an item is also a link of its own, and an address or
/// a snippet has a Copy button (folio-zsd); an address opens only from the person's click or Enter.
/// </summary>
public partial class InboxPanel : UserControl
{
    /// <summary>Theme brushes the panel uses beyond the window's own (checked at startup, see <see cref="App.ReportMissingThemeResources"/>).</summary>
    internal static readonly string[] ThemeResourceKeys =
    [
        "DividerStrokeColorDefaultBrush",
        "TextFillColorTertiaryBrush",
        "AccentFillColorDefaultBrush",
        "TextOnAccentFillColorPrimaryBrush",
        "SolidBackgroundFillColorBaseBrush",
        "SolidBackgroundFillColorSecondaryBrush",
        "AccentTextFillColorPrimaryBrush",
        "SubtleFillColorSecondaryBrush",
        "FocusStrokeColorOuterBrush",
    ];

    public InboxPanel()
    {
        InitializeComponent();
        CloseButton.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>The user closed the panel (its Close button or Escape); the window closes it.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>
    /// The keyboard goes to the first answer box that can be typed in, else the Close button. False while hidden (Focus Next Region,
    /// ADR 0821).
    /// </summary>
    internal bool FocusPanel()
    {
        if (!IsVisible)
        {
            return false;
        }

        UpdateLayout();
        TextBox? answer = Descendants(SessionList).OfType<TextBox>().FirstOrDefault(t => t.Name == "AnswerBox" && t.IsEnabled && t.IsVisible);
        return answer?.Focus() ?? CloseButton.Focus();
    }

    /// <summary>
    /// Puts the keyboard in <paramref name="item"/>'s answer box and scrolls it into view (a toast click, folio-ltg.10); when the item
    /// is not shown or cannot be answered any more, its first focusable part, else the panel's first answer box.
    /// </summary>
    internal bool FocusItem(Folio.ViewModels.Inbox.InboxItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!IsVisible)
        {
            return false;
        }

        UpdateLayout();
        FrameworkElement? part = Descendants(SessionList).OfType<TextBox>()
            .FirstOrDefault(t => t.Name == "AnswerBox" && ReferenceEquals(t.DataContext, item) && t.IsEnabled && t.IsVisible);
        part ??= Descendants(SessionList).OfType<FrameworkElement>()
            .FirstOrDefault(e => ReferenceEquals(e.DataContext, item) && e.Focusable && e.IsEnabled && e.IsVisible);
        if (part is null)
        {
            return FocusPanel();
        }

        part.BringIntoView();
        return part.Focus() || FocusPanel();
    }

    /// <summary>The panel is a named Pane in UI Automation (screen readers, UI tests), like the window's other regions.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new PanePeer(this);

    private sealed class PanePeer(InboxPanel owner) : UserControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(InboxPanel);
    }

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
        else if (e.Key is Key.Enter or Key.Return && Keyboard.Modifiers == ModifierKeys.Control
            && e.OriginalSource is TextBox { Name: "AnswerBox", DataContext: InboxItemViewModel item })
        {
            if (item.SendAnswerCommand.CanExecute(null))
            {
                item.SendAnswerCommand.Execute(null);
            }

            e.Handled = true; // Ctrl+Enter belongs to the answer box even when nothing can be sent yet
        }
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
