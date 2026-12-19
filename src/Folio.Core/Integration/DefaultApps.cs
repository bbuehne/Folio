using Folio.Core.Paths;

namespace Folio.Core.Integration;

/// <summary>
/// Reads which app Windows opens a file extension with, for the current user (ADR 0735). Read only: nothing here can
/// change a default. The real implementation is <see cref="WindowsAssociationQuery"/> (<c>AssocQueryString</c>); tests use
/// a fake.
/// </summary>
public interface IAssociationQuery
{
    /// <summary>The ProgID of the user's default for <paramref name="extension"/> (e.g. <c>.md</c>), or null when there is none or it cannot be read.</summary>
    string? DefaultProgId(string extension);

    /// <summary>The executable of the default's <c>open</c> verb for <paramref name="extension"/>, or null.</summary>
    string? DefaultExecutable(string extension);
}

/// <summary>Who opens one extension.</summary>
/// <param name="Extension">The extension, with its dot.</param>
/// <param name="ProgId">The default's ProgID, or null.</param>
/// <param name="Executable">The default's executable, or null.</param>
/// <param name="IsFolio">True when the default is Folio: Folio's ProgID for the type, or this Folio's exe.</param>
public sealed record ExtensionDefault(string Extension, string? ProgId, string? Executable, bool IsFolio);

/// <summary>Who opens the extensions of one Folio file type.</summary>
public sealed record FileTypeDefault(FileTypeRegistration Type, IReadOnlyList<ExtensionDefault> Extensions)
{
    /// <summary>True when Folio opens the type's first extension (<c>.md</c>, <c>.html</c>): what the offer asks about.</summary>
    public bool IsFolioForPrimary => Extensions.Count > 0 && Extensions[0].IsFolio;

    /// <summary>True when Folio opens every extension of the type.</summary>
    public bool IsFolioForAll => Extensions.Count > 0 && Extensions.All(e => e.IsFolio);

    /// <summary>The extensions Folio opens, in the type's order.</summary>
    public IReadOnlyList<string> FolioExtensions => [.. Extensions.Where(e => e.IsFolio).Select(e => e.Extension)];
}

/// <summary>
/// "Make Folio the default" (ADR 0735). Windows keeps the user's default app per extension under a hash-protected
/// <c>UserChoice</c> key that apps must not write; Folio never writes or forges it. Instead Folio registers itself as a
/// capable application (<see cref="FileAssociations"/>), and the user confirms in Windows' own Default apps page, which
/// <see cref="SettingsPageUri"/> opens directly on Folio (Windows 11 21H2/22H2 with the 2023-04 update, 23H2 and later;
/// older builds open the Default apps page itself). <see cref="Check"/> reads the result back, read only.
/// </summary>
public static class DefaultApps
{
    /// <summary>
    /// Test hook, honoured only with an overridden data directory (so never on a real profile): <c>other</c> (another app
    /// opens Markdown, HTML, LaTeX and text) or <c>folio</c> (Folio does). The app then uses an in-process fake instead of
    /// <c>AssocQueryString</c>, and a recording launcher that appends the URI to <see cref="TestLaunchLogFileName"/> in the
    /// data folder instead of opening Windows Settings; a recorded launch turns the fake to <c>folio</c>, as if the user had
    /// chosen Folio. The registry is never touched in that mode.
    /// </summary>
    public const string TestVariable = "FOLIO_TEST_DEFAULT_APPS";

    /// <summary>The file in the (overridden) data folder where the test launcher records the pages it was asked to open.</summary>
    public const string TestLaunchLogFileName = "default-apps-launches.txt";

    /// <summary>The Default apps page of Windows Settings, for Folio's per-user registration.</summary>
    public static Uri SettingsPageUri { get; } =
        new("ms-settings:defaultapps?registeredAppUser=" + Uri.EscapeDataString(FileAssociations.RegisteredAppName));

    /// <summary>Who opens each extension of <paramref name="type"/>.</summary>
    /// <param name="exePath">This Folio's exe (an installed copy's <c>current\Folio.exe</c>), or null when there is none.</param>
    public static FileTypeDefault Check(IAssociationQuery query, FileTypeRegistration type, string? exePath)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(type);
        var extensions = new List<ExtensionDefault>(type.Extensions.Count);
        foreach (string extension in type.Extensions)
        {
            string? progId = query.DefaultProgId(extension);
            string? executable = query.DefaultExecutable(extension);
            bool isFolio = string.Equals(progId, type.ProgId, StringComparison.OrdinalIgnoreCase)
                || (exePath is not null && executable is not null && SamePath(executable, exePath));
            extensions.Add(new ExtensionDefault(extension, progId, executable, isFolio));
        }

        return new FileTypeDefault(type, extensions);
    }

    /// <summary>Every type of <see cref="FileAssociations.All"/>, in order.</summary>
    public static IReadOnlyList<FileTypeDefault> CheckAll(IAssociationQuery query, string? exePath) =>
        [.. FileAssociations.All.Select(t => Check(query, t, exePath))];

    private static bool SamePath(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a.Trim('"')), Path.GetFullPath(b), PathIdentity.Comparison);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
