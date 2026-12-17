namespace Folio.ViewModels.Activity;

/// <summary>
/// What the activity feed and follow mode need from their window (ADR 0835). <see cref="WindowViewModel"/> implements it; tests
/// pass a fake. Every member is called on the UI thread. None of them may activate a window or take the keyboard focus, except
/// <see cref="OpenAsync"/> and <see cref="ShowTabForUser"/>, which run only for the user's own clicks in the panel.
/// </summary>
internal interface IActivityFeedHost
{
    /// <summary>The window's workspace root (absolute, no trailing separator), or null when no folder is open.</summary>
    string? Root { get; }

    /// <summary>
    /// True when the window's folder tree hides the entry (its own rules: hidden names, the "supported types only" filter,
    /// gitignored entries while the tree leaves them out). Asked only for paths under <see cref="Root"/>.
    /// </summary>
    bool TreeHides(string fullPath, bool isDirectory);

    /// <summary>The tab showing <paramref name="fullPath"/> in any window, or null. Activates nothing.</summary>
    DocumentTabViewModel? FindOpenTab(string fullPath);

    /// <summary>True when <paramref name="tab"/> is one of this window's tabs.</summary>
    bool IsInThisWindow(DocumentTabViewModel tab);

    /// <summary>This window's selected tab, or null.</summary>
    DocumentTabViewModel? ActiveTab { get; }

    /// <summary>
    /// Follow mode: makes <paramref name="tab"/> (one of this window's tabs) the selected tab. Only the window's own tab selection
    /// changes; the window is not activated and nothing takes the focus. Not reported back as the user's tab switch.
    /// </summary>
    void SelectTabForFollow(DocumentTabViewModel tab);

    /// <summary>
    /// Follow mode (owner decision q45): opens <paramref name="fullPath"/> in a new tab of this window through the window's open
    /// path, without selecting it, without activating any window, without error dialogs and without adding it to the recent
    /// files. Returns the tab (possibly one another request opened meanwhile), or null when the file could not be opened (binary,
    /// too large, gone, unreadable).
    /// </summary>
    Task<DocumentTabViewModel?> OpenForFollowAsync(string fullPath);

    /// <summary>The user's Open in the panel: as File, Open (an open tab is selected and its window brought forward).</summary>
    Task OpenAsync(string fullPath);

    /// <summary>The user's Show changes: puts <paramref name="tab"/> in front (its window brought forward when it is another one).</summary>
    void ShowTabForUser(DocumentTabViewModel tab);
}
