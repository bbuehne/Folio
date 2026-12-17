using Folio.ViewModels.History;

namespace Folio.ViewModels;

/// <summary>The tab's side of local history capture (ADR 0833).</summary>
public sealed partial class DocumentTabViewModel
{
    /// <summary>
    /// Set by <see cref="AppViewModel"/> while the tab is in a window and history is attached: saves, reverts and reopens queue
    /// their versions here. Null for a lone tab (tests) or before history is attached.
    /// </summary>
    internal HistoryCapture? History { get; set; }
}
