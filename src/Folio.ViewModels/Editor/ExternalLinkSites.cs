using Folio.Core.Preview;
using Folio.Core.Settings;

namespace Folio.ViewModels.Editor;

/// <summary>Changes the list of sites whose links HTML documents open without asking (<c>html.openLinksWithoutAsking</c>, ADR 0857).</summary>
public static class ExternalLinkSites
{
    /// <summary>Adds <paramref name="site"/>; true when the list now holds it, false when it is no site, the list is full or the file could not be written.</summary>
    public static bool Remember(SettingsStore store, string site)
    {
        ArgumentNullException.ThrowIfNull(store);
        if (ExternalLink.NormalizeSite(site) is not { } exact)
        {
            return false;
        }

        StringListSetting sites = store.Current.Html.OpenLinksWithoutAsking;
        if (sites.Any(s => string.Equals(ExternalLink.NormalizeSite(s), exact, StringComparison.Ordinal)))
        {
            return true;
        }

        return sites.Count < ExternalLink.MaxSites
            && store.Update(s => s with { Html = s.Html with { OpenLinksWithoutAsking = StringListSetting.From([.. sites, exact]) } }).Success;
    }
}
