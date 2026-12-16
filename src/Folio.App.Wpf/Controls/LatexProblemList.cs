using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The error panel's list (folio-7kw.4, ADR 0203): a <see cref="ListBox"/> whose rows also expose the UI Automation Invoke pattern,
/// so assistive technology's default action (and UI tests, which send no keystrokes, ADR 0072) can open a problem as Enter does.
/// </summary>
public sealed class LatexProblemList : ListBox
{
    /// <summary>Opens the given item (the panel sets it): what Enter, a click and Invoke do.</summary>
    internal Func<object, bool>? Open { get; set; }

    protected override AutomationPeer OnCreateAutomationPeer() => new ListPeer(this);

    private sealed class ListPeer(LatexProblemList owner) : ListBoxAutomationPeer(owner)
    {
        protected override ItemAutomationPeer CreateItemAutomationPeer(object item) => new ItemPeer(item, this, owner);
    }

    private sealed class ItemPeer(object item, SelectorAutomationPeer list, LatexProblemList owner) : ListBoxItemAutomationPeer(item, list), IInvokeProvider
    {
        public override object? GetPattern(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

        public void Invoke()
        {
            if (!IsEnabled())
            {
                throw new ElementNotEnabledException();
            }

            owner.SelectedItem = Item;
            owner.Open?.Invoke(Item);
        }
    }
}
