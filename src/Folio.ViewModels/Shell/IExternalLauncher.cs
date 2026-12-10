namespace Folio.ViewModels.Shell;

/// <summary>
/// Hands a link the preview resolved as external (<c>http</c>, <c>https</c>, <c>mailto</c>; folio-7aq.5, ADR 0232) to
/// the system's handler for it. The caller has already validated the URL (<see cref="Folio.Core.Preview.LinkResolver"/>);
/// the implementation checks the scheme once more and never launches anything else. Tests use a recording fake: no test
/// opens a real browser.
/// </summary>
public interface IExternalLauncher
{
    /// <summary>Opens <paramref name="uri"/>; false when it was refused or the shell failed.</summary>
    bool TryOpen(Uri uri);
}
