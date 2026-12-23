using System.Runtime.InteropServices;

namespace Folio.Core.Latex;

/// <summary>
/// One Tectonic release asset Folio is willing to run: where it is downloaded from and exactly what it must be (ADR 0013).
/// The size and SHA-256 are compiled into Folio and checked before anything is extracted.
/// </summary>
/// <param name="Version">Tectonic's version, also the name of the folder it is installed in (<c>bin\&lt;version&gt;</c>).</param>
/// <param name="DownloadUri">The release asset (an HTTPS URL on github.com).</param>
/// <param name="Size">The asset's exact size in bytes.</param>
/// <param name="Sha256">The asset's SHA-256, 64 lowercase hex characters (the GitHub release asset <c>digest</c>).</param>
/// <param name="ExecutableName">The file inside the archive that is Tectonic.</param>
public sealed record TectonicRelease(string Version, Uri DownloadUri, long Size, string Sha256, string ExecutableName)
{
    /// <summary>The pinned release for the computer Folio runs on: one of the three below.</summary>
    public static TectonicRelease Pinned => PinnedFor(
        mac: OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst(), // IsMacOS is false in a Mac Catalyst app
        RuntimeInformation.OSArchitecture);

    /// <summary>The pinned release for a platform. Everything that is not macOS gets the Windows build, the only other one reviewed.</summary>
    internal static TectonicRelease PinnedFor(bool mac, Architecture architecture) =>
        !mac ? PinnedWindows : architecture == Architecture.Arm64 ? PinnedMacArm64 : PinnedMacX64;

    /// <summary>True when the asset is a gzip-compressed tar (macOS), false when it is a zip (Windows).</summary>
    internal bool IsTarGz => DownloadUri.AbsolutePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Windows: <c>tectonic@0.17.0</c>, x86_64 Windows <b>msvc</b> build, checked 2026-12-16 against the GitHub API
    /// (still the newest stable <c>tectonic@</c> release; only the rolling <c>continuous</c> prerelease is newer). The msvc
    /// build links the C runtime statically: its only imports are Windows system DLLs (no <c>vcruntime140.dll</c>,
    /// <c>msvcp140.dll</c> or <c>api-ms-win-crt-*</c>), so it runs on a clean Windows 11 without the VC++ redistributable
    /// (ADR 0013, 0202). Upgrading = changing the values of all three releases in one commit and rerunning the LaTeX tests on each platform.
    /// </summary>
    internal static TectonicRelease PinnedWindows { get; } = new(
        "0.17.0",
        new Uri("https://github.com/tectonic-typesetting/tectonic/releases/download/tectonic%400.17.0/tectonic-0.17.0-x86_64-pc-windows-msvc.zip"),
        21_060_223,
        "f61ce51f0b0ade1015b7de7ef368541c5424e9756ecbd0d7af97d6d48030845f",
        "tectonic.exe");

    /// <summary>
    /// macOS on Apple silicon: the same release, checked 2026-12-23 against the GitHub API and a download. It links only
    /// libraries of the system and needs macOS 11 or newer.
    /// </summary>
    internal static TectonicRelease PinnedMacArm64 { get; } = new(
        "0.17.0",
        new Uri("https://github.com/tectonic-typesetting/tectonic/releases/download/tectonic%400.17.0/tectonic-0.17.0-aarch64-apple-darwin.tar.gz"),
        21_704_674,
        "a3f1cac7c5678f01661a92212f58480ae3b0634115d880dbc59e2953ded45667",
        "tectonic");

    /// <summary>macOS on Intel: as <see cref="PinnedMacArm64"/>; needs macOS 10.12 or newer.</summary>
    internal static TectonicRelease PinnedMacX64 { get; } = new(
        "0.17.0",
        new Uri("https://github.com/tectonic-typesetting/tectonic/releases/download/tectonic%400.17.0/tectonic-0.17.0-x86_64-apple-darwin.tar.gz"),
        21_790_177,
        "7c90ef5b6ddb1eb1937e4337add5237b79338e4b9676459fa91187d24d6cdf80",
        "tectonic");
}

/// <summary>
/// Where Folio keeps everything Tectonic-related, all under <see cref="Paths.AppPaths.TectonicDirectory"/>
/// (<c>%LOCALAPPDATA%\Folio\Cache\Tectonic</c>, on macOS <c>~/Library/Caches/Folio/Tectonic</c>, or under <c>--data-dir</c> / <c>FOLIO_DATA_DIR</c>). Nothing here is a user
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
