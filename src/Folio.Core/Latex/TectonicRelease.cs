namespace Folio.Core.Latex;

/// <summary>
/// One Tectonic release asset Folio is willing to run: where it is downloaded from and exactly what it must be (ADR 0013).
/// The size and SHA-256 are compiled into Folio and checked before anything is extracted.
/// </summary>
/// <param name="Version">Tectonic's version, also the name of the folder it is installed in (<c>bin\&lt;version&gt;</c>).</param>
/// <param name="DownloadUri">The release asset (an HTTPS URL on github.com).</param>
/// <param name="Size">The asset's exact size in bytes.</param>
/// <param name="Sha256">The asset's SHA-256, 64 lowercase hex characters (the GitHub release asset <c>digest</c>).</param>
/// <param name="ExecutableName">The file inside the zip that is Tectonic.</param>
public sealed record TectonicRelease(string Version, Uri DownloadUri, long Size, string Sha256, string ExecutableName)
{
    /// <summary>
    /// The pinned release: <c>tectonic@0.17.0</c>, x86_64 Windows <b>msvc</b> build, checked 2026-12-16 against the GitHub API
    /// (still the newest stable <c>tectonic@</c> release; only the rolling <c>continuous</c> prerelease is newer). The msvc
    /// build links the C runtime statically: its only imports are Windows system DLLs (no <c>vcruntime140.dll</c>,
    /// <c>msvcp140.dll</c> or <c>api-ms-win-crt-*</c>), so it runs on a clean Windows 11 without the VC++ redistributable
    /// (ADR 0013, 0202). Upgrading = changing all five values in one commit and rerunning the LaTeX tests.
    /// </summary>
    public static TectonicRelease Pinned { get; } = new(
        "0.17.0",
        new Uri("https://github.com/tectonic-typesetting/tectonic/releases/download/tectonic%400.17.0/tectonic-0.17.0-x86_64-pc-windows-msvc.zip"),
        21_060_223,
        "f61ce51f0b0ade1015b7de7ef368541c5424e9756ecbd0d7af97d6d48030845f",
        "tectonic.exe");
}

/// <summary>
/// Where Folio keeps everything Tectonic-related, all under <see cref="Paths.AppPaths.TectonicDirectory"/>
/// (<c>%LOCALAPPDATA%\Folio\Cache\Tectonic</c>, or under <c>--data-dir</c> / <c>FOLIO_DATA_DIR</c>). Nothing here is a user
/// file; all of it can be deleted and is regenerated (ADR 0013, 0026, 0202).
/// </summary>
/// <param name="Root">The Tectonic cache root.</param>
public sealed record TectonicLayout(string Root)
{
    /// <summary>Creates the layout from Folio's resolved data paths.</summary>
    public static TectonicLayout From(Paths.AppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return new TectonicLayout(paths.TectonicDirectory);
    }

    /// <summary>Installed binaries, one folder per version.</summary>
    public string BinDirectory => Path.Combine(Root, "bin");

    /// <summary>Tectonic's own package cache (<c>TECTONIC_CACHE_DIR</c>).</summary>
    public string PackageCacheDirectory => Path.Combine(Root, "cache");

    /// <summary>Build output: one folder per root document, never next to the user's files (SPEC 5.3).</summary>
    public string BuildsDirectory => Path.Combine(Root, "builds");

    /// <summary>The folder a release is installed in.</summary>
    public string VersionDirectory(TectonicRelease release) => Path.Combine(BinDirectory, release.Version);

    /// <summary>The installed executable of a release (present only once the install completed).</summary>
    public string Executable(TectonicRelease release) => Path.Combine(VersionDirectory(release), release.ExecutableName);

    /// <summary>The lock file that serialises installs across windows and Folio processes.</summary>
    public string InstallLockFile => Path.Combine(BinDirectory, "install.lock");
}
