using Folio.ViewModels.Issues;

namespace Folio.ViewModels;

/// <summary>The issues the tab's document names (ADR 0880).</summary>
public sealed partial class DocumentTabViewModel
{
    private DocumentIssues _issues = DocumentIssues.None;

    /// <summary>As last read while the tab was shown; the page marks their ids.</summary>
    internal DocumentIssues Issues
    {
        get => _issues;
        set
        {
            if (value.Source != _issues.Source || !value.Issues.SequenceEqual(_issues.Issues))
            {
                _issues = value;
                OnPropertyChanged(nameof(Issues));
            }
        }
    }
}
