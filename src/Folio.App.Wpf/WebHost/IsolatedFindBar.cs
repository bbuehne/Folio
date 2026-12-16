using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace Folio.App.Wpf.WebHost;

/// <summary>
/// The WPF find bar above an isolated view (folio-6ov, ADR 0824): the HTML view's and the LaTeX PDF view's (folio-7kw.4, ADR 0203).
/// Bound to an <see cref="Folio.ViewModels.Search.HtmlFindViewModel"/> at the binding path <c>Find</c> of the view's data context:
/// text box, "3 of 12" (a polite live region), Match case, Whole word, Previous, Next, Close. The view handles the bar's keys.
/// </summary>
internal static class IsolatedFindBar
{
    /// <param name="idPrefix">Automation id prefix (<c>Html</c>, <c>Pdf</c>): ids are <c>&lt;prefix&gt;FindInput</c>, <c>&lt;prefix&gt;FindCount</c>...</param>
    /// <param name="barName">The bar's accessible name.</param>
    /// <param name="inputHelp">The text box's help text.</param>
    /// <param name="input">The bar's text box.</param>
    public static Border Build(string idPrefix, string barName, string inputHelp, out TextBox input)
    {
        input = new TextBox { Width = 240, Margin = new Thickness(8, 4, 6, 4), VerticalContentAlignment = VerticalAlignment.Center };
        input.SetBinding(TextBox.TextProperty, new Binding("Find.Query") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        AutomationProperties.SetAutomationId(input, idPrefix + "FindInput");
        AutomationProperties.SetName(input, "Find");
        AutomationProperties.SetHelpText(input, inputHelp);

        var count = new TextBlock { MinWidth = 72, Margin = new Thickness(2, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        count.SetBinding(TextBlock.TextProperty, new Binding("Find.StatusText") { NotifyOnTargetUpdated = true });
        count.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        AutomationProperties.SetAutomationId(count, idPrefix + "FindCount");
        // Its UIA name is its text ("3 of 12"), so a screen reader hears the count change without leaving the text box.
        AutomationProperties.SetLiveSetting(count, AutomationLiveSetting.Polite);
        count.TargetUpdated += (_, _) => AutomationPeerFor(count)?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged);

        ToggleButton matchCase = Toggle("Aa", "Find.MatchCase", idPrefix + "FindMatchCase", "Match case");
        var wholeWordText = new TextBlock { Text = "ab", TextDecorations = TextDecorations.Underline };
        ToggleButton wholeWord = Toggle(wholeWordText, "Find.WholeWord", idPrefix + "FindWholeWord", "Whole word");
        Button previous = IconButton("", "Find.PreviousCommand", idPrefix + "FindPrevious", "Previous match", "Previous match (Shift+Enter, Shift+F3)");
        Button next = IconButton("", "Find.NextCommand", idPrefix + "FindNext", "Next match", "Next match (Enter, F3)");
        Button close = IconButton("", "Find.CloseCommand", idPrefix + "FindClose", "Close find", "Close (Escape)");

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(input);
        row.Children.Add(count);
        row.Children.Add(matchCase);
        row.Children.Add(wholeWord);
        row.Children.Add(previous);
        row.Children.Add(next);
        row.Children.Add(close);

        var bar = new Border { Child = row, BorderThickness = new Thickness(0, 0, 0, 1) };
        bar.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        bar.SetBinding(UIElement.VisibilityProperty, new Binding("Find.IsOpen") { Converter = new BooleanToVisibilityConverter() });
        AutomationProperties.SetAutomationId(bar, idPrefix + "FindBar");
        AutomationProperties.SetName(bar, barName);
        return bar;
    }

    /// <summary>The automation peer of <paramref name="element"/>, if one was created.</summary>
    public static System.Windows.Automation.Peers.AutomationPeer? AutomationPeerFor(UIElement element) =>
        System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(element);

    private static ToggleButton Toggle(object content, string path, string automationId, string name)
    {
        var toggle = new ToggleButton { Content = content, MinWidth = 28, Height = 26, Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(2, 0, 0, 0), FontSize = 12, ToolTip = name };
        toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding(path) { Mode = BindingMode.TwoWay });
        AutomationProperties.SetAutomationId(toggle, automationId);
        AutomationProperties.SetName(toggle, name);
        return toggle;
    }

    private static Button IconButton(string glyph, string commandPath, string automationId, string name, string toolTip)
    {
        var button = new Button
        {
            Content = glyph,
            FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 12,
            Width = 28,
            Height = 26,
            Margin = new Thickness(2, 0, 0, 0),
            Padding = new Thickness(0),
            ToolTip = toolTip,
        };
        button.SetBinding(Button.CommandProperty, new Binding(commandPath));
        AutomationProperties.SetAutomationId(button, automationId);
        AutomationProperties.SetName(button, name);
        return button;
    }
}
