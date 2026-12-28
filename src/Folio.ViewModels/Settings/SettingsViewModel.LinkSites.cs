using Folio.Core.Preview;
using Folio.Core.Settings;

namespace Folio.ViewModels.Settings;

/// <summary>
/// The "Sites opened without asking" list of the Privacy and security page (<c>html.openLinksWithoutAsking</c>, ADR 0857): the
/// sites whose links HTML documents and LaTeX PDFs open in the browser without the link prompt. Filled by the prompt's "Always" button or here,
/// backed by the shared <see cref="StringListEditorViewModel"/>. Reset to default (the row's own button) empties it.
/// </summary>
public sealed partial class SettingsViewModel
{
    /// <summary>The editable list of sites.</summary>
    public StringListEditorViewModel LinkSites { get; private set; } = null!;

    private void InitializeLinkSites() =>
        LinkSites = new StringListEditorViewModel(
            () => _shown.Html.OpenLinksWithoutAsking,
            CommitLinkSites,
            ExternalLink.ValidateSite,
            () => !_disposed && IsEditable,
            new StringListEditorSpec(
                MaxCount: ExternalLink.MaxSites,
                MaxLength: ExternalLink.MaxSiteLength,
                Singular: "site",
                Plural: "sites",
                EmptySummary: IsMac ? "No sites: Folio asks before every link of an HTML document." : "No sites: Folio asks before every link of an HTML document or a LaTeX PDF.",
                SummarySuffix: string.Empty,
                EditNamePrefix: "Site opened without asking ",
                RemoveNameSuffix: " from the sites opened without asking",
                ListName: "Sites opened without asking",
                EntryHelp: "One exact site such as https://example.com. Saved when you leave the box.",
                NewName: "New site to open without asking",
                NewHelp: "One exact site such as https://example.com. Subdomains are separate sites. Press Enter to add it.",
                AddName: "Add site to the sites opened without asking"));

    /// <summary>Stores <paramref name="sites"/> in their one stored form; false when the store refused them (<see cref="SaveError"/> says why).</summary>
    private bool CommitLinkSites(IReadOnlyList<string> sites)
    {
        StringListSetting list = StringListSetting.From(sites.Select(s => ExternalLink.NormalizeSite(s) ?? s).Distinct(StringComparer.OrdinalIgnoreCase));
        SettingsUpdateResult result = _store.Update(s => s with { Html = s.Html with { OpenLinksWithoutAsking = list } });
        SaveError = result.Success ? null : result.Error;
        Reload();
        return result.Success;
    }
}
