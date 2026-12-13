using Folio.Core.Updates;

namespace Folio.ViewModels.Updates;

/// <summary>
/// Shows release notes with Folio's own Markdown renderer (ADR 0822): the notes become a read-only document in a normal tab,
/// so they go through the usual sanitizer, content security policy and link handling, and nothing here touches the bridge.
/// One of two sources: the notes the update feed carries for an offered version, or the copy that ships with the running
/// build. The tab shows a file of Folio's own in its cache folder (marked read-only), never a user's file.
/// </summary>
public sealed class ReleaseNotesViewer
{
    private readonly ReleaseNotesFiles _files;
    private readonly Func<string, Task> _openReadOnly;
    private readonly Uri _repositoryUrl;
    private readonly string _runningVersion;
    private string? _bundled;
    private bool _bundledRead;

    /// <param name="files">The bundled notes and the writer of the documents shown.</param>
    /// <param name="openReadOnly">Opens a file path in a tab (the shell's normal open; the file is read-only).</param>
    /// <param name="repositoryUrl">The repository whose releases are the update feed.</param>
    /// <param name="runningVersion">The version of this build.</param>
    public ReleaseNotesViewer(ReleaseNotesFiles files, Func<string, Task> openReadOnly, Uri repositoryUrl, string runningVersion)
    {
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _openReadOnly = openReadOnly ?? throw new ArgumentNullException(nameof(openReadOnly));
        _repositoryUrl = repositoryUrl ?? throw new ArgumentNullException(nameof(repositoryUrl));
        ArgumentException.ThrowIfNullOrWhiteSpace(runningVersion);
        _runningVersion = Display(runningVersion);
    }

    /// <summary>The version of this build, without build metadata (a commit hash).</summary>
    public string RunningVersion => _runningVersion;

    /// <summary>True when this build ships its own release notes (an installed or packed copy; not a dev or test build).</summary>
    public bool HasInstalledNotes => Bundled() is not null;

    /// <summary>The notice for a tab showing Folio's own release notes document (read-only on purpose).</summary>
    public const string ReadOnlyNotice = "These are Folio's release notes. This copy is read-only; Folio rewrites it each time it shows them.";

    /// <summary>True when <paramref name="path"/> is a release notes document Folio wrote, whether opened now or restored with the session.</summary>
    public bool OwnsDocument(string? path) => _files.IsReleaseNotesFile(path);

    /// <summary>The GitHub release page of <paramref name="version"/>; the list of releases when it is not a version number.</summary>
    public Uri PageUrl(string version)
    {
        try
        {
            return ReleaseNotes.PageUrl(_repositoryUrl, version);
        }
        catch (ArgumentException)
        {
            return new Uri(_repositoryUrl.AbsoluteUri.TrimEnd('/') + "/releases", UriKind.Absolute);
        }
    }

    /// <summary>
    /// Opens the notes of an update the feed offers. False when the release carries no notes or the document could not be
    /// written (the caller then offers only the release page).
    /// </summary>
    public async Task<bool> ShowOfferAsync(UpdateOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        if (offer.Notes.Count == 0)
        {
            return false;
        }

        string document = ReleaseNotes.BuildDocument(
            offer.Version,
            offer.Notes,
            PageUrl(offer.Version),
            $"Folio {offer.Version} is available. You have {_runningVersion}. To install it, choose File > Check for Updates.");
        return await OpenAsync(FileNamePart(offer.Version) + "-available", document).ConfigureAwait(true);
    }

    /// <summary>Opens the notes of the running version ("What's new in this version"). False when this build has none.</summary>
    public async Task<bool> ShowInstalledAsync()
    {
        string? notes = Bundled();
        if (notes is null)
        {
            return false;
        }

        string document = ReleaseNotes.BuildDocument(_runningVersion, [new VersionNotes(_runningVersion, notes)], PageUrl(_runningVersion));
        return await OpenAsync(FileNamePart(_runningVersion), document).ConfigureAwait(true);
    }

    /// <summary>The version without build metadata (a commit hash makes a long title and file name), or the text itself when it is no version.</summary>
    public static string Display(string version) =>
        SemanticVersion.TryParse(version, out SemanticVersion? parsed) ? parsed!.ToString() : version;

    private static string FileNamePart(string version) =>
        SemanticVersion.TryParse(version, out SemanticVersion? parsed) ? parsed!.ToString() : "unversioned";

    private async Task<bool> OpenAsync(string name, string document)
    {
        string? path = _files.Materialize(name, document);
        if (path is null)
        {
            return false;
        }

        await _openReadOnly(path).ConfigureAwait(true);
        return true;
    }

    private string? Bundled()
    {
        if (!_bundledRead)
        {
            _bundled = _files.ReadBundled();
            _bundledRead = true;
        }

        return _bundled;
    }
}
