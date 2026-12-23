using System.Diagnostics.CodeAnalysis;

namespace Folio.Core.Issues.Eponine;

/// <summary>The address of an Eponine server as a person types it (ADR 0882): its host, over HTTPS.</summary>
public static class EponineAddress
{
    private const int MaxLength = 300;

    /// <summary>
    /// Reads <paramref name="text"/>; without a scheme it means <c>https</c>. Plain <c>http</c> only for this computer itself, because the
    /// key would be readable on the way. False with the reason, in words for the person.
    /// </summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out Uri? server, out string problem)
    {
        server = null;
        text = text?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            problem = "Type the address of your Eponine server.";
            return false;
        }

        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        if (text.Length > MaxLength || !Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("https" or "http") || uri.Host.Length == 0
            || uri.UserInfo.Length > 0 || uri.AbsolutePath != "/" || uri.Query.Length > 0 || uri.Fragment.Length > 0)
        {
            problem = "Type only the server's address, for example https://eponine.example.com.";
            return false;
        }

        if (!IsAllowed(uri))
        {
            problem = "The address must start with https://, so that nobody on the way can read the key.";
            return false;
        }

        server = uri;
        problem = string.Empty;
        return true;
    }

    /// <summary>For the person: <c>eponine.example.com</c>, with the port when it is an unusual one.</summary>
    public static string Show(Uri server)
    {
        ArgumentNullException.ThrowIfNull(server);
        return server.Authority;
    }

    internal static bool IsAllowed(Uri server) => server.IsAbsoluteUri && (server.Scheme == Uri.UriSchemeHttps || (server.Scheme == Uri.UriSchemeHttp && server.IsLoopback));

    internal static bool IsSameServer(Uri a, Uri b) => Uri.Compare(a, b, UriComponents.SchemeAndServer, UriFormat.UriEscaped, StringComparison.OrdinalIgnoreCase) == 0;
}
