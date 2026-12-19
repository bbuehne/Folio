using Folio.ViewModels.Inbox;

namespace Folio.ViewModels;

/// <summary>A window's Inbox panel should put the keyboard on <see cref="Item"/> (a toast click, folio-ltg.10). Kept outside the
/// Inbox namespace, whose structural trust tests allow no events other than property changes there.</summary>
public sealed class InboxItemFocusRequestedEventArgs(InboxItemViewModel item) : EventArgs
{
    /// <summary>The item the person clicked the toast of.</summary>
    public InboxItemViewModel Item { get; } = item ?? throw new ArgumentNullException(nameof(item));
}
