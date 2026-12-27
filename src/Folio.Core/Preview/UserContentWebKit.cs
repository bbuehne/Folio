namespace Folio.Core.Preview;

/// <summary>
/// The address of the isolated HTML view in WebKit (ADR 0820): <c>folio-user://&lt;16 hex&gt;.folio-user.invalid/&lt;file name&gt;</c>. WebKit
/// lets an app answer only a scheme of its own, so the scheme stands for the <c>https</c> of <see cref="UserContentHost"/>, which every
/// other rule keeps using.
/// </summary>
public static class UserContentWebKit
{
    public const string Scheme = "folio-user";

    private const string Start = Scheme + "://";

    /// <summary>The address the view loads for <paramref name="logical"/>, a document address of <see cref="UserContentHost"/>.</summary>
    public static string AddressOf(Uri logical)
    {
        ArgumentNullException.ThrowIfNull(logical);
        if (logical.Scheme != Uri.UriSchemeHttps || !UserContentHost.IsUserContentHost(logical.Host))
        {
            throw new ArgumentException("Not an address of the isolated HTML view.", nameof(logical));
        }

        return string.Concat(Scheme, logical.AbsoluteUri.AsSpan(Uri.UriSchemeHttps.Length));
    }

    /// <summary>
    /// What <paramref name="address"/>, as WebKit names it, is to the rules of <see cref="UserContentPolicy"/>. Null for an <c>https</c> or
    /// <c>http</c> address of a Folio or <c>.invalid</c> host written in the document: nothing answers it in WebKit, and it must not pass for
    /// the view's own. Any other address is returned as it is.
    /// </summary>
    public static string? ToLogical(string? address)
    {
        if (address is null) return null;
        if (address.StartsWith(Start, StringComparison.OrdinalIgnoreCase)) return string.Concat("https://", address.AsSpan(Start.Length));
        return Uri.TryCreate(address, UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && uri.Host.TrimEnd('.').EndsWith(".invalid", StringComparison.OrdinalIgnoreCase)
            ? null
            : address;
    }
}
