using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Folio.Core.Preview;

/// <summary>
/// A link an HTML document asks the system to open, described so that a person can judge it (ADR 0857): the exact site, the whole
/// address as it will be opened, and for a mail link who gets the message and what else the link fills in.
/// </summary>
/// <remarks>
/// <see cref="Address"/> is plain printable ASCII: other characters are percent-encoded and a non-ASCII host is shown in its
/// <c>xn--</c> form, so nothing in it can look like another site, reorder the text or be invisible. <see cref="Target"/> is built
/// from <see cref="Address"/>, so what is shown is what is opened.
/// </remarks>
public sealed class ExternalLink
{
    /// <summary>The longest address that can be opened; Windows cannot start a program with a longer one.</summary>
    public const int MaxAddressLength = 32_000;

    /// <summary>Most sites the user can choose to always open.</summary>
    public const int MaxSites = 200;

    /// <summary>The longest stored site: a 253-character host with a scheme and a port.</summary>
    public const int MaxSiteLength = 280;

    private ExternalLink(string address, string? site, IReadOnlyList<string> recipients, IReadOnlyList<string> filledFields)
    {
        Address = address;
        Target = new Uri(address);
        Site = site;
        Recipients = recipients;
        FilledFields = filledFields;
    }

    /// <summary>The whole address, as it is opened.</summary>
    public string Address { get; }

    /// <summary>The address to open.</summary>
    public Uri Target { get; }

    /// <summary>Scheme, host and port (<c>https://example.com</c>, <c>http://localhost:3000</c>); null for a mail link.</summary>
    public string? Site { get; }

    /// <summary>True for a <c>mailto:</c> link.</summary>
    [MemberNotNullWhen(false, nameof(Site))]
    public bool IsMail => Site is null;

    /// <summary>Everyone a mail link addresses (to, cc and bcc).</summary>
    public IReadOnlyList<string> Recipients { get; }

    /// <summary>The other parts of the message a mail link fills in (<c>subject</c>, <c>body</c>...).</summary>
    public IReadOnlyList<string> FilledFields { get; }

    /// <summary>Describes <paramref name="uri"/>; null when it is not a link the view may hand to the system
    /// (<see cref="UserContentPolicy.IsExternalLink"/>) or is longer than <see cref="MaxAddressLength"/>.</summary>
    public static ExternalLink? From(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!UserContentPolicy.IsExternalLink(uri))
        {
            return null;
        }

        if (uri.Scheme == Uri.UriSchemeMailto)
        {
            string mail = uri.AbsoluteUri;
            return IsShowable(mail) ? FromMail(mail) : null;
        }

        if (SiteOf(uri) is not { } site)
        {
            return null;
        }

        string address = site + uri.GetComponents(UriComponents.PathAndQuery | UriComponents.Fragment, UriFormat.UriEscaped);
        return IsShowable(address) ? new ExternalLink(address, site, [], []) : null;
    }

    /// <summary>True when the user chose to always open this exact site (scheme, host and port). Never for a mail link.</summary>
    public bool IsAlwaysOpened(IEnumerable<string> sites)
    {
        ArgumentNullException.ThrowIfNull(sites);
        return !IsMail && sites.Any(s => string.Equals(NormalizeSite(s), Site, StringComparison.Ordinal));
    }

    /// <summary>Why <paramref name="text"/> cannot be a site of the always-open list (a lower-case phrase), or null.</summary>
    public static string? ValidateSite(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "a site is needed, such as https://example.com";
        }

        if (text.Contains('*'))
        {
            return "wildcards are not supported; add each site";
        }

        if (!Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https") || !UserContentPolicy.IsExternalLink(uri)
            || SiteOf(uri) is not { Length: <= MaxSiteLength })
        {
            return "write the site with http:// or https:// and its name, such as https://example.com";
        }

        return uri.AbsolutePath is "" or "/" && uri.Query.Length == 0 && uri.Fragment.Length == 0 && !text.Contains('?') && !text.Contains('#')
            ? null
            : "leave out everything after the site's name";
    }

    /// <summary>The one stored form of a site (lower case, <c>xn--</c> host, no default port), or null when it is not one.</summary>
    public static string? NormalizeSite(string? text) => ValidateSite(text) is null ? SiteOf(new Uri(text!.Trim())) : null;

    private static string? SiteOf(Uri uri)
    {
        string host;
        try
        {
            // IdnHost drops the brackets of an IPv6 address; Host keeps them.
            host = uri.HostNameType == UriHostNameType.IPv6 ? uri.Host : uri.IdnHost;
        }
        catch (UriFormatException)
        {
            return null;
        }

        string site = uri.Scheme + "://" + host.ToLowerInvariant();
        return uri.IsDefaultPort ? site : site + ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
    }

    private static bool IsShowable(string address) =>
        address.Length <= MaxAddressLength && address.All(c => c is > ' ' and <= '~') && Uri.TryCreate(address, UriKind.Absolute, out _);

    private static ExternalLink FromMail(string address)
    {
        string rest = address["mailto:".Length..];
        int query = rest.IndexOf('?', StringComparison.Ordinal);
        var recipients = new List<string>();
        var fields = new List<string>();
        AddRecipients(query < 0 ? rest : rest[..query]);
        foreach (string pair in query < 0 ? [] : rest[(query + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = pair.IndexOf('=', StringComparison.Ordinal);
            string name = Shown(equals < 0 ? pair : pair[..equals]).ToLowerInvariant();
            if (name is "to" or "cc" or "bcc")
            {
                AddRecipients(equals < 0 ? string.Empty : pair[(equals + 1)..]);
            }
            else if (!fields.Contains(name))
            {
                fields.Add(name);
            }
        }

        return new ExternalLink(address, null, recipients, fields);

        void AddRecipients(string list)
        {
            foreach (string recipient in Uri.UnescapeDataString(list).Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                recipients.Add(Shown(recipient));
            }
        }
    }

    /// <summary>Decoded text with everything but printable ASCII replaced, for a line that names a recipient or a field.</summary>
    private static string Shown(string text) =>
        string.Concat(Uri.UnescapeDataString(text).Select(c => c is >= ' ' and <= '~' ? c : '?'));
}
