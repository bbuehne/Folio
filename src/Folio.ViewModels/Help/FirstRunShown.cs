namespace Folio.ViewModels.Help;

/// <summary>What the first-run step showed (<see cref="AppViewModel.ShowFirstRunAsync"/>, ADR 0731 amendment).</summary>
/// <param name="Window">The window that holds Getting Started: the most recent one, or the one opened because none existed.</param>
/// <param name="NoticeShown">The first-run notice is showing (false without a notice bar, or when a crash notice still shows).</param>
/// <param name="GettingStarted">The Getting Started tab, or null when this build does not ship it or its copy could not be opened.</param>
public sealed record FirstRunShown(WindowViewModel Window, bool NoticeShown, DocumentTabViewModel? GettingStarted);
