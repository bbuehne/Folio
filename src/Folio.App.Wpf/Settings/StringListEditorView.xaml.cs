using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Folio.App.Wpf.Settings;

/// <summary>
/// The shared add, edit and remove list of a string-list setting (DataContext: <c>StringListEditorViewModel</c>). The only thing
/// that differs between its uses in the settings window is <see cref="IdPrefix"/>, which names the card's automation ids.
/// </summary>
public partial class StringListEditorView : UserControl
{
    public static readonly DependencyProperty IdPrefixProperty = DependencyProperty.Register(
        nameof(IdPrefix), typeof(string), typeof(StringListEditorView), new PropertyMetadata(string.Empty, (d, _) => ((StringListEditorView)d).ApplyIds()));

    public StringListEditorView()
    {
        InitializeComponent();
        ApplyIds();
    }

    /// <summary>Start of the automation ids: <c>Settings_SearchExcluded</c> gives <c>Settings_SearchExcludedSummary</c>, <c>...List</c>, <c>...New</c>, <c>...Add</c> and <c>...Error</c>.</summary>
    public string IdPrefix
    {
        get => (string)GetValue(IdPrefixProperty);
        set => SetValue(IdPrefixProperty, value);
    }

    private void ApplyIds()
    {
        if (SummaryText is null)
        {
            return;
        }

        AutomationProperties.SetAutomationId(SummaryText, IdPrefix + "Summary");
        AutomationProperties.SetAutomationId(EntryList, IdPrefix + "List");
        AutomationProperties.SetAutomationId(NewBox, IdPrefix + "New");
        AutomationProperties.SetAutomationId(AddButton, IdPrefix + "Add");
        AutomationProperties.SetAutomationId(ErrorText, IdPrefix + "Error");
    }
}
