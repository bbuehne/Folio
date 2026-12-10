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
    private readonly ColumnDefinition _editorColumn = new() { Width = new GridLength(1, GridUnitType.Star) };
    private readonly ColumnDefinition _htmlColumn = new() { Width = new GridLength(0) };

    public EditorHostPanel()
    {
        // Two columns (ADR 0406): every editor page in column 0; an HTML tab's isolated rendered view in column 1.
        ColumnDefinitions.Add(_editorColumn);
        ColumnDefinitions.Add(_htmlColumn);
        Loaded += (_, _) => WindowEditorHost.Find(Window.GetWindow(this))?.AttachPanel(this);
    }

    /// <summary>True while the editor column has width (for tests).</summary>
    internal bool EditorColumnShown => _editorColumn.Width.Value > 0;

    /// <summary>True while the HTML column has width (for tests).</summary>
    internal bool HtmlColumnShown => _htmlColumn.Width.Value > 0;

    /// <summary>Shares the width between the editor column and the HTML column: a hidden column gets zero width.</summary>
    public void SetColumns(bool editor, bool html)
    {
        _editorColumn.Width = editor ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        _htmlColumn.Width = html ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    }
}
