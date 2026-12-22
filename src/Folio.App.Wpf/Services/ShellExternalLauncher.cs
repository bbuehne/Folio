using System.ComponentModel;
using System.Diagnostics;
using Folio.Core.Logging;
using Folio.ViewModels.Shell;
using Microsoft.Extensions.Logging;

namespace Folio.App.Wpf.Services;

/// <summary>
/// Opens an external preview link (folio-7aq.5, ADR 0232) with the system's default handler (ShellExecute). Only
/// absolute <c>http</c>, <c>https</c> and <c>mailto</c> URLs: the scheme is checked again here, so nothing else (a file,
/// an executable, a custom protocol) can reach ShellExecute even if a caller forgot to validate. Never used by tests:
/// they inject a recording <see cref="IExternalLauncher"/>.
/// </summary>
internal sealed class ShellExternalLauncher(ILogger log) : IExternalLauncher
{
    public bool TryOpen(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!IsLaunchable(uri))
        {
            log.LogWarning("Refused to open {Uri}: only http, https and mailto links are opened", LogPrivacy.SiteOf(uri));
            return false;
        }

        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            // Not the message: it repeats the whole address.
            log.LogWarning("Opening {Uri} failed: {Type} {Code}", LogPrivacy.SiteOf(uri), e.GetType().Name, (e as Win32Exception)?.NativeErrorCode);
            return false;
        }
    }

    /// <summary>True for an absolute http/https URL with a host and no user name, or a mailto URL.</summary>
    internal static bool IsLaunchable(Uri uri) =>
        uri.IsAbsoluteUri
        && (uri.Scheme == Uri.UriSchemeMailto
            || ((uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Length > 0 && uri.UserInfo.Length == 0 && !uri.IsUnc));
}
