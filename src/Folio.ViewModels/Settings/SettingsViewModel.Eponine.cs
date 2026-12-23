namespace Folio.ViewModels.Settings;

/// <summary>Settings, Files, Issues: the card of the Eponine source (ADR 0882).</summary>
public sealed partial class SettingsViewModel
{
    /// <summary>The connection to an Eponine server, or null where Folio has no place for its key (tests).</summary>
    public EponineSettingsViewModel? Eponine { get; private set; }

    private bool ShowsEponine => Eponine is not null && _shown.Issues.Source == Folio.Core.Settings.IssueIdSource.Eponine;

    private void InitializeEponine()
    {
        if (_services.EponineIssues is { } issues)
        {
            Eponine = new EponineSettingsViewModel(
                issues,
                _store,
                _dispatcher,
                _services.Launcher,
                _services.Time ?? TimeProvider.System,
                project => Commit(false, s => s with { Issues = s.Issues with { OtherDocuments = project } }, nameof(Eponine)));
        }
    }
}
