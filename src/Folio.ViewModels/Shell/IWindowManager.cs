namespace Folio.ViewModels.Shell;

/// <summary>
/// Creates and destroys the top-level windows that show <see cref="WindowViewModel"/>s. This is only
/// the VM-level orchestration; drag, tear-off visuals and WebView2 re-hosting (ADR 0019) are shell work.
/// </summary>
/// <remarks>
/// The view models decide <em>what</em> happens (which tabs live in which window, whether a window may
/// close); the shell mirrors it. All members are called on the UI thread.
/// </remarks>
public interface IWindowManager
{
    /// <summary>
    /// Creates and shows the window for <paramref name="window"/>. The view model already exists and may
    /// already contain tabs.
    /// </summary>
    void ShowWindow(WindowViewModel window);

    /// <summary>
    /// Closes the window for <paramref name="window"/>. The view model has already decided that closing is
    /// fine (unsaved changes were handled), so the shell must close without asking again and without
    /// calling <see cref="WindowViewModel.CloseAsync"/> in response.
    /// </summary>
    void CloseWindow(WindowViewModel window);

    /// <summary>Brings the window to the foreground and gives it focus.</summary>
    void ActivateWindow(WindowViewModel window);

    /// <summary>
    /// Tells the shell that <paramref name="tab"/> now belongs to <paramref name="to"/>. The view model
    /// collections are already updated; the shell moves the tab's visual surface (WebView2 host) across.
    /// Raised for drag between windows, "Move tab to new window" and "Merge all windows".
    /// </summary>
    void TabMoved(DocumentTabViewModel tab, WindowViewModel from, WindowViewModel to);
}
