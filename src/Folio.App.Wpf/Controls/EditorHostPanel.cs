using System.Windows;
using System.Windows.Controls;
using Folio.App.Wpf.WebHost;

namespace Folio.App.Wpf.Controls;

/// <summary>
/// The area of a window where its tabs' editors live (ADR 0130). It sits in the tab content template; when loaded it
/// hands itself to the window's <see cref="WindowEditorHost"/>, which keeps every live editor of the window in it and
/// shows only the active tab's. The tab control reuses its content tree across tab switches, so the editors are not
/// re-parented when the user switches tabs; if WPF ever builds a new tree, the host moves them over.
/// </summary>
internal sealed class EditorHostPanel : Grid
{
    public EditorHostPanel()
    {
        Loaded += (_, _) => WindowEditorHost.Find(Window.GetWindow(this))?.AttachPanel(this);
    }
}
